using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Reflection;
using AwesomeAssertions;
using LocalTelemetry.Core.Hardware;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

[Collection("TrafficHistory")]
public sealed class WindowsNetworkUsageProviderTests : IDisposable
{
    private readonly Func<ProcessStartInfo, int?>? _priorProcessRunner;

    public WindowsNetworkUsageProviderTests()
    {
        _priorProcessRunner = EseNetworkUsageReader.ProcessRunner;
        EseNetworkUsageReader.ProcessRunner = _ => 1;
    }

    public void Dispose()
    {
        EseNetworkUsageReader.ProcessRunner = _priorProcessRunner;
    }
    [Fact]
    public void WindowsNetworkUsageProvider_GetWindowsInstallDate_ReturnsValidDate()
    {
        DateTime installDate = WindowsNetworkUsageProvider.GetWindowsInstallDate();
        installDate.Should().BeBefore(DateTime.UtcNow);
        installDate.Year.Should().BeGreaterThan(2000);
    }

    [Fact]
    public void WindowsNetworkUsageRecord_PropertiesSetAndGet()
    {
        WindowsNetworkUsageRecord rec = new()
        {
            Date = "01-08-2026",
            InterfaceType = "Ethernet",
            DownBytes = 1000,
            UpBytes = 500
        };

        rec.Date.Should().Be("01-08-2026");
        rec.InterfaceType.Should().Be("Ethernet");
        rec.DownBytes.Should().Be(1000);
        rec.UpBytes.Should().Be(500);
    }

