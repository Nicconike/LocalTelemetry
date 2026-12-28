using System.Text.Json;

namespace LocalTelemetry.Core.Hardware;

/// <summary>Persists daily network traffic records as JSON Lines (<c>.jsonl</c>).</summary>
public sealed class TrafficHistoryFile(string filePath)
{
    private List<DailyRecord> _records = [];
    private readonly Lock _lock = new();
    private bool _dirtySinceLastSave;
    private DateTime _lastLoadedFileWriteUtc;

    /// <summary>Gets the JSONL file path on disk.</summary>
    public string FilePath { get; } = filePath;
    /// <summary>Gets the total number of loaded daily records.</summary>
    public int Count { get; private set; }

    private static void Log(string msg)
    {
        Diagnostics.Log.Debug(msg);
    }

    /// <summary>Loads daily traffic records from disk.</summary>
    public void Load()
    {
        lock (_lock)
        {
            _records = [];
            _dirtySinceLastSave = false;
            if (!File.Exists(FilePath))
            {
                Log($"Traffic history file not found: {FilePath}, starting empty");
                _lastLoadedFileWriteUtc = DateTime.MinValue;
                Count = 0;
                return;
            }

            _lastLoadedFileWriteUtc = File.GetLastWriteTimeUtc(FilePath);
            ReadAndParseRecords();
            SortRecords(_records);
            RemoveSupersededRecords(_records);

            int uniqueDays = _records.Select(r => (r.Year, r.Month, r.Day)).Distinct().Count();
            Count = _records.Count;
            Log($"Loaded {_records.Count} records across {uniqueDays} days of network usage history from {Path.GetFileName(FilePath)}");
        }
    }

