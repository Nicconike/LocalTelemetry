using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.Versioning;
using LocalTelemetry.Core.Models;
using Microsoft.Win32;
using Windows.Networking.Connectivity;

namespace LocalTelemetry.Core.Hardware;

/// <summary>
/// Queries historical network usage from the Windows SRUM database. Uses direct ESE
/// database access (via <see cref="EseNetworkUsageReader"/>) for long-range historical
/// data (bypassing the ~30-day PerDay limit of the WinRT API) and the
/// <c>Windows.Networking.Connectivity</c> API for today's partial-day data.
/// </summary>
[SupportedOSPlatform("windows10.0.10240.0")]
public static class WindowsNetworkUsageProvider
{

    // Matches PhysicalInterfaceTypes in EseNetworkUsageReader
    //   6   = Ethernet, 62 = Fiber Channel, 69 = IEEE 1394,
    //   71  = IEEE 802.11 (WiFi), 117 = Gigabit Ethernet, 243 = WiFi (older)
    private static readonly HashSet<uint> PhysicalIanaTypes = [6, 62, 69, 71, 117, 243];

    internal static Func<INetworkUsageAdapter?>? AdapterFactory { get; set; }
    internal static bool ThrowInGetDefaultAdapterForTesting { get; set; }
    internal static bool ThrowInResolveAdapterForTesting { get; set; }
    internal static bool ThrowInGetInstallDateForTesting { get; set; }
    internal static Func<TrafficHistoryFile, DateTime, DateTime, CancellationToken, Task<WindowsUsageImportResult>>? ImportDateRangeAsyncOverride { get; set; }

    internal interface INetworkUsageAdapter
    {
        string ProfileName { get; }
        string AdapterId { get; }
        uint IanaInterfaceType { get; }
        Task<IReadOnlyList<(ulong BytesReceived, ulong BytesSent)>> GetNetworkUsageAsync(
            DateTimeOffset start, DateTimeOffset end, DataUsageGranularity granularity);
    }

    private sealed class WinRtNetworkUsageAdapter(ConnectionProfile profile) : INetworkUsageAdapter
    {
        public string ProfileName => profile.ProfileName;
        public string AdapterId => profile.NetworkAdapter?.NetworkAdapterId.ToString() ?? string.Empty;
        public uint IanaInterfaceType => profile.NetworkAdapter?.IanaInterfaceType ?? 0;

        public async Task<IReadOnlyList<(ulong BytesReceived, ulong BytesSent)>> GetNetworkUsageAsync(
            DateTimeOffset start, DateTimeOffset end, DataUsageGranularity granularity)
        {
            IReadOnlyList<NetworkUsage> list = await profile.GetNetworkUsageAsync(start, end, granularity, new NetworkUsageStates());
            List<(ulong BytesReceived, ulong BytesSent)> res = [];
            foreach (NetworkUsage? u in list)
            {
                res.Add((u.BytesReceived, u.BytesSent));
            }

            return res;
        }
    }

    private static WinRtNetworkUsageAdapter? GetDefaultAdapter()
    {
        try
        {
            if (ThrowInGetDefaultAdapterForTesting)
            {
                throw new InvalidOperationException("Simulated WinRT failure");
            }

            ConnectionProfile profile = NetworkInformation.GetInternetConnectionProfile();
            return profile?.NetworkAdapter is not null ? new WinRtNetworkUsageAdapter(profile) : null;
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Error(ex, "WinRT GetInternetConnectionProfile failed");
            return null;
        }
    }

    /// <summary>
    /// Retrieves per-day network usage records between <paramref name="start"/> and <paramref name="end"/>
    /// using the WinRT <c>GetNetworkUsageAsync</c> API.
    /// <para>This is a fallback for near-current data (<see langword="true"/>) used when the ESE
    /// reader is unavailable.</para>
    /// </summary>
    public static async Task<List<WindowsNetworkUsageRecord>> GetUsageAsync(DateTime start, DateTime end, CancellationToken ct = default)
    {
        List<WindowsNetworkUsageRecord> results = [];
        INetworkUsageAdapter? adapter = AdapterFactory is not null ? AdapterFactory() : GetDefaultAdapter();
        if (adapter is null)
        {
            return results;
        }

        uint ianaType = adapter.IanaInterfaceType;
        if (!PhysicalIanaTypes.Contains(ianaType))
        {
            return results;
        }

        string interfaceType = ResolveAdapterInterfaceName(adapter.AdapterId, ianaType);

        if (start.Date == end.Date)
        {
            await QuerySingleDayUsageAsync(adapter, start, end, interfaceType, results);
            return results;
        }

        await QueryHistoricalChunksAsync(adapter, start, end, interfaceType, results, ct);
        return results;
    }

