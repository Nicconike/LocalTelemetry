using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Models;

namespace LocalTelemetry.Core.Hardware;

/// <summary>Tracks daily network usage by accumulating per-tick byte deltas per interface
/// and persisting via <see cref="TrafficHistoryFile"/>.</summary>
public sealed class NetUsageLogger : IDisposable
{
    private readonly AppSettings _cfg;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, (double down, double up)> _perInterface = [];
    private DateTime _lastDate;
    private DateTime _lastSnapTime;
    private DateTime _lastFlushTime = DateTime.UtcNow;

    public TrafficHistoryFile HistoryFile { get; }

    public NetUsageLogger(AppSettings cfg, TrafficHistoryFile? existingFile = null)
    {
        _cfg = cfg;
        if (existingFile is not null)
        {
            HistoryFile = existingFile;
        }
        else
        {
            HistoryFile = new TrafficHistoryFile(AppSettings.NetUsagePath);
            HistoryFile.Load();
        }
        _lastDate = DateTime.Now.Date;
        SyncWithHistory();
        TrafficHistoryStore.HistoryUpdated += SyncWithHistory;
    }

    public void SyncWithHistory()
    {
        lock (_lock)
        {
            DateTime today = DateTime.Now.Date;
            IEnumerable<DailyRecord> todayRecords = HistoryFile.GetMonth(today.Year, today.Month)
                .Where(r => r.Day == today.Day);
            foreach (DailyRecord r in todayRecords)
            {
                string iface = r.Interface ?? "";
                if (_perInterface.TryGetValue(iface, out (double down, double up) cur))
                {
                    // If the app was actively logging while the background import ran,
                    // add the live deltas recorded during that window onto the imported baseline.
                    _perInterface[iface] = (Math.Max(cur.down, r.DownBytes + cur.down), Math.Max(cur.up, r.UpBytes + cur.up));
                }
                else
                {
                    _perInterface[iface] = (r.DownBytes, r.UpBytes);
                }
            }
        }
    }

    public void Record(TelemetrySnapshot snap)
    {
        if (!_cfg.NetUsage.Enabled)
        {
            return;
        }

        if (double.IsNaN(snap.NetDownBps) || double.IsNaN(snap.NetUpBps))
        {
            return;
        }

        if (snap.NetDownBps < 0 || snap.NetUpBps < 0)
        {
            return;
        }

        string activeNic = snap.NetInterfaceName;
        double actualDt = CalculateDeltaSeconds(snap.Timestamp);
        double deltaDown = snap.NetDownBps * actualDt;
        double deltaUp = snap.NetUpBps * actualDt;
        DateTime today = DateTime.Now.Date;

        lock (_lock)
        {
            if (today != _lastDate)
            {
                HandleDayRollover(today);
            }

            if (!_perInterface.TryGetValue(activeNic, out (double down, double up) cur))
            {
                cur = (0, 0);
            }

            _perInterface[activeNic] = (cur.down + deltaDown, cur.up + deltaUp);

            (double down, double up) = _perInterface[activeNic];
            HistoryFile.SetDay(today.Year, today.Month, today.Day, (long)down, (long)up, activeNic, "LocalTelemetry");

            if ((DateTime.UtcNow - _lastFlushTime).TotalSeconds >= 60)
            {
                _lastFlushTime = DateTime.UtcNow;
                HistoryFile.Save();
            }
        }
    }

    private double CalculateDeltaSeconds(DateTime timestamp)
    {
        double normalDt = _cfg.Monitoring.PollIntervalMs / 1000.0;
        if (_lastSnapTime == default)
        {
            _lastSnapTime = timestamp;
            return normalDt;
        }

        double dt = (timestamp - _lastSnapTime).TotalSeconds;
        _lastSnapTime = timestamp;

        // If clock jumped backwards or excessive pause occurred (e.g. system sleep/hibernation),
        // clamp dt to poll interval to prevent huge anomalous traffic spikes.
        return dt <= 0 || dt > normalDt * 3.0 ? normalDt : dt;
    }

    private void HandleDayRollover(DateTime today)
    {
        foreach (KeyValuePair<string, (double down, double up)> kvp in _perInterface)
        {
            long downBytes = (long)kvp.Value.down;
            long upBytes = (long)kvp.Value.up;
            if (downBytes > 0 || upBytes > 0)
            {
                HistoryFile.SetDay(_lastDate.Year, _lastDate.Month, _lastDate.Day, downBytes, upBytes, kvp.Key, "LocalTelemetry");
            }
        }
        HistoryFile.Save();
        Diagnostics.Log.Info($"Rolled over network usage history to new day ({today:dd-MM-yyyy})");
        _perInterface.Clear();
        _lastDate = today;

        SeedTodayRecords(today);
        TrafficHistoryStore.NotifyHistoryUpdated();
    }

    private void SeedTodayRecords(DateTime today)
    {
        IEnumerable<DailyRecord> todayRecords = HistoryFile.GetMonth(today.Year, today.Month).Where(r => r.Day == today.Day);
        foreach (DailyRecord r in todayRecords)
        {
            if (!string.IsNullOrEmpty(r.Interface))
            {
                _perInterface[r.Interface] = (r.DownBytes, r.UpBytes);
            }
            else if (_perInterface.Count == 0)
            {
                _perInterface[""] = (r.DownBytes, r.UpBytes);
            }
        }
    }

    public void FlushFinal()
    {
        lock (_lock)
        {
            DateTime today = DateTime.Now.Date;
            foreach (KeyValuePair<string, (double down, double up)> kvp in _perInterface)
            {
                long downBytes = (long)kvp.Value.down;
                long upBytes = (long)kvp.Value.up;
                if (downBytes > 0 || upBytes > 0)
                {
                    HistoryFile.SetDay(today.Year, today.Month, today.Day, downBytes, upBytes, kvp.Key, "LocalTelemetry");
                }
            }
            HistoryFile.Save();
        }
    }

    public double GetTodayTotalGb()
    {
        lock (_lock)
        {
            double bytes = _perInterface.Values.Sum(v => v.down + v.up);
            return bytes / (1024.0 * 1024.0 * 1024.0);
        }
    }

    public double GetMonthTotalGb()
    {
        lock (_lock)
        {
            DateTime now = DateTime.Now;
            List<DailyRecord> monthRecords = HistoryFile.GetMonth(now.Year, now.Month);
            long historicalBytes = monthRecords.Sum(r => r.DownBytes + r.UpBytes);
            return historicalBytes / (1024.0 * 1024.0 * 1024.0);
        }
    }

    public void Dispose()
    {
        TrafficHistoryStore.HistoryUpdated -= SyncWithHistory;
        FlushFinal();
    }
}