    private void ReadAndParseRecords()
    {
        int lineCount = 0;
        HashSet<(int, int, int, string)> seen = [];
        try
        {
            using FileStream stream = new(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using StreamReader reader = new(stream);
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                lineCount++;
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    if (TryParseRecord(line, out DailyRecord record, out (int, int, int, string) key) && seen.Add(key))
                    {
                        _records.Add(record);
                    }
                }
                catch (Exception ex)
                {
                    Log($"Skipped malformed traffic history line {lineCount}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Log($"Failed to read traffic history file: {ex.Message}");
        }
    }

    private static bool TryParseRecord(string line, out DailyRecord record, out (int, int, int, string) key)
    {
        record = default;
        key = default;

        using JsonDocument doc = JsonDocument.Parse(line);
        JsonElement root = doc.RootElement;

        string? dateStr = root.TryGetProperty("date", out JsonElement d) ? d.GetString() : null;
        if (dateStr is null || dateStr.Length < 10)
        {
            return false;
        }

        if (!TryParseDate(dateStr, out int year, out int month, out int day))
        {
            return false;
        }

        (long downBytes, long upBytes) = ParseByteCounts(root);
        string iface = root.TryGetProperty("interface", out JsonElement i) ? i.GetString() ?? "" : "";
        string? rawSource = root.TryGetProperty("source", out JsonElement s) ? s.GetString() : null;
        string source = NormalizeSource(rawSource);

        key = (year, month, day, iface);
        record = new DailyRecord(year, month, day, downBytes, upBytes, iface, source);
        return true;
    }

    private static (long downBytes, long upBytes) ParseByteCounts(JsonElement root)
    {
        if (root.TryGetProperty("download_bytes", out JsonElement db) && root.TryGetProperty("upload_bytes", out JsonElement ub))
        {
            return (db.GetInt64(), ub.GetInt64());
        }
        if (root.TryGetProperty("down", out JsonElement dn) && root.TryGetProperty("up", out JsonElement up))
        {
            return (dn.GetInt64(), up.GetInt64());
        }
        long downBytes = root.TryGetProperty("down_bytes", out JsonElement dnb) ? dnb.GetInt64() : 0;
        long upBytes = root.TryGetProperty("up_bytes", out JsonElement upb) ? upb.GetInt64() : 0;
        return (downBytes, upBytes);
    }

    private static string NormalizeSource(string? source)
    {
        return source switch
        {
            _ when string.Equals(source, "imported", StringComparison.OrdinalIgnoreCase)
                || string.Equals(source, "srum", StringComparison.OrdinalIgnoreCase) => "WindowsImport",
            _ when string.Equals(source, "import", StringComparison.OrdinalIgnoreCase)
                || string.Equals(source, "dat", StringComparison.OrdinalIgnoreCase) => "DatImport",
            null or "" => "LocalTelemetry",
            _ => source,
        };
    }

    private static void SortRecords(List<DailyRecord> records)
    {
        records.Sort((a, b) =>
        {
            int c = b.Year.CompareTo(a.Year);
            if (c != 0)
            {
                return c;
            }

            c = b.Month.CompareTo(a.Month);
            return c != 0 ? c : b.Day.CompareTo(a.Day);
        });
    }

    private static void RemoveSupersededRecords(List<DailyRecord> records)
    {
        HashSet<(int, int, int)> superseded = [];
        foreach (DailyRecord r in records.Where(r => !string.IsNullOrEmpty(r.Interface)))
        {
            superseded.Add((r.Year, r.Month, r.Day));
        }
        records.RemoveAll(r => string.IsNullOrEmpty(r.Interface) && superseded.Contains((r.Year, r.Month, r.Day)));
    }

    private static bool TryParseDate(string s, out int year, out int month, out int day)
    {
        year = month = day = 0;
        if (s[2] is '-' or '/')
        {
            char sep = s[2];
            string[] p = s.Split(sep);
            if (p.Length == 3 && int.TryParse(p[2], out year) && int.TryParse(p[1], out month) && int.TryParse(p[0], out day))
            {
                return true;
            }
        }
        else if (s[4] == '-')
        {
            string[] p = s.Split('-');
            if (p.Length == 3 && int.TryParse(p[0], out year) && int.TryParse(p[1], out month) && int.TryParse(p[2], out day))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Persists pending traffic history changes to disk.</summary>
    public void Save()
    {
        lock (_lock)
        {
            if (!_dirtySinceLastSave)
            {
                return;
            }

            try
            {
                string? dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                using FileStream stream = new(FilePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
                using StreamWriter writer = new(stream);

                // Sort descending so file always has newest-first order regardless of how records were added.
                _records.Sort((a, b) =>
                {
                    int c = b.Year.CompareTo(a.Year);
                    if (c != 0)
                    {
                        return c;
                    }

                    c = b.Month.CompareTo(a.Month);
                    return c != 0 ? c : b.Day.CompareTo(a.Day);
                });

                foreach (DailyRecord r in _records)
                {
                    writer.WriteLine(FormatLine(r));
                }

                _dirtySinceLastSave = false;
                _lastLoadedFileWriteUtc = File.GetLastWriteTimeUtc(FilePath);
            }
            catch (Exception ex)
            {
                Diagnostics.Log.Error(ex, "Failed to save network traffic history");
            }
        }
    }

    private static string FormatLine(DailyRecord r)
    {
        return "{\"date\":\"" +
            $"{r.Day:D2}-{r.Month:D2}-{r.Year:D4}" +
            "\",\"download_bytes\":" + r.DownBytes +
            ",\"upload_bytes\":" + r.UpBytes +
            ",\"total_bytes\":" + r.TotalBytes +
            ",\"interface\":\"" + EscapeJson(r.Interface) +
            "\",\"source\":\"" + EscapeJson(r.Source) +
            "\"}";
    }

    private static string EscapeJson(string s)
    {
        return string.IsNullOrEmpty(s) ? "" : s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    /// <summary>Finds a record for the given date and interface name.</summary>
    public DailyRecord? Find(int year, int month, int day, string interfaceName)
    {
        lock (_lock)
        {
            return _records.FirstOrDefault(r =>
                r.Year == year && r.Month == month && r.Day == day &&
                string.Equals(r.Interface, interfaceName, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Replaces any existing record for the given (date, interface) or adds a new one.</summary>
    public void SetDay(int year, int month, int day, long downBytes, long upBytes, string interfaceName, string source)
    {
        lock (_lock)
        {
            int idx = _records.FindIndex(r =>
                r.Year == year && r.Month == month && r.Day == day &&
                string.Equals(r.Interface, interfaceName, StringComparison.OrdinalIgnoreCase));

            if (idx >= 0)
            {
                _records[idx] = new DailyRecord(year, month, day, downBytes, upBytes, interfaceName, source);
            }
            else
            {
                _records.Add(new DailyRecord(year, month, day, downBytes, upBytes, interfaceName, source));
            }
            _dirtySinceLastSave = true;
            Count = _records.Count;
        }
    }

    /// <summary>Reloads traffic records from disk if another process updated the file.</summary>
    public bool ReloadIfChangedOnDisk()
    {
        lock (_lock)
        {
            if (_dirtySinceLastSave || string.IsNullOrEmpty(FilePath) || !File.Exists(FilePath))
            {
                return false;
            }

            DateTime currentWriteUtc = File.GetLastWriteTimeUtc(FilePath);
            if (currentWriteUtc == _lastLoadedFileWriteUtc)
            {
                return false;
            }
        }

        Load();
        return true;
    }

    /// <summary>Returns all records for the specified year and month.</summary>
    public List<DailyRecord> GetMonth(int year, int month)
    {
        lock (_lock)
        {
            return [.. _records.Where(r => r.Year == year && r.Month == month)];
        }
    }

    /// <summary>Returns whether any record exists for the given date.</summary>
    public bool HasRecordOn(DateTime date)
    {
        lock (_lock)
        {
            return _records.Any(r => r.Year == date.Year && r.Month == date.Month && r.Day == date.Day);
        }
    }

    /// <summary>Returns combined download and upload bytes recorded today.</summary>
    public (long downBytes, long upBytes) GetToday()
    {
        lock (_lock)
        {
            DateTime today = DateTime.Now.Date;
            long down = 0, up = 0;
            foreach (DailyRecord r in _records)
            {
                if (r.Year == today.Year && r.Month == today.Month && r.Day == today.Day)
                {
                    down += r.DownBytes;
                    up += r.UpBytes;
                }
            }
            return (down, up);
        }
    }

    /// <summary>Returns available year-month keys ordered descending.</summary>
    public List<string> GetAvailableMonths()
    {
        lock (_lock)
        {
            HashSet<string> months = [];
            foreach (DailyRecord r in _records)
            {
                if (r.Year > 1900 && r.Month >= 1 && r.Month <= 12)
                {
                    months.Add($"{r.Year:D4}-{r.Month:D2}");
                }
            }
            return [.. months.OrderByDescending(m => m)];
        }
    }

    /// <summary>Returns a copy of all loaded daily records.</summary>
    public List<DailyRecord> GetAllRecords()
    {
        lock (_lock)
        {
            return [.. _records];
        }
    }
}

/// <summary>Represents a single daily network traffic record.</summary>
/// <param name="Year">Calendar year.</param>
/// <param name="Month">Calendar month (1 to 12).</param>
/// <param name="Day">Day of month (1 to 31).</param>
/// <param name="DownBytes">Total downloaded bytes.</param>
/// <param name="UpBytes">Total uploaded bytes.</param>
/// <param name="Interface">Network interface name.</param>
/// <param name="Source">Record source identifier.</param>
public readonly record struct DailyRecord(int Year, int Month, int Day, long DownBytes, long UpBytes, string Interface, string Source)
{
    /// <summary>Gets the combined downloaded and uploaded bytes.</summary>
    public long TotalBytes => DownBytes + UpBytes;
}