    internal static string ResolveAdapterInterfaceName(string adapterGuid, uint ianaType)
    {
        try
        {
            if (ThrowInResolveAdapterForTesting)
            {
                throw new InvalidOperationException("Simulated network query failure");
            }

            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                string id = ni.Id?.Trim("{}".ToCharArray()) ?? string.Empty;
                if (id.Equals(adapterGuid, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(ni.Name))
                {
                    return ni.Name;
                }
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Debug(ex, $"Failed to resolve adapter interface name for GUID '{adapterGuid}'; falling back to IANA type lookup");
        }

        return ianaType switch
        {
            6 => "Ethernet",
            71 or 243 => "WiFi",
            _ => $"IanaType{ianaType}"
        };
    }

    private static async Task QuerySingleDayUsageAsync(
        INetworkUsageAdapter adapter, DateTime start, DateTime end, string interfaceType, List<WindowsNetworkUsageRecord> results)
    {
        try
        {
            IReadOnlyList<(ulong BytesReceived, ulong BytesSent)> usageList = await adapter.GetNetworkUsageAsync(
                start.ToUniversalTime(),
                end.ToUniversalTime(),
                DataUsageGranularity.Total);

            long down = 0, up = 0;
            foreach ((ulong bytesReceived, ulong bytesSent) in usageList)
            {
                down += (long)bytesReceived;
                up += (long)bytesSent;
            }

            results.Add(new WindowsNetworkUsageRecord
            {
                Date = start.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture),
                InterfaceType = interfaceType,
                DownBytes = down,
                UpBytes = up,
            });
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Debug(ex, $"WinRT today total query skipped ({adapter.ProfileName})");
        }
    }

    private static async Task QueryHistoricalChunksAsync(
        INetworkUsageAdapter adapter, DateTime start, DateTime end, string interfaceType, List<WindowsNetworkUsageRecord> results, CancellationToken ct)
    {
        DateTime chunkStart = start;
        while (chunkStart < end)
        {
            ct.ThrowIfCancellationRequested();
            DateTime chunkEnd = chunkStart.AddDays(30);
            if (chunkEnd > end)
            {
                chunkEnd = end;
            }

            bool success = await QueryChunkSliceAsync(adapter, chunkStart, chunkEnd, interfaceType, results, ct);
            if (!success)
            {
                // Fallback to 7-day slices if the 30-day query failed
                DateTime subStart = chunkStart;
                while (subStart < chunkEnd)
                {
                    ct.ThrowIfCancellationRequested();
                    DateTime subEnd = subStart.AddDays(7);
                    if (subEnd > chunkEnd)
                    {
                        subEnd = chunkEnd;
                    }

                    await QueryChunkSliceAsync(adapter, subStart, subEnd, interfaceType, results, ct);
                    subStart = subEnd;
                }
            }

            chunkStart = chunkEnd;
        }
    }