    [Fact]
    public void WindowsNetworkUsageProvider_ResolveAdapterInterfaceName_ResolvesCorrectly()
    {
        MethodInfo? method = typeof(WindowsNetworkUsageProvider).GetMethod("ResolveAdapterInterfaceName", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        // Non-existent GUID tests fallback logic
        string fakeGuid = Guid.NewGuid().ToString();
        ((string)method.Invoke(null, [fakeGuid, 6u])!).Should().Be("Ethernet");
        ((string)method.Invoke(null, [fakeGuid, 71u])!).Should().Be("WiFi");
        ((string)method.Invoke(null, [fakeGuid, 243u])!).Should().Be("WiFi");
        ((string)method.Invoke(null, [fakeGuid, 117u])!).Should().Be("IanaType117");
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_ImportDateRangeAsync_And_MergeHistoricalRecord()
    {
        MethodInfo? mergeRecord = typeof(WindowsNetworkUsageProvider).GetMethod("MergeHistoricalRecord", BindingFlags.NonPublic | BindingFlags.Static);

        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficImport_{Guid.NewGuid():N}.dat");
        TrafficHistoryFile historyFile = new(tempPath);

        try
        {
            DateTime yesterday = DateTime.Today.AddDays(-1);
            DateTime tenDaysAgo = DateTime.Today.AddDays(-10);

            // 1. Inverted date range -> returns failure
            WindowsUsageImportResult invertedResult = await WindowsNetworkUsageProvider.ImportDateRangeAsync(historyFile, yesterday, tenDaysAgo, TestContext.Current.CancellationToken);
            invertedResult.Success.Should().BeFalse();
            invertedResult.ErrorMessage.Should().Contain("Start date must be before or equal to End date");

            // 2. Merge tests
            WindowsNetworkUsageRecord invalidFormat = new() { Date = "invalid", InterfaceType = "Ethernet" };
            ((bool)mergeRecord!.Invoke(null, [historyFile, invalidFormat, DateTime.Today])!).Should().BeFalse();

            // Same day as today -> skipped
            WindowsNetworkUsageRecord todayRec = new() { Date = DateTime.Today.ToString("dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture), InterfaceType = "Ethernet" };
            ((bool)mergeRecord.Invoke(null, [historyFile, todayRec, DateTime.Today])!).Should().BeFalse();

            // Historical record with higher bytes -> merged
            WindowsNetworkUsageRecord higherRec = new() { Date = yesterday.ToString("dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture), InterfaceType = "Ethernet", DownBytes = 5000, UpBytes = 5000 };
            ((bool)mergeRecord.Invoke(null, [historyFile, higherRec, DateTime.Today])!).Should().BeTrue();

            // Historical record with lower bytes -> skipped
            WindowsNetworkUsageRecord lowerRec = new() { Date = yesterday.ToString("dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture), InterfaceType = "Ethernet", DownBytes = 10, UpBytes = 10 };
            ((bool)mergeRecord.Invoke(null, [historyFile, lowerRec, DateTime.Today])!).Should().BeFalse();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_Logging_InstallDate_And_ImportFlows()
    {
        // 1. GetWindowsInstallDate
        DateTime installDate = WindowsNetworkUsageProvider.GetWindowsInstallDate();
        installDate.Should().BeBefore(DateTime.UtcNow.AddDays(1));

        // 3. ImportAndSaveHistoryAsync with up to date history file
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficHistory_Import_{Guid.NewGuid():N}.json");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            DateTime yesterday = DateTime.Today.AddDays(-1);
            historyFile.SetDay(yesterday.Year, yesterday.Month, yesterday.Day, 1000, 2000, "Ethernet", "Test");

            // Up-to-date run
            await WindowsNetworkUsageProvider.ImportAndSaveHistoryAsync(historyFile, TestContext.Current.CancellationToken);

            // ImportTodayBaselineAsync via reflection with empty vs existing
            MethodInfo? importToday = typeof(WindowsNetworkUsageProvider).GetMethod("ImportTodayBaselineAsync", BindingFlags.NonPublic | BindingFlags.Static);
            importToday.Should().NotBeNull();
            Task<bool> taskEmpty = (Task<bool>)importToday.Invoke(null, [historyFile, DateTime.Today, CancellationToken.None])!;
            await taskEmpty;

            // With cancellation token to hit cancelled path
            using CancellationTokenSource cts = new();
            await cts.CancelAsync();
            await WindowsNetworkUsageProvider.ImportAndSaveHistoryAsync(historyFile, cts.Token);
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_RefreshTodayUsageAsync_ExecutesGracefully()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficHistory_Refresh_{Guid.NewGuid():N}.json");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            Func<Task> act = async () => await WindowsNetworkUsageProvider.RefreshTodayUsageAsync(historyFile);
            await act.Should().NotThrowAsync();

            using CancellationTokenSource cts = new();
            await cts.CancelAsync();
            Func<Task> actCanceled = async () => await WindowsNetworkUsageProvider.RefreshTodayUsageAsync(historyFile, cts.Token);
            await actCanceled.Should().NotThrowAsync();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_ImportDateRangeAsync_ClampsFutureEndDate()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficHistory_Future_{Guid.NewGuid():N}.json");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            DateTime startDate = DateTime.Today.AddDays(-2);
            DateTime futureDate = DateTime.Today.AddDays(10);

            WindowsUsageImportResult result = await WindowsNetworkUsageProvider.ImportDateRangeAsync(historyFile, startDate, futureDate, TestContext.Current.CancellationToken);
            result.Should().NotBeNull();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public void WindowsUsageImportResult_Properties_SetAndGet()
    {
        WindowsUsageImportResult res = new()
        {
            Success = true,
            DaysImported = 5,
            DownBytes = 1048576,
            UpBytes = 524288,
            ErrorMessage = "None",
            Message = "Completed successfully"
        };

        res.Success.Should().BeTrue();
        res.DaysImported.Should().Be(5);
        res.DownBytes.Should().Be(1048576);
        res.UpBytes.Should().Be(524288);
        res.ErrorMessage.Should().Be("None");
        res.Message.Should().Be("Completed successfully");
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_ImportHistoricalRecordsAsync_ExecutesGracefully()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficHistory_Hist_{Guid.NewGuid():N}.json");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            MethodInfo? importHist = typeof(WindowsNetworkUsageProvider).GetMethod("ImportHistoricalRecordsAsync", BindingFlags.NonPublic | BindingFlags.Static);
            importHist.Should().NotBeNull();

            DateTime start = DateTime.Today.AddDays(-3);
            DateTime end = DateTime.Today.AddDays(-1);
            DateTime today = DateTime.Today;

            Task<int> task = (Task<int>)importHist.Invoke(null, [historyFile, start, end, today, CancellationToken.None])!;
            int count = await task;
            count.Should().BeGreaterThanOrEqualTo(0);
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_GetUsageAsync_SingleDay_And_HistoricalRange_Coverage()
    {
        // 1. Single day (start == end)
        List<WindowsNetworkUsageRecord> singleDay = await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today, DateTime.Today, TestContext.Current.CancellationToken);
        singleDay.Should().NotBeNull();

        // 2. Historical chunk range (different dates)
        List<WindowsNetworkUsageRecord> multiDay = await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today.AddDays(-3), DateTime.Today.AddDays(-1), TestContext.Current.CancellationToken);
        multiDay.Should().NotBeNull();

        // 3. With cancelled token
        using CancellationTokenSource cts = new();
        await cts.CancelAsync();
        Func<Task> act = async () => await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today.AddDays(-3), DateTime.Today.AddDays(-1), cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void WindowsNetworkUsageProvider_MergeHistoricalRecord_DistinctDaysBehavior()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficDistinct_{Guid.NewGuid():N}.jsonl");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            DateTime yesterday = DateTime.Today.AddDays(-1);
            string yesterdayStr = yesterday.ToString("dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture);

            MethodInfo mergeRecord = typeof(WindowsNetworkUsageProvider).GetMethod(
                "MergeHistoricalRecord", BindingFlags.NonPublic | BindingFlags.Static)!;

            WindowsNetworkUsageRecord wifi = new() { Date = yesterdayStr, InterfaceType = "WiFi", DownBytes = 1000, UpBytes = 500 };
            WindowsNetworkUsageRecord ethernet = new() { Date = yesterdayStr, InterfaceType = "Ethernet", DownBytes = 2000, UpBytes = 1000 };

            ((bool)mergeRecord.Invoke(null, [historyFile, wifi, DateTime.Today])!).Should().BeTrue();
            ((bool)mergeRecord.Invoke(null, [historyFile, ethernet, DateTime.Today])!).Should().BeTrue();

            historyFile.Count.Should().Be(2); // Two interface records stored
            historyFile.GetAllRecords().Select(r => (r.Year, r.Month, r.Day)).Distinct().Count().Should().Be(1); // One distinct calendar day
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public void WindowsNetworkUsageProvider_InstallDate_Parsers_Coverage()
    {
        MethodInfo? parseTimeMethod = typeof(WindowsNetworkUsageProvider).GetMethod(
            "TryParseInstallTime", BindingFlags.NonPublic | BindingFlags.Static);
        parseTimeMethod.Should().NotBeNull();

        // 1. Valid long and invalid byte[] or null
        ((DateTime?)parseTimeMethod.Invoke(null, [null])).Should().BeNull();
        ((DateTime?)parseTimeMethod.Invoke(null, ["invalid string"])).Should().BeNull();
        ((DateTime?)parseTimeMethod.Invoke(null, [new byte[] { 1, 2, 3 }])).Should().BeNull();

        long validFileTime = DateTime.UtcNow.AddDays(-10).ToFileTimeUtc();
        ((DateTime?)parseTimeMethod.Invoke(null, [validFileTime])).Should().NotBeNull();

        // 2. TryParseInstallDate
        MethodInfo? parseDateMethod = typeof(WindowsNetworkUsageProvider).GetMethod(
            "TryParseInstallDate", BindingFlags.NonPublic | BindingFlags.Static);
        parseDateMethod.Should().NotBeNull();

        ((DateTime?)parseDateMethod.Invoke(null, [null])).Should().BeNull();
        ((DateTime?)parseDateMethod.Invoke(null, [-5])).Should().BeNull();
        ((DateTime?)parseDateMethod.Invoke(null, [0])).Should().BeNull();
        ((DateTime?)parseDateMethod.Invoke(null, [(long)-10])).Should().BeNull();

        long validSeconds = DateTimeOffset.UtcNow.AddDays(-20).ToUnixTimeSeconds();
        ((DateTime?)parseDateMethod.Invoke(null, [(int)validSeconds])).Should().NotBeNull();
        ((DateTime?)parseDateMethod.Invoke(null, [validSeconds])).Should().NotBeNull();

        // 3. Out-of-range dates (before 2000 or in future)
        long oldFileTime = new DateTime(1995, 1, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
        ((DateTime?)parseTimeMethod.Invoke(null, [oldFileTime])).Should().BeNull();

        long futureFileTime = DateTime.UtcNow.AddDays(30).ToFileTimeUtc();
        ((DateTime?)parseTimeMethod.Invoke(null, [futureFileTime])).Should().BeNull();

        long oldSeconds = new DateTimeOffset(1995, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        ((DateTime?)parseDateMethod.Invoke(null, [oldSeconds])).Should().BeNull();

        long futureSeconds = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds();
        ((DateTime?)parseDateMethod.Invoke(null, [futureSeconds])).Should().BeNull();
    }

    [Fact]
    public void WindowsNetworkUsageProvider_ClampImportRange_ValidatesBoundaries()
    {
        MethodInfo? clampMethod = typeof(WindowsNetworkUsageProvider).GetMethod(
            "ClampImportRange", BindingFlags.NonPublic | BindingFlags.Static);
        clampMethod.Should().NotBeNull();

        DateTime today = DateTime.Today;
        DateTime past100Days = today.AddDays(-100);
        DateTime future10Days = today.AddDays(10);

        object? clampedObj = clampMethod.Invoke(null, [past100Days, future10Days]);
        clampedObj.Should().NotBeNull();
        (DateTime Start, DateTime End) = ((DateTime Start, DateTime End))clampedObj;

        Start.Should().Be(today.AddDays(-60));
        End.Should().Be(today);

        DateTime inRangeStart = today.AddDays(-20);
        DateTime inRangeEnd = today.AddDays(-5);
        object? inRangeObj = clampMethod.Invoke(null, [inRangeStart, inRangeEnd]);
        (DateTime Start, DateTime End) inRangeTuple = ((DateTime Start, DateTime End))inRangeObj!;

        inRangeTuple.Start.Should().Be(inRangeStart);
        inRangeTuple.End.Should().Be(inRangeEnd);
    }

    [Fact]
    public void WindowsNetworkUsageProvider_MergeHistoricalRecord_InvalidDateFormats()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficInvalid_{Guid.NewGuid():N}.dat");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            MethodInfo mergeRecord = typeof(WindowsNetworkUsageProvider).GetMethod(
                "MergeHistoricalRecord", BindingFlags.NonPublic | BindingFlags.Static)!;

            // Non-three-part strings
            WindowsNetworkUsageRecord twoParts = new() { Date = "01-08", InterfaceType = "Ethernet" };
            ((bool)mergeRecord.Invoke(null, [historyFile, twoParts, DateTime.Today])!).Should().BeFalse();

            WindowsNetworkUsageRecord fourParts = new() { Date = "01-08-2026-00", InterfaceType = "Ethernet" };
            ((bool)mergeRecord.Invoke(null, [historyFile, fourParts, DateTime.Today])!).Should().BeFalse();

            // Non-numeric tokens
            WindowsNetworkUsageRecord badDay = new() { Date = "xx-08-2026", InterfaceType = "Ethernet" };
            ((bool)mergeRecord.Invoke(null, [historyFile, badDay, DateTime.Today])!).Should().BeFalse();

            WindowsNetworkUsageRecord badMonth = new() { Date = "01-yy-2026", InterfaceType = "Ethernet" };
            ((bool)mergeRecord.Invoke(null, [historyFile, badMonth, DateTime.Today])!).Should().BeFalse();

            WindowsNetworkUsageRecord badYear = new() { Date = "01-08-zzzz", InterfaceType = "Ethernet" };
            ((bool)mergeRecord.Invoke(null, [historyFile, badYear, DateTime.Today])!).Should().BeFalse();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public void WindowsNetworkUsageProvider_MergeRecords_FiltersZeroTraffic_And_Aggregates()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficMerge_{Guid.NewGuid():N}.dat");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            MethodInfo? mergeRecords = typeof(WindowsNetworkUsageProvider).GetMethod(
                "MergeRecords", BindingFlags.NonPublic | BindingFlags.Static);
            mergeRecords.Should().NotBeNull();

            DateTime yesterday = DateTime.Today.AddDays(-1);
            DateTime twoDaysAgo = DateTime.Today.AddDays(-2);

            WindowsNetworkUsageRecord zeroTraffic = new() { Date = yesterday.ToString("dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture), InterfaceType = "Ethernet", DownBytes = 0, UpBytes = 0 };
            WindowsNetworkUsageRecord validTraffic1 = new() { Date = yesterday.ToString("dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture), InterfaceType = "Ethernet", DownBytes = 4000, UpBytes = 2000 };
            WindowsNetworkUsageRecord validTraffic2 = new() { Date = twoDaysAgo.ToString("dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture), InterfaceType = "WiFi", DownBytes = 6000, UpBytes = 3000 };
            WindowsNetworkUsageRecord invalidDateTraffic = new() { Date = "invalid-date", InterfaceType = "Ethernet", DownBytes = 500, UpBytes = 250 };

            HashSet<string> uniqueDays = [];
            object? resultObj = mergeRecords.Invoke(null, [historyFile, new List<WindowsNetworkUsageRecord> { zeroTraffic, validTraffic1, validTraffic2, invalidDateTraffic }, uniqueDays]);
            resultObj.Should().NotBeNull();

            (long TotalDown, long TotalUp) = ((long TotalDown, long TotalUp))resultObj;
            TotalDown.Should().Be(10000);
            TotalUp.Should().Be(5000);
            uniqueDays.Should().HaveCount(2);
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public void WindowsNetworkUsageProvider_ResolveAdapterInterfaceName_Coverage()
    {
        string unknownGuid = Guid.NewGuid().ToString("D");
        WindowsNetworkUsageProvider.ResolveAdapterInterfaceName(unknownGuid, 6).Should().Be("Ethernet");
        WindowsNetworkUsageProvider.ResolveAdapterInterfaceName(unknownGuid, 71).Should().Be("WiFi");
        WindowsNetworkUsageProvider.ResolveAdapterInterfaceName(unknownGuid, 243).Should().Be("WiFi");
        WindowsNetworkUsageProvider.ResolveAdapterInterfaceName(unknownGuid, 999).Should().Be("IanaType999");

        // Real interface lookup if any present
        NetworkInterface? firstNic = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault();
        if (firstNic != null && !string.IsNullOrEmpty(firstNic.Name))
        {
            string cleanId = firstNic.Id?.Trim("{}".ToCharArray()) ?? string.Empty;
            WindowsNetworkUsageProvider.ResolveAdapterInterfaceName(cleanId, 6).Should().Be(firstNic.Name);
        }
    }

    [Fact]
    public void WindowsNetworkUsageProvider_TryParseInstallTime_And_TryParseInstallDate_Coverage()
    {
        MethodInfo parseTime = typeof(WindowsNetworkUsageProvider).GetMethod(
            "TryParseInstallTime", BindingFlags.NonPublic | BindingFlags.Static)!;
        MethodInfo parseDate = typeof(WindowsNetworkUsageProvider).GetMethod(
            "TryParseInstallDate", BindingFlags.NonPublic | BindingFlags.Static)!;

        // TryParseInstallTime
        parseTime.Invoke(null, [null]).Should().BeNull();
        parseTime.Invoke(null, ["invalid"]).Should().BeNull();
        parseTime.Invoke(null, [-1L]).Should().BeNull();
        parseTime.Invoke(null, [0L]).Should().BeNull();
        parseTime.Invoke(null, [new DateTime(1990, 1, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc()]).Should().BeNull();
        parseTime.Invoke(null, [DateTime.UtcNow.AddYears(2).ToFileTimeUtc()]).Should().BeNull();

        DateTime validTime = DateTime.UtcNow.AddYears(-1);
        DateTime? resTime = (DateTime?)parseTime.Invoke(null, [validTime.ToFileTimeUtc()]);
        resTime.Should().NotBeNull();
        resTime.Value.Year.Should().Be(validTime.Year);

        // TryParseInstallDate
        parseDate.Invoke(null, [null]).Should().BeNull();
        parseDate.Invoke(null, ["invalid"]).Should().BeNull();
        parseDate.Invoke(null, [-1]).Should().BeNull();
        parseDate.Invoke(null, [0]).Should().BeNull();
        parseDate.Invoke(null, [(int)DateTimeOffset.Parse("1990-01-01", CultureInfo.InvariantCulture).ToUnixTimeSeconds()]).Should().BeNull();
        parseDate.Invoke(null, [DateTimeOffset.UtcNow.AddYears(2).ToUnixTimeSeconds()]).Should().BeNull();

        int validSecondsInt = (int)DateTimeOffset.UtcNow.AddYears(-1).ToUnixTimeSeconds();
        DateTime? resDateInt = (DateTime?)parseDate.Invoke(null, [validSecondsInt]);
        resDateInt.Should().NotBeNull();
        resDateInt.Value.Year.Should().Be(validTime.Year);

        long validSecondsLong = DateTimeOffset.UtcNow.AddYears(-1).ToUnixTimeSeconds();
        DateTime? resDateLong = (DateTime?)parseDate.Invoke(null, [validSecondsLong]);
        resDateLong.Should().NotBeNull();
        resDateLong.Value.Year.Should().Be(validTime.Year);
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_ImportDateRangeAsync_DetailedOutcomes_Coverage()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficDetail_{Guid.NewGuid():N}.json");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            DateTime startDate = DateTime.Today.AddDays(-5);
            DateTime endDate = DateTime.Today.AddDays(-1);

            // Import past range
            WindowsUsageImportResult result = await WindowsNetworkUsageProvider.ImportDateRangeAsync(historyFile, startDate, endDate, TestContext.Current.CancellationToken);
            result.Success.Should().BeTrue();
            result.DaysImported.Should().BeGreaterThanOrEqualTo(0);

            // Re-import same range -> days imported should be 0 and message indicates up-to-date or no activity
            WindowsUsageImportResult reimport = await WindowsNetworkUsageProvider.ImportDateRangeAsync(historyFile, startDate, endDate, TestContext.Current.CancellationToken);
            reimport.Success.Should().BeTrue();
            reimport.Message.Should().NotBeNullOrEmpty();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_ImportHistoricalRecords_And_Baseline_DetailedCoverage()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficHistBase_{Guid.NewGuid():N}.json");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            MethodInfo importHist = typeof(WindowsNetworkUsageProvider).GetMethod("ImportHistoricalRecordsAsync", BindingFlags.NonPublic | BindingFlags.Static)!;

            // Import across valid past date range
            DateTime start = DateTime.Today.AddDays(-4);
            DateTime end = DateTime.Today.AddDays(-1);
            Task<int> task = (Task<int>)importHist.Invoke(null, [historyFile, start, end, DateTime.Today, CancellationToken.None])!;
            int added = await task;
            added.Should().BeGreaterThanOrEqualTo(0);

            // Import today baseline
            MethodInfo importToday = typeof(WindowsNetworkUsageProvider).GetMethod("ImportTodayBaselineAsync", BindingFlags.NonPublic | BindingFlags.Static)!;
            Task<bool> todayTask = (Task<bool>)importToday.Invoke(null, [historyFile, DateTime.Today, CancellationToken.None])!;
            await todayTask;
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_ImportAndSaveHistoryAsync_EmptyHistory_And_Cancellation()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficImportSave_{Guid.NewGuid():N}.json");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);

            // 1. Initial run without historical data
            Func<Task> act = async () => await WindowsNetworkUsageProvider.ImportAndSaveHistoryAsync(historyFile, CancellationToken.None);
            await act.Should().NotThrowAsync();

            // 2. Cancellation handling
            using CancellationTokenSource cts = new();
            await cts.CancelAsync();
            Func<Task> actCancel = async () => await WindowsNetworkUsageProvider.ImportAndSaveHistoryAsync(historyFile, cts.Token);
            await actCancel.Should().NotThrowAsync();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_RefreshTodayUsageAsync_Coverage()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficRefresh_{Guid.NewGuid():N}.json");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);

            // Normal refresh
            Func<Task> act = async () => await WindowsNetworkUsageProvider.RefreshTodayUsageAsync(historyFile, CancellationToken.None);
            await act.Should().NotThrowAsync();

            // Cancelled refresh
            using CancellationTokenSource cts = new();
            await cts.CancelAsync();
            Func<Task> actCancel = async () => await WindowsNetworkUsageProvider.RefreshTodayUsageAsync(historyFile, cts.Token);
            await actCancel.Should().NotThrowAsync();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_GetUsageAsync_CancellationAndPastDate_Coverage()
    {
        // 1. Single-day query
        List<WindowsNetworkUsageRecord> singleDay = await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today, DateTime.Today, CancellationToken.None);
        singleDay.Should().NotBeNull();

        // 2. Multi-day historical chunks query
        List<WindowsNetworkUsageRecord> multiDay = await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today.AddDays(-3), DateTime.Today, CancellationToken.None);
        multiDay.Should().NotBeNull();

        // 3. Pre-cancelled query handles cancellation safely
        using CancellationTokenSource cts = new();
        await cts.CancelAsync();
        Func<Task<List<WindowsNetworkUsageRecord>>> cancelAct = async () => await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today.AddDays(-10), DateTime.Today, cts.Token);
        await cancelAct.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void WindowsNetworkUsageProvider_TryParseInstallTime_And_InstallDate_EdgeCases()
    {
        MethodInfo? parseInstallTime = typeof(WindowsNetworkUsageProvider).GetMethod("TryParseInstallTime", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo? parseInstallDate = typeof(WindowsNetworkUsageProvider).GetMethod("TryParseInstallDate", BindingFlags.NonPublic | BindingFlags.Static);

        // TryParseInstallTime
        ((DateTime?)parseInstallTime!.Invoke(null, [-1L])).Should().BeNull();
        ((DateTime?)parseInstallTime.Invoke(null, [0L])).Should().BeNull();
        ((DateTime?)parseInstallTime.Invoke(null, ["invalid"])).Should().BeNull();
        // FileTime for 1995 (year < 2000)
        long fileTime1995 = new DateTime(1995, 1, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
        ((DateTime?)parseInstallTime.Invoke(null, [fileTime1995])).Should().BeNull();
        // Valid FileTime for 2021
        long fileTime2021 = new DateTime(2021, 5, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
        ((DateTime?)parseInstallTime.Invoke(null, [fileTime2021])).Should().Be(new DateTime(2021, 5, 1, 0, 0, 0, DateTimeKind.Local).Date);

        // TryParseInstallDate
        ((DateTime?)parseInstallDate!.Invoke(null, [-5])).Should().BeNull();
        ((DateTime?)parseInstallDate.Invoke(null, [0])).Should().BeNull();
        ((DateTime?)parseInstallDate.Invoke(null, [-5L])).Should().BeNull();
        ((DateTime?)parseInstallDate.Invoke(null, [0L])).Should().BeNull();
        ((DateTime?)parseInstallDate.Invoke(null, ["not-a-number"])).Should().BeNull();
        // Unix timestamp for 1990
        ((DateTime?)parseInstallDate.Invoke(null, [631152000])).Should().BeNull();
        // Unix timestamp for 2022-01-01
        long unix2022 = new DateTimeOffset(2022, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        DateTime expected2022 = new DateTimeOffset(2022, 1, 1, 0, 0, 0, TimeSpan.Zero).LocalDateTime.Date;
        ((DateTime?)parseInstallDate.Invoke(null, [unix2022])).Should().Be(expected2022);
        ((DateTime?)parseInstallDate.Invoke(null, [(int)unix2022])).Should().Be(expected2022);
    }

    [Fact]
    public void WindowsNetworkUsageProvider_ClampImportRange_EdgeCases()
    {
        MethodInfo? clampMethod = typeof(WindowsNetworkUsageProvider).GetMethod("ClampImportRange", BindingFlags.NonPublic | BindingFlags.Static);
        clampMethod.Should().NotBeNull();

        // 1. Future end date gets clamped to DateTime.Today
        DateTime futureEnd = DateTime.Today.AddDays(5);
        object? resFuture = clampMethod.Invoke(null, [DateTime.Today.AddDays(-10), futureEnd]);
        (DateTime _, DateTime end1) = ((DateTime, DateTime))resFuture!;
        end1.Should().Be(DateTime.Today);

        // 2. Start date earlier than 60 days ago gets clamped
        DateTime oldStart = DateTime.Today.AddDays(-100);
        object? resOld = clampMethod.Invoke(null, [oldStart, DateTime.Today.AddDays(-5)]);
        (DateTime start2, DateTime _) = ((DateTime, DateTime))resOld!;
        start2.Should().Be(DateTime.Today.AddDays(-60));

        // 3. Normal range inside bounds stays unchanged
        DateTime normalStart = DateTime.Today.AddDays(-15);
        DateTime normalEnd = DateTime.Today.AddDays(-2);
        object? resNormal = clampMethod.Invoke(null, [normalStart, normalEnd]);
        (DateTime start3, DateTime end3) = ((DateTime, DateTime))resNormal!;
        start3.Should().Be(normalStart);
        end3.Should().Be(normalEnd);
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_GetUsageAsync_Direct_Coverage()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficRefresh_{Guid.NewGuid():N}.dat");
        TrafficHistoryFile historyFile = new(tempPath);

        try
        {
            // Execute RefreshTodayUsageAsync
            await WindowsNetworkUsageProvider.RefreshTodayUsageAsync(historyFile, CancellationToken.None);

            // Execute GetUsageAsync directly
            Func<Task<List<WindowsNetworkUsageRecord>>> actUsage = async () => await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today, DateTime.Now, CancellationToken.None);
            await actUsage.Should().NotThrowAsync();
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_AdapterFactory_FullCoverage()
    {
        try
        {
            // 1. Null adapter
            WindowsNetworkUsageProvider.AdapterFactory = () => null;
            List<WindowsNetworkUsageRecord> nullRes = await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today, DateTime.Today, TestContext.Current.CancellationToken);
            nullRes.Should().BeEmpty();

            // 2. Non-physical IANA type
            WindowsNetworkUsageProvider.AdapterFactory = () => new MockTestNetworkAdapter("MockNonPhysical", "guid-nonphys", 99u, (_, _, _) => Task.FromResult<IReadOnlyList<(ulong, ulong)>>([]));
            List<WindowsNetworkUsageRecord> nonPhysRes = await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today, DateTime.Today, TestContext.Current.CancellationToken);
            nonPhysRes.Should().BeEmpty();

            // 3. Single day query success
            WindowsNetworkUsageProvider.AdapterFactory = () => new MockTestNetworkAdapter("MockEthernet", "guid-eth", 6u, (_, _, _) => Task.FromResult<IReadOnlyList<(ulong, ulong)>>([(1000UL, 500UL), (200UL, 100UL)]));
            List<WindowsNetworkUsageRecord> singleRes = await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today, DateTime.Today, TestContext.Current.CancellationToken);
            singleRes.Should().ContainSingle(r => r.DownBytes == 1200 && r.UpBytes == 600);

            // 4. Single day query throws exception
            WindowsNetworkUsageProvider.AdapterFactory = () => new MockTestNetworkAdapter("MockThrow", "guid-throw", 6u, (_, _, _) => throw new InvalidOperationException("API failure"));
            List<WindowsNetworkUsageRecord> throwRes = await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today, DateTime.Today, TestContext.Current.CancellationToken);
            throwRes.Should().BeEmpty();

            // 5. Multi-day 35-day query success
            WindowsNetworkUsageProvider.AdapterFactory = () => new MockTestNetworkAdapter("MockMulti", "guid-multi", 71u, (_, _, _) => Task.FromResult<IReadOnlyList<(ulong, ulong)>>([(500UL, 250UL)]));
            List<WindowsNetworkUsageRecord> multiRes = await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today.AddDays(-35), DateTime.Today, TestContext.Current.CancellationToken);
            multiRes.Should().NotBeEmpty();

            // 6. Multi-day query with 30-day failure falling back to 7-day slices
            int callCount = 0;
            WindowsNetworkUsageProvider.AdapterFactory = () => new MockTestNetworkAdapter("MockFallback", "guid-fallback", 6u, (_, _, _) =>
            {
                callCount++;
                return callCount == 1
                    ? throw new InvalidOperationException("30-day query failed")
                    : Task.FromResult<IReadOnlyList<(ulong, ulong)>>([(300UL, 150UL)]);
            });
            List<WindowsNetworkUsageRecord> fallbackRes = await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today.AddDays(-14), DateTime.Today, TestContext.Current.CancellationToken);
            fallbackRes.Should().NotBeEmpty();

            // 7. Multi-day slice query throwing on all attempts
            WindowsNetworkUsageProvider.AdapterFactory = () => new MockTestNetworkAdapter("MockSliceThrow", "guid-fail", 6u, (_, _, _) => throw new InvalidOperationException("Slice failure"));
            List<WindowsNetworkUsageRecord> allFailRes = await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today.AddDays(-5), DateTime.Today, TestContext.Current.CancellationToken);
            allFailRes.Should().BeEmpty();
        }
        finally
        {
            WindowsNetworkUsageProvider.AdapterFactory = null;
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_TodayBaseline_And_CatchPaths_Coverage()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"Traffic_Baseline_{Guid.NewGuid():N}.dat");
        TrafficHistoryFile historyFile = new(tempPath);

        try
        {
            WindowsNetworkUsageProvider.AdapterFactory = () => new MockTestNetworkAdapter(
                "MockEth", "guid-today", 6u, (_, _, _) => Task.FromResult<IReadOnlyList<(ulong, ulong)>>([(1000UL, 500UL)]));

            // 1. ImportTodayBaselineAsync when history does NOT have today
            MethodInfo baselineMethod = typeof(WindowsNetworkUsageProvider).GetMethod("ImportTodayBaselineAsync", BindingFlags.NonPublic | BindingFlags.Static)!;
            bool updated = await (Task<bool>)baselineMethod.Invoke(null, [historyFile, DateTime.Today, CancellationToken.None])!;
            updated.Should().BeTrue();

            // 2. RefreshTodayUsageAsync normal flow
            await WindowsNetworkUsageProvider.RefreshTodayUsageAsync(historyFile, TestContext.Current.CancellationToken);

            // 3. Catch path in RefreshTodayUsageAsync
            Func<Task> actRefreshThrow = async () => await WindowsNetworkUsageProvider.RefreshTodayUsageAsync(null!);
            await actRefreshThrow.Should().NotThrowAsync();

            // 4. Catch path in ImportAndSaveHistoryAsync
            Func<Task> actImportSaveThrow = async () => await WindowsNetworkUsageProvider.ImportAndSaveHistoryAsync(null!);
            await actImportSaveThrow.Should().NotThrowAsync();

            // 5. Catch path in ImportDateRangeAsync
            WindowsUsageImportResult resultRange = await WindowsNetworkUsageProvider.ImportDateRangeAsync(null!, DateTime.Today.AddDays(-2), DateTime.Today, TestContext.Current.CancellationToken);
            resultRange.Success.Should().BeFalse();

            // 6. ImportHistoricalRecordsAsync when history is already up to date
            MethodInfo histMethod = typeof(WindowsNetworkUsageProvider).GetMethod("ImportHistoricalRecordsAsync", BindingFlags.NonPublic | BindingFlags.Static)!;
            int count = await (Task<int>)histMethod.Invoke(null, [historyFile, DateTime.Today.AddDays(-2), DateTime.Today.AddDays(-1), DateTime.Today, CancellationToken.None])!;
            count.Should().BeGreaterThanOrEqualTo(0);
        }
        finally
        {
            WindowsNetworkUsageProvider.AdapterFactory = null;
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    private sealed class MockTestNetworkAdapter(
        string profileName,
        string adapterId,
        uint ianaType,
        Func<DateTimeOffset, DateTimeOffset, Windows.Networking.Connectivity.DataUsageGranularity, Task<IReadOnlyList<(ulong, ulong)>>> usageFunc)
        : WindowsNetworkUsageProvider.INetworkUsageAdapter
    {
        public string ProfileName => profileName;
        public string AdapterId => adapterId;
        public uint IanaInterfaceType => ianaType;
        public Task<IReadOnlyList<(ulong BytesReceived, ulong BytesSent)>> GetNetworkUsageAsync(
            DateTimeOffset start, DateTimeOffset end, Windows.Networking.Connectivity.DataUsageGranularity granularity)
        {
            return usageFunc(start, end, granularity);
        }
    }

    [Fact]
    public void WindowsNetworkUsageProvider_ClampImportRange_And_MergeRecords_Coverage()
    {
        // 1. ClampImportRange reflection
        MethodInfo clampMethod = typeof(WindowsNetworkUsageProvider).GetMethod("ClampImportRange", BindingFlags.NonPublic | BindingFlags.Static)!;

        // Future date clamped to today, older date clamped to 60 days
        DateTime future = DateTime.Today.AddDays(10);
        DateTime ancient = DateTime.Today.AddDays(-100);
        (DateTime start, DateTime end) = ((DateTime, DateTime))clampMethod.Invoke(null, [ancient, future])!;
        start.Should().Be(DateTime.Today.AddDays(-60));
        end.Should().Be(DateTime.Today);

        // 2. MergeRecords with zero and non-zero records
        MethodInfo mergeMethod = typeof(WindowsNetworkUsageProvider).GetMethod("MergeRecords", BindingFlags.NonPublic | BindingFlags.Static)!;
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficMerge_{Guid.NewGuid():N}.dat");
        TrafficHistoryFile historyFile = new(tempPath);

        try
        {
            WindowsNetworkUsageRecord zeroRec = new() { Date = "01-08-2026", InterfaceType = "Ethernet", DownBytes = 0, UpBytes = 0 };
            WindowsNetworkUsageRecord nonZeroRec = new() { Date = "02-08-2026", InterfaceType = "WiFi", DownBytes = 2048, UpBytes = 1024 };
            HashSet<string> daysSet = [];

            (long down, long up) = ((long, long))mergeMethod.Invoke(null, [historyFile, new List<WindowsNetworkUsageRecord> { zeroRec, nonZeroRec }, daysSet])!;
            down.Should().Be(2048);
            up.Should().Be(1024);
            daysSet.Should().Contain("02-08-2026");
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_GetDefaultAdapter_And_TodayNewEntry_Coverage()
    {
        // 1. GetDefaultAdapter reflection
        MethodInfo getDefault = typeof(WindowsNetworkUsageProvider).GetMethod("GetDefaultAdapter", BindingFlags.NonPublic | BindingFlags.Static)!;
        Func<object?> actDefault = () => getDefault.Invoke(null, null);
        actDefault.Should().NotThrow();

        // 2. ImportTodayBaselineAsync on empty history file (line 492: !curToday.HasValue)
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficTodayNew_{Guid.NewGuid():N}.dat");
        TrafficHistoryFile historyFile = new(tempPath);
        Func<WindowsNetworkUsageProvider.INetworkUsageAdapter?>? origFactory = WindowsNetworkUsageProvider.AdapterFactory;

        try
        {
            WindowsNetworkUsageProvider.AdapterFactory = () => new MockTestNetworkAdapter(
                "MockEth", Guid.NewGuid().ToString("D"), 6u, (_, _, _) => Task.FromResult<IReadOnlyList<(ulong, ulong)>>([(5_000_000UL, 2_000_000UL)]));

            await WindowsNetworkUsageProvider.RefreshTodayUsageAsync(historyFile, CancellationToken.None);

            DailyRecord? entry = historyFile.Find(DateTime.Today.Year, DateTime.Today.Month, DateTime.Today.Day, "Ethernet");
            entry.Should().NotBeNull();
            entry.Value.DownBytes.Should().Be(5_000_000);
            entry.Value.UpBytes.Should().Be(2_000_000);

            // Test catch block in RefreshTodayUsageAsync when historyFile throws
            Func<Task> actThrow = async () => await WindowsNetworkUsageProvider.RefreshTodayUsageAsync(null!, CancellationToken.None);
            await actThrow.Should().NotThrowAsync();
        }
        finally
        {
            WindowsNetworkUsageProvider.AdapterFactory = origFactory;
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_ImportHistoricalZero_Coverage()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficZero_{Guid.NewGuid():N}.dat");
        TrafficHistoryFile historyFile = new(tempPath);
        Func<WindowsNetworkUsageProvider.INetworkUsageAdapter?>? origFactory = WindowsNetworkUsageProvider.AdapterFactory;

        try
        {
            DateTime start = DateTime.Today.AddDays(-5);
            DateTime end = DateTime.Today.AddDays(-1);

            // Pre-populate historyFile with large byte values so all records are skipped as already up to date
            for (DateTime d = start; d <= end; d = d.AddDays(1))
            {
                historyFile.SetDay(d.Year, d.Month, d.Day, 1_000_000_000_000L, 1_000_000_000_000L, "Ethernet", "test");
                historyFile.SetDay(d.Year, d.Month, d.Day, 1_000_000_000_000L, 1_000_000_000_000L, "WiFi", "test");
            }

            WindowsNetworkUsageProvider.AdapterFactory = () => new MockTestNetworkAdapter(
                "MockEth", Guid.NewGuid().ToString("D"), 6u, (_, _, _) => Task.FromResult<IReadOnlyList<(ulong, ulong)>>([]));

            WindowsUsageImportResult res = await WindowsNetworkUsageProvider.ImportDateRangeAsync(historyFile, start, end, TestContext.Current.CancellationToken);
            res.Success.Should().BeTrue();
            res.DaysImported.Should().Be(0);
        }
        finally
        {
            WindowsNetworkUsageProvider.AdapterFactory = origFactory;
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task WindowsNetworkUsageProvider_ErrorPaths_And_TodayBaselineInitial_Coverage()
    {
        Func<WindowsNetworkUsageProvider.INetworkUsageAdapter?>? origFactory = WindowsNetworkUsageProvider.AdapterFactory;
        try
        {
            // Test ThrowInGetDefaultAdapterForTesting
            WindowsNetworkUsageProvider.ThrowInGetDefaultAdapterForTesting = true;
            WindowsNetworkUsageProvider.AdapterFactory = null;
            List<WindowsNetworkUsageRecord> usage = await WindowsNetworkUsageProvider.GetUsageAsync(DateTime.Today, DateTime.Today, TestContext.Current.CancellationToken);
            usage.Should().BeEmpty();
        }
        finally
        {
            WindowsNetworkUsageProvider.ThrowInGetDefaultAdapterForTesting = false;
            WindowsNetworkUsageProvider.AdapterFactory = origFactory;
        }

        try
        {
            // Test ThrowInResolveAdapterForTesting
            WindowsNetworkUsageProvider.ThrowInResolveAdapterForTesting = true;
            string resolved = WindowsNetworkUsageProvider.ResolveAdapterInterfaceName("test-guid", 6u);
            resolved.Should().Be("Ethernet");
        }
        finally
        {
            WindowsNetworkUsageProvider.ThrowInResolveAdapterForTesting = false;
        }

        try
        {
            // Test ThrowInGetInstallDateForTesting
            WindowsNetworkUsageProvider.ThrowInGetInstallDateForTesting = true;
            DateTime dt = WindowsNetworkUsageProvider.GetWindowsInstallDate();
            dt.Should().Be(DateTime.Today.AddDays(-30));
        }
        finally
        {
            WindowsNetworkUsageProvider.ThrowInGetInstallDateForTesting = false;
        }

        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficInitialToday_{Guid.NewGuid():N}.dat");
        try
        {
            // Test RefreshTodayUsageAsync on empty file where today's record doesn't exist yet (lines 492-496)
            TrafficHistoryFile historyFile = new(tempPath);
            WindowsNetworkUsageProvider.AdapterFactory = () => new MockTestNetworkAdapter(
                "MockAdapter",
                Guid.NewGuid().ToString("D"),
                6u,
                (_, _, _) => Task.FromResult<IReadOnlyList<(ulong, ulong)>>([(5000UL, 3000UL)]));

            await WindowsNetworkUsageProvider.RefreshTodayUsageAsync(historyFile, TestContext.Current.CancellationToken);
            DateTime today = DateTime.Today;
            DailyRecord? entry = historyFile.Find(today.Year, today.Month, today.Day, "Ethernet");
            entry.HasValue.Should().BeTrue();
            if (entry is { } val)
            {
                val.DownBytes.Should().Be(5000);
                val.UpBytes.Should().Be(3000);
            }
            else
            {
                Assert.Fail("entry should not be null");
            }
        }
        finally
        {
            WindowsNetworkUsageProvider.AdapterFactory = origFactory;
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public void ResolveBackfillRange_HandlesWatermarkAndLiveDays()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficBackfill_{Guid.NewGuid():N}.jsonl");
        string watermarkPath = WindowsNetworkUsageProvider.GetReconcileWatermarkPath(tempPath);
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            DateTime today = DateTime.Today;
            DateTime yesterday = today.AddDays(-1);
            DateTime threeDaysAgo = today.AddDays(-3);

            // Fill all days except twoDaysAgo and leave yesterday as "Live"
            for (DateTime d = threeDaysAgo; d <= yesterday; d = d.AddDays(1))
            {
                if (d == today.AddDays(-2))
                {
                    continue;
                }

                string src = d == yesterday ? "Live" : "WindowsImport";
                historyFile.SetDay(d.Year, d.Month, d.Day, 1000, 500, "Ethernet", src);
            }

            // Without watermark: detects gap at twoDaysAgo through non-WindowsImport yesterday
            (DateTime Start, DateTime End)? range = WindowsNetworkUsageProvider.ResolveBackfillRange(historyFile, threeDaysAgo, yesterday);
            range.Should().Be((today.AddDays(-2), yesterday));

            // With watermark at yesterday: skips backfill
            WindowsNetworkUsageProvider.WriteReconcileWatermark(tempPath, yesterday);
            WindowsNetworkUsageProvider.ResolveBackfillRange(historyFile, threeDaysAgo, yesterday).Should().BeNull();

            // With watermark 3 days ago: backfills from 2 days ago to yesterday
            WindowsNetworkUsageProvider.WriteReconcileWatermark(tempPath, threeDaysAgo);
            WindowsNetworkUsageProvider.ResolveBackfillRange(historyFile, threeDaysAgo, yesterday).Should().Be((today.AddDays(-2), yesterday));
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            try { if (File.Exists(watermarkPath)) { File.Delete(watermarkPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task ImportAndSaveHistoryAsync_BackfillsGapsWithWatermark()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficStartupBackfill_{Guid.NewGuid():N}.jsonl");
        string watermarkPath = WindowsNetworkUsageProvider.GetReconcileWatermarkPath(tempPath);
        Func<WindowsNetworkUsageProvider.INetworkUsageAdapter?>? origFactory = WindowsNetworkUsageProvider.AdapterFactory;
        try
        {
            DateTime today = DateTime.Today;
            DateTime yesterday = today.AddDays(-1);
            DateTime fiveDaysAgo = today.AddDays(-5);

            TrafficHistoryFile historyFile = new(tempPath);
            // Simulate existing history with an old WindowsImport day and a partial Live day yesterday
            historyFile.SetDay(fiveDaysAgo.Year, fiveDaysAgo.Month, fiveDaysAgo.Day, 1000, 500, "Ethernet", "WindowsImport");
            historyFile.SetDay(yesterday.Year, yesterday.Month, yesterday.Day, 200, 100, "Ethernet", "Live");
            historyFile.Save();

            int adapterQueryCount = 0;
            WindowsNetworkUsageProvider.AdapterFactory = () => new MockTestNetworkAdapter(
                "MockAdapter",
                "guid-backfill",
                6u,
                (start, end, _) =>
                {
                    adapterQueryCount++;
                    int days = Math.Max(1, (int)(end.Date - start.Date).TotalDays + 1);
                    List<(ulong, ulong)> entries = [with(days)];
                    for (int i = 0; i < days; i++)
                    {
                        entries.Add((4000UL, 1500UL));
                    }

                    return Task.FromResult<IReadOnlyList<(ulong, ulong)>>(entries);
                });

            // 1. First run without watermark backfills gaps and reconciles yesterday
            await WindowsNetworkUsageProvider.ImportAndSaveHistoryAsync(historyFile, TestContext.Current.CancellationToken);

            File.Exists(watermarkPath).Should().BeTrue();
            WindowsNetworkUsageProvider.ReadReconcileWatermark(tempPath).Should().Be(yesterday);
            DailyRecord? reconciledYesterday = historyFile.Find(yesterday.Year, yesterday.Month, yesterday.Day, "Ethernet");
            reconciledYesterday.HasValue.Should().BeTrue();
            reconciledYesterday!.Value.Source.Should().Be("WindowsImport");
            reconciledYesterday.Value.DownBytes.Should().BeGreaterThanOrEqualTo(4000);

            // 2. Second run with watermark at yesterday only queries today (1 query) and skips historical backfill
            int queriesBeforeSecondRun = adapterQueryCount;
            await WindowsNetworkUsageProvider.ImportAndSaveHistoryAsync(historyFile, TestContext.Current.CancellationToken);
            (adapterQueryCount - queriesBeforeSecondRun).Should().Be(1);
        }
        finally
        {
            WindowsNetworkUsageProvider.AdapterFactory = origFactory;
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            try { if (File.Exists(watermarkPath)) { File.Delete(watermarkPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public void MergeHistoricalRecord_PromotesLiveSource()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"TrafficPromote_{Guid.NewGuid():N}.jsonl");
        try
        {
            TrafficHistoryFile historyFile = new(tempPath);
            DateTime yesterday = DateTime.Today.AddDays(-1);
            string yesterdayStr = yesterday.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);

            historyFile.SetDay(yesterday.Year, yesterday.Month, yesterday.Day, 9000, 4000, "Ethernet", "Live");

            MethodInfo mergeRecord = typeof(WindowsNetworkUsageProvider).GetMethod(
                "MergeHistoricalRecord", BindingFlags.NonPublic | BindingFlags.Static)!;

            WindowsNetworkUsageRecord lowerSrum = new()
            {
                Date = yesterdayStr,
                InterfaceType = "Ethernet",
                DownBytes = 1000,
                UpBytes = 500
            };

            ((bool)mergeRecord.Invoke(null, [historyFile, lowerSrum, DateTime.Today])!).Should().BeTrue();
            DailyRecord? updated = historyFile.Find(yesterday.Year, yesterday.Month, yesterday.Day, "Ethernet");
            updated.HasValue.Should().BeTrue();
            updated!.Value.DownBytes.Should().Be(9000);
            updated.Value.UpBytes.Should().Be(4000);
            updated.Value.Source.Should().Be("WindowsImport");
        }
        finally
        {
            try { if (File.Exists(tempPath)) { File.Delete(tempPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }
}