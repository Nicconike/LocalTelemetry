namespace LocalTelemetry.Core.Hardware;

/// <summary>Singleton accessor for the <see cref="TrafficHistoryFile"/> instance shared across the app.</summary>
public static class TrafficHistoryStore
{

    /// <summary>Sets the singleton file instance (must be called once at startup).</summary>
    public static void Initialize(TrafficHistoryFile file)
    {
        Instance = file;
    }

    /// <summary>Gets the underlying <see cref="TrafficHistoryFile"/> instance.</summary>
    public static TrafficHistoryFile HistoryFile => Instance;

    /// <summary>Reloads network history records from disk.</summary>
    public static void Reload()
    {
        Instance.Load();
    }

    private static TrafficHistoryFile Instance
    {
        get =>
        field ?? throw new InvalidOperationException("TrafficHistoryStore not initialized. Call Initialize() first."); set;
    }

    /// <summary>Returns all records for the specified month.</summary>
    public static List<DailyRecord> GetMonth(int year, int month)
    {
        return Instance.GetMonth(year, month);
    }

    /// <summary>Returns the accumulated download and upload bytes for today.</summary>
    public static (long downBytes, long upBytes) GetToday()
    {
        return Instance.GetToday();
    }

    /// <summary>Returns a sorted list of available month keys (<c>"yyyy-MM"</c>).</summary>
    public static List<string> GetAvailableMonths()
    {
        return Instance.GetAvailableMonths();
    }

    /// <summary>Returns all records from the store.</summary>
    public static List<DailyRecord> GetAll()
    {
        return Instance.GetAllRecords();
    }

    /// <summary>Adds or replaces a record for the given (date, interface).</summary>
    public static void SetDay(int year, int month, int day, long downBytes, long upBytes, string interfaceName, string source)
    {
        Instance.SetDay(year, month, day, downBytes, upBytes, interfaceName, source);
    }

    /// <summary>Event raised whenever the traffic history has been updated or imported.</summary>
    public static event Action? HistoryUpdated;

    /// <summary>Notifies all listeners that history records have been updated.</summary>
    public static void NotifyHistoryUpdated()
    {
        HistoryUpdated?.Invoke();
    }

    /// <summary>Writes all in-memory changes to disk.</summary>
    public static void Save()
    {
        Instance.Save();
        NotifyHistoryUpdated();
    }
}