    private static async Task<bool> QueryChunkSliceAsync(
        INetworkUsageAdapter adapter, DateTime sliceStart, DateTime sliceEnd, string interfaceType, List<WindowsNetworkUsageRecord> results, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            IReadOnlyList<(ulong BytesReceived, ulong BytesSent)> usageList = await adapter.GetNetworkUsageAsync(
                sliceStart.ToUniversalTime(),
                sliceEnd.ToUniversalTime(),
                DataUsageGranularity.PerDay);

            int dayOffset = 0;
            foreach ((ulong bytesReceived, ulong bytesSent) in usageList)
            {
                results.Add(new WindowsNetworkUsageRecord
                {
                    Date = sliceStart.AddDays(dayOffset).ToString("dd-MM-yyyy", CultureInfo.InvariantCulture),
                    InterfaceType = interfaceType,
                    DownBytes = (long)bytesReceived,
                    UpBytes = (long)bytesSent,
                });
                dayOffset++;
            }
            return true;
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Debug(ex, $"WinRT network usage query {sliceStart:dd-MM-yyyy} to {sliceEnd:dd-MM-yyyy} skipped ({adapter.ProfileName})");
            return false;
        }
    }

    private static bool IsValidInstallDate(DateTime dt)
    {
        return dt.Year >= 2000 && dt <= DateTime.Today;
    }

    private static DateTime? TryParseInstallTime(object? val)
    {
        if (val is long fileTime && fileTime > 0)
        {
            DateTime dt = DateTime.FromFileTimeUtc(fileTime).ToLocalTime().Date;
            if (IsValidInstallDate(dt))
            {
                return dt;
            }
        }
        return null;
    }

    private static DateTime? TryParseInstallDate(object? val)
    {
        long? unixSeconds = val switch
        {
            int i when i > 0 => i,
            long l when l > 0 => l,
            _ => null
        };

        if (unixSeconds.HasValue)
        {
            DateTime dt = DateTimeOffset.FromUnixTimeSeconds(unixSeconds.Value).LocalDateTime.Date;
            if (IsValidInstallDate(dt))
            {
                return dt;
            }
        }
        return null;
    }

    /// <summary>Retrieves the Windows installation date from the registry without arbitrary day limits.</summary>
    /// <returns>Installation date or 30 days ago as an emergency fallback.</returns>
    public static DateTime GetWindowsInstallDate()
    {
        try
        {
            if (ThrowInGetInstallDateForTesting)
            {
                throw new InvalidOperationException("Simulated registry failure");
            }

            using RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key is not null)
            {
                DateTime? dt = TryParseInstallTime(key.GetValue("InstallTime"))
                    ?? TryParseInstallDate(key.GetValue("InstallDate"));
                if (dt.HasValue)
                {
                    return dt.Value;
                }
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Error(ex, "GetWindowsInstallDate failed");
        }
        return DateTime.Today.AddDays(-30);
    }

    /// <summary>
    /// Imports SRUM usage history into the given <see cref="TrafficHistoryFile"/> on first launch
    /// (when history is empty) from the Windows installation date.
    /// <para>On subsequent launches, only today's baseline is refreshed, ensuring zero startup lag.</para>
    /// </summary>
    public static async Task ImportAndSaveHistoryAsync(TrafficHistoryFile historyFile, CancellationToken ct = default)
    {
        try
        {
            DateTime todayDate = DateTime.Today;
            DateTime yesterday = todayDate.AddDays(-1);
            DateTime minStart = GetRetentionStart(todayDate);

            (DateTime Start, DateTime End)? backfillRange = ResolveBackfillRange(historyFile, minStart, yesterday);
            int historicalAdded = 0;

            if (backfillRange is (DateTime rangeStart, DateTime rangeEnd))
            {
                historicalAdded = await ImportHistoricalRecordsAsync(historyFile, rangeStart, rangeEnd, todayDate, ct);
            }

            if (minStart <= yesterday)
            {
                WriteReconcileWatermark(historyFile.FilePath, yesterday);
            }

            bool todayUpdated = await ImportTodayBaselineAsync(historyFile, todayDate, ct);

            if (historicalAdded > 0 || todayUpdated)
            {
                historyFile.Save();
                TrafficHistoryStore.NotifyHistoryUpdated();
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Error(ex, "ImportAndSaveHistoryAsync failed");
        }
    }

    private static DateTime GetRetentionStart(DateTime todayDate)
    {
        DateTime start = GetWindowsInstallDate().Date;
        DateTime maxRetentionStart = todayDate.AddDays(-60);
        return start < maxRetentionStart ? maxRetentionStart : start;
    }

    internal static string GetReconcileWatermarkPath(string historyFilePath)
    {
        return historyFilePath + ".reconciled";
    }

    internal static DateTime? ReadReconcileWatermark(string historyFilePath)
    {
        try
        {
            string path = GetReconcileWatermarkPath(historyFilePath);
            if (!File.Exists(path))
            {
                return null;
            }

            string raw = File.ReadAllText(path).Trim();
            return DateTime.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed)
                ? parsed.Date
                : null;
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Debug(ex, "Failed to read SRUM reconcile watermark");
            return null;
        }
    }

    internal static void WriteReconcileWatermark(string historyFilePath, DateTime date)
    {
        try
        {
            string path = GetReconcileWatermarkPath(historyFilePath);
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(path, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Debug(ex, "Failed to write SRUM reconcile watermark");
        }
    }

    internal static (DateTime Start, DateTime End)? ResolveBackfillRange(
        TrafficHistoryFile historyFile, DateTime minStart, DateTime yesterday)
    {
        if (minStart > yesterday)
        {
            return null;
        }

        DateTime? reconciledDate = ReadReconcileWatermark(historyFile.FilePath);
        if (reconciledDate is DateTime wm)
        {
            DateTime nextStart = wm.AddDays(1);
            DateTime effectiveStart = nextStart > minStart ? nextStart : minStart;
            return effectiveStart <= yesterday ? (effectiveStart, yesterday) : null;
        }

        HashSet<DateTime> nonImportedDays = [];
        foreach (DailyRecord r in historyFile.GetAllRecords())
        {
            if (r.Year < 1 || r.Month is < 1 or > 12 || r.Day < 1)
            {
                continue;
            }

            if (!string.Equals(r.Source, "WindowsImport", StringComparison.OrdinalIgnoreCase))
            {
                nonImportedDays.Add(new DateTime(r.Year, r.Month, r.Day, 0, 0, 0, DateTimeKind.Unspecified));
            }
        }

        DateTime? earliest = null;
        DateTime? latest = null;
        for (DateTime d = minStart; d <= yesterday; d = d.AddDays(1))
        {
            if (!historyFile.HasRecordOn(d) || nonImportedDays.Contains(d))
            {
                earliest ??= d;
                latest = d;
            }
        }

        return earliest.HasValue && latest.HasValue ? (earliest.Value, latest.Value) : null;
    }

    /// <summary>
    /// Refreshes network usage strictly for the current date (<see cref="DateTime.Today"/>)
    /// without querying long-range historical records or touching the SRUM ESE database.
    /// </summary>
    public static async Task RefreshTodayUsageAsync(TrafficHistoryFile historyFile, CancellationToken ct = default)
    {
        try
        {
            DateTime todayDate = DateTime.Today;
            bool todayUpdated = await ImportTodayBaselineAsync(historyFile, todayDate, ct);
            if (todayUpdated)
            {
                historyFile.Save();
                TrafficHistoryStore.NotifyHistoryUpdated();
                Diagnostics.Log.Debug("Refreshed today's network usage baseline from Windows");
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Error(ex, "RefreshTodayUsageAsync failed");
        }
    }

    private static (DateTime Start, DateTime End) ClampImportRange(DateTime start, DateTime end)
    {
        DateTime maxAllowed = DateTime.Today;
        DateTime effectiveEnd = end.Date > maxAllowed ? maxAllowed : end.Date;

        DateTime earliestAllowed = DateTime.Today.AddDays(-60);
        DateTime effectiveStart = start.Date < earliestAllowed ? earliestAllowed : start.Date;

        return (effectiveStart, effectiveEnd);
    }

    private static async Task<List<WindowsNetworkUsageRecord>> FetchRangeRecordsAsync(
        DateTime start, DateTime end, CancellationToken ct)
    {
        List<WindowsNetworkUsageRecord> records = await EseNetworkUsageReader.ReadUsageAsync(start, end, ct);
        return records.Count > 0 ? records : await GetUsageAsync(start, end, ct);
    }

    private static (long TotalDown, long TotalUp) MergeRecords(
        TrafficHistoryFile historyFile, List<WindowsNetworkUsageRecord> records, HashSet<string> uniqueDays)
    {
        long totalDown = 0;
        long totalUp = 0;
        foreach (WindowsNetworkUsageRecord r in records)
        {
            if (r.DownBytes <= 0 && r.UpBytes <= 0)
            {
                continue;
            }

            if (!MergeHistoricalRecord(historyFile, r, DateTime.Today))
            {
                continue;
            }

            uniqueDays.Add(r.Date);
            totalDown += r.DownBytes;
            totalUp += r.UpBytes;
        }
        return (totalDown, totalUp);
    }

    /// <summary>
    /// Imports network usage history for a user-specified date range, merging records
    /// strictly when non-zero traffic is present.
    /// </summary>
    public static async Task<WindowsUsageImportResult> ImportDateRangeAsync(
        TrafficHistoryFile historyFile, DateTime start, DateTime end, CancellationToken ct = default)
    {
        if (ImportDateRangeAsyncOverride is not null)
        {
            return await ImportDateRangeAsyncOverride(historyFile, start, end, ct);
        }

        try
        {
            if (start.Date > end.Date)
            {
                return new WindowsUsageImportResult
                {
                    Success = false,
                    ErrorMessage = "Start date must be before or equal to End date.",
                };
            }

            (DateTime startDate, DateTime endDate) = ClampImportRange(start, end);
            List<WindowsNetworkUsageRecord> allRecords = await FetchRangeRecordsAsync(startDate, endDate, ct);

            HashSet<string> uniqueDays = [];
            (long totalDown, long totalUp) = MergeRecords(historyFile, allRecords, uniqueDays);

            (bool todayUpdated, long todayDownAdded, long todayUpAdded) = endDate >= DateTime.Today
                ? await ImportTodayBaselineWithTotalsAsync(historyFile, DateTime.Today, ct)
                : (false, 0L, 0L);
            if (todayUpdated)
            {
                uniqueDays.Add(DateTime.Today.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture));
                totalDown += todayDownAdded;
                totalUp += todayUpAdded;
            }

            int addedCount = uniqueDays.Count;
            if (addedCount > 0)
            {
                historyFile.Save();
                TrafficHistoryStore.NotifyHistoryUpdated();
                Diagnostics.Log.Info($"Imported {addedCount} day(s) of Windows network usage ({startDate:dd-MM-yyyy} to {endDate:dd-MM-yyyy})");
            }
            else
            {
                Diagnostics.Log.Info($"Windows network usage import checked ({startDate:dd-MM-yyyy} to {endDate:dd-MM-yyyy}): no new data");
            }

            DateTime yesterday = DateTime.Today.AddDays(-1);
            DateTime minStart = GetRetentionStart(DateTime.Today);
            if (startDate <= minStart && endDate >= yesterday && minStart <= yesterday)
            {
                WriteReconcileWatermark(historyFile.FilePath, yesterday);
            }

            string? infoMsg = null;
            if (addedCount == 0)
            {
                infoMsg = allRecords.Count == 0
                    ? "No network activity found in Windows for this range. (Note: Windows only retains the last 60 days of activity.)"
                    : "Selected date range is already up to date in LocalTelemetry.";
            }

            return new WindowsUsageImportResult
            {
                Success = true,
                DaysImported = addedCount,
                DownBytes = totalDown,
                UpBytes = totalUp,
                Message = infoMsg,
            };
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Error(ex, "ImportDateRangeAsync failed");
            return new WindowsUsageImportResult
            {
                Success = false,
                ErrorMessage = ex.Message,
            };
        }
    }

    private static async Task<int> ImportHistoricalRecordsAsync(
        TrafficHistoryFile historyFile, DateTime start, DateTime end, DateTime todayDate, CancellationToken ct)
    {
        List<WindowsNetworkUsageRecord> allRecords = await EseNetworkUsageReader.ReadUsageAsync(start, end, ct);
        Diagnostics.Log.Debug($"Windows network history scan found {allRecords.Count} records ({start:dd-MM-yyyy} to {end:dd-MM-yyyy})");

        if (allRecords.Count == 0)
        {
            Diagnostics.Log.Debug("System database returned no entries, falling back to Windows Network API");
            allRecords = await GetUsageAsync(start, end, ct);
        }

        HashSet<string> uniqueDays = [];
        foreach (WindowsNetworkUsageRecord r in allRecords)
        {
            if (r.DownBytes <= 0 && r.UpBytes <= 0)
            {
                continue;
            }

            if (MergeHistoricalRecord(historyFile, r, todayDate))
            {
                uniqueDays.Add(r.Date);
            }
        }

        int historicalAdded = uniqueDays.Count;

        if (historicalAdded > 0)
        {
            Diagnostics.Log.Info($"Imported {historicalAdded} days of network usage history ({start:dd-MM-yyyy} to {end:dd-MM-yyyy})");
        }
        else
        {
            Diagnostics.Log.Debug("Network usage history is up to date");
        }

        return historicalAdded;
    }

    private static bool MergeHistoricalRecord(TrafficHistoryFile historyFile, WindowsNetworkUsageRecord r, DateTime todayDate)
    {
        string[] parts = r.Date.Split('-');
        if (parts.Length != 3 || !int.TryParse(parts[0], out int day) || !int.TryParse(parts[1], out int month) || !int.TryParse(parts[2], out int year))
        {
            return false;
        }

        if (year == todayDate.Year && month == todayDate.Month && day == todayDate.Day)
        {
            return false;
        }

        DailyRecord? existing = historyFile.Find(year, month, day, r.InterfaceType);
        if (existing.HasValue)
        {
            long existingTotal = existing.Value.UpBytes + existing.Value.DownBytes;
            long srumTotal = r.UpBytes + r.DownBytes;
            if (srumTotal <= existingTotal)
            {
                if (!string.Equals(existing.Value.Source, "WindowsImport", StringComparison.OrdinalIgnoreCase))
                {
                    historyFile.SetDay(year, month, day, existing.Value.DownBytes, existing.Value.UpBytes, r.InterfaceType, "WindowsImport");
                    return true;
                }

                return false;
            }
        }

        historyFile.SetDay(year, month, day, r.DownBytes, r.UpBytes, r.InterfaceType, "WindowsImport");
        return true;
    }

    private static async Task<bool> ImportTodayBaselineAsync(TrafficHistoryFile historyFile, DateTime todayDate, CancellationToken ct)
    {
        (bool updated, _, _) = await ImportTodayBaselineWithTotalsAsync(historyFile, todayDate, ct);
        return updated;
    }

    private static async Task<(bool Updated, long DownAdded, long UpAdded)> ImportTodayBaselineWithTotalsAsync(
        TrafficHistoryFile historyFile, DateTime todayDate, CancellationToken ct)
    {
        bool todayUpdated = false;
        long downAdded = 0;
        long upAdded = 0;
        try
        {
            DateTime now = DateTime.Now;
            List<WindowsNetworkUsageRecord> todayRecords = await GetUsageAsync(todayDate, now, ct);
            foreach (WindowsNetworkUsageRecord tr in todayRecords)
            {
                if (tr.DownBytes <= 0 && tr.UpBytes <= 0)
                {
                    continue;
                }

                DailyRecord? curToday = historyFile.Find(todayDate.Year, todayDate.Month, todayDate.Day, tr.InterfaceType);
                if (!curToday.HasValue)
                {
                    historyFile.SetDay(todayDate.Year, todayDate.Month, todayDate.Day, tr.DownBytes, tr.UpBytes, tr.InterfaceType, "WindowsImport");
                    todayUpdated = true;
                    downAdded += tr.DownBytes;
                    upAdded += tr.UpBytes;
                    Diagnostics.Log.Debug($"Today's network usage baseline with download {Metrics.Format("net_down", new() { NetDownBps = tr.DownBytes }, false, false).Replace("/s", "")}, upload {Metrics.Format("net_up", new() { NetUpBps = tr.UpBytes }, false, false).Replace("/s", "")}");
                }
                else
                {
                    long existingTotal = curToday.Value.UpBytes + curToday.Value.DownBytes;
                    long winTotal = tr.UpBytes + tr.DownBytes;
                    if (winTotal > existingTotal)
                    {
                        long finalDown = Math.Max(curToday.Value.DownBytes, tr.DownBytes);
                        long finalUp = Math.Max(curToday.Value.UpBytes, tr.UpBytes);
                        historyFile.SetDay(todayDate.Year, todayDate.Month, todayDate.Day, finalDown, finalUp, tr.InterfaceType, "WindowsImport");
                        todayUpdated = true;
                        downAdded += Math.Max(0, finalDown - curToday.Value.DownBytes);
                        upAdded += Math.Max(0, finalUp - curToday.Value.UpBytes);
                        Diagnostics.Log.Debug($"Updated today's network usage baseline with download {Metrics.Format("net_down", new() { NetDownBps = finalDown }, false, false).Replace("/s", "")}, upload {Metrics.Format("net_up", new() { NetUpBps = finalUp }, false, false).Replace("/s", "")}");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Debug(ex, "Today baseline query skipped");
        }
        return (todayUpdated, downAdded, upAdded);
    }
}

/// <summary>Describes a single day's network usage from SRUM data.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsNetworkUsageRecord
{
    /// <summary>Date string in <c>"dd-MM-yyyy"</c> format.</summary>
    public string Date { get; set; } = string.Empty;
    /// <summary>Network interface type description (e.g. <c>"Ethernet"</c>, <c>"WiFi"</c>, <c>"ESE Import"</c>).</summary>
    public string InterfaceType { get; set; } = string.Empty;
    /// <summary>Total bytes downloaded on this date.</summary>
    public long DownBytes { get; set; }
    /// <summary>Total bytes uploaded on this date.</summary>
    public long UpBytes { get; set; }
}

/// <summary>Result summary returned after a manual Windows usage import.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsUsageImportResult
{
    /// <summary>Whether the import operation completed successfully.</summary>
    public bool Success { get; set; }
    /// <summary>Number of day records added or updated.</summary>
    public int DaysImported { get; set; }
    /// <summary>Total download bytes merged during this import.</summary>
    public long DownBytes { get; set; }
    /// <summary>Total upload bytes merged during this import.</summary>
    public long UpBytes { get; set; }
    /// <summary>Error message if the import failed.</summary>
    public string? ErrorMessage { get; set; }
    /// <summary>Informational feedback message for the user.</summary>
    public string? Message { get; set; }
}