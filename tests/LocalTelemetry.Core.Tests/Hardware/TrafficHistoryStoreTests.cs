using FluentAssertions;
using LocalTelemetry.Core.Hardware;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

[Collection("TrafficHistory")]
public class TrafficHistoryStoreTests
{
    private static readonly Lock SyncLock = new();

    [Fact]
    public void TrafficHistoryStore_InitializeAndDelegates()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"TrafficHistoryStore_{Guid.NewGuid():N}.jsonl");

        lock (SyncLock)
        {
            try
            {
                TrafficHistoryFile history = new(tempFile);
                TrafficHistoryStore.Initialize(history);
                TrafficHistoryStore.HistoryFile.Should().BeSameAs(history);

                int nowYear = DateTime.Now.Year;
                int nowMonth = DateTime.Now.Month;
                int nowDay = DateTime.Now.Day;

                TrafficHistoryStore.SetDay(nowYear, nowMonth, nowDay, 1000, 2000, "Ethernet", "StoreTest");
                (long downBytes, long upBytes) today = TrafficHistoryStore.GetToday();
                today.Should().NotBeNull();

                List<DailyRecord> month = TrafficHistoryStore.GetMonth(nowYear, nowMonth);
                month.Should().NotBeEmpty();

                List<string> months = TrafficHistoryStore.GetAvailableMonths();
                months.Should().NotBeEmpty();

                List<DailyRecord> all = TrafficHistoryStore.GetAll();
                all.Should().NotBeEmpty();

                TrafficHistoryStore.Save();
            }
            finally
            {
                try { if (File.Exists(tempFile)) { File.Delete(tempFile); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            }
        }
    }
}
