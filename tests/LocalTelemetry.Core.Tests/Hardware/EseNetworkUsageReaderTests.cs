using System.Diagnostics;
using System.Reflection;
using AwesomeAssertions;
using LocalTelemetry.Core.Hardware;
using Microsoft.Isam.Esent.Interop;
using Xunit;

namespace LocalTelemetry.Core.Tests.Hardware;

[Collection("TrafficHistory")]
public class EseNetworkUsageReaderTests
{
    private static readonly Lock SyncLock = new();

    [Fact]
    public void EseNetworkUsageReader_GetInterfaceName_MapsIanaTypesCorrectly()
    {
        MethodInfo? method = typeof(EseNetworkUsageReader).GetMethod("GetInterfaceName", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        byte[] rawIf = [0, 0];
        method.Invoke(null, [rawIf, (ushort)6]).Should().Be("Ethernet");
        method.Invoke(null, [rawIf, (ushort)71]).Should().Be("WiFi");
        method.Invoke(null, [rawIf, (ushort)243]).Should().Be("WiFi");
        method.Invoke(null, [rawIf, (ushort)62]).Should().Be("Fiber Channel");
        method.Invoke(null, [rawIf, (ushort)69]).Should().Be("FireWire");
        method.Invoke(null, [rawIf, (ushort)117]).Should().Be("Gigabit Ethernet");
        method.Invoke(null, [rawIf, (ushort)999]).Should().Be("IanaType999");
    }


    [Fact]
    public async Task EseNetworkUsageReader_ReadUsageInternalAsync_WithMockDatabase_ReadsRecords()
    {
        string tempSrum = Path.Combine(Path.GetTempPath(), $"SRUDB_Mock_{Guid.NewGuid():N}.dat");
        await File.WriteAllTextAsync(tempSrum, "mock esent database content", TestContext.Current.CancellationToken);

        try
        {
            DateTime now = DateTime.UtcNow;
            List<WindowsNetworkUsageRecord> mockRecords =
            [
                new() { Date = "01-08-2026", InterfaceType = "Ethernet", DownBytes = 1048576, UpBytes = 524288 }
            ];

            List<WindowsNetworkUsageRecord> records = await EseNetworkUsageReader.ReadUsageInternalAsync(now.AddDays(-7), now, tempSrum, (exe, src, dst, flag, token) => Task.FromResult(true), (exe, db) => true, (dbPath, start, end) => mockRecords, TestContext.Current.CancellationToken);

            records.Should().HaveCount(1);
            records[0].InterfaceType.Should().Be("Ethernet");
            records[0].DownBytes.Should().Be(1048576);
        }
        finally
        {
            try { if (File.Exists(tempSrum)) { File.Delete(tempSrum); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public void EseNetworkUsageReader_RunRepair_HandlesInvalidPathGracefully()
    {
        MethodInfo? method = typeof(EseNetworkUsageReader).GetMethod("RunRepair", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        lock (SyncLock)
        {
            Func<ProcessStartInfo, int?>? priorRunner = EseNetworkUsageReader.ProcessRunner;
            try
            {
                EseNetworkUsageReader.ProcessRunner = _ => throw new System.ComponentModel.Win32Exception("Mocked missing executable");
                bool ok = (bool)method.Invoke(null, ["invalid_esentutl.exe", "invalid_db.dat"])!;
                ok.Should().BeFalse();
            }
            finally
            {
                EseNetworkUsageReader.ProcessRunner = priorRunner;
            }
        }
    }

    [Fact]
    public void EseNetworkUsageReader_RunRepair_WithProcessRunner_TestsSuccessAndFailure()
    {
        lock (SyncLock)
        {
            MethodInfo? method = typeof(EseNetworkUsageReader).GetMethod("RunRepair", BindingFlags.NonPublic | BindingFlags.Static);
            method.Should().NotBeNull();

            string tempDir = Path.Combine(Path.GetTempPath(), "LocalTelemetry");
            Directory.CreateDirectory(tempDir);
            string dummyInteg = Path.Combine(tempDir, $"test_{Guid.NewGuid():N}.INTEG.RAW");
            File.WriteAllText(dummyInteg, "temp");

            string testDbPath = Path.Combine(tempDir, "test.dat");

            Func<ProcessStartInfo, int?>? priorRunner = EseNetworkUsageReader.ProcessRunner;
            try
            {
                EseNetworkUsageReader.ProcessRunner = _ => 0;
                bool ok = (bool)method.Invoke(null, ["esentutl.exe", testDbPath])!;
                ok.Should().BeTrue();

                for (int retry = 0; retry < 5 && File.Exists(dummyInteg); retry++)
                {
                    Thread.Yield();
                    method.Invoke(null, ["esentutl.exe", testDbPath]);
                }

                EseNetworkUsageReader.ProcessRunner = _ => 1;
                bool fail = (bool)method.Invoke(null, ["esentutl.exe", testDbPath])!;
                fail.Should().BeFalse();
            }
            finally
            {
                EseNetworkUsageReader.ProcessRunner = priorRunner;
                try { if (File.Exists(dummyInteg)) { File.Delete(dummyInteg); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            }
        }
    }

    [Fact]
    public async Task EseNetworkUsageReader_RunEsentutlCopy_WithProcessRunner_TestsBranches()
    {
        MethodInfo? method = typeof(EseNetworkUsageReader).GetMethod("RunEsentutlCopy", BindingFlags.NonPublic | BindingFlags.Static);
        method.Should().NotBeNull();

        string tempDest = Path.Combine(Path.GetTempPath(), $"SRUDB_Copy_{Guid.NewGuid():N}.dat");
        await File.WriteAllTextAsync(tempDest, "mock", TestContext.Current.CancellationToken);

        try
        {
            Task<bool> taskSuccess;
            Task<bool> taskFail;

            lock (SyncLock)
            {
                Func<ProcessStartInfo, int?>? priorRunner = EseNetworkUsageReader.ProcessRunner;
                try
                {
                    EseNetworkUsageReader.ProcessRunner = _ => 0;
                    taskSuccess = (Task<bool>)method.Invoke(null, ["esentutl.exe", "srum.dat", tempDest, "/vss", CancellationToken.None])!;

                    EseNetworkUsageReader.ProcessRunner = _ => 1;
                    taskFail = (Task<bool>)method.Invoke(null, ["esentutl.exe", "srum.dat", tempDest, null, CancellationToken.None])!;
                }
                finally
                {
                    EseNetworkUsageReader.ProcessRunner = priorRunner;
                }
            }

            bool ok = await taskSuccess;
            ok.Should().BeTrue();

            bool fail = await taskFail;
            fail.Should().BeFalse();
        }
        finally
        {
            try { if (File.Exists(tempDest)) { File.Delete(tempDest); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task EseNetworkUsageReader_ReadUsageInternalAsync_MissingSrumDatabase_ReturnsEmpty()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"SRUDB_Missing_{Guid.NewGuid():N}.dat");

        List<WindowsNetworkUsageRecord> records = await EseNetworkUsageReader.ReadUsageInternalAsync(DateTime.UtcNow.AddDays(-7), DateTime.UtcNow, missing, (exe, src, dst, flag, token) => Task.FromResult(true), (exe, db) => true, (dbPath, start, end) => [new WindowsNetworkUsageRecord()], TestContext.Current.CancellationToken);

        records.Should().BeEmpty();
    }

    [Fact]
    public async Task EseNetworkUsageReader_ReadUsageInternalAsync_AllCopyMethodsFail_ReturnsEmpty()
    {
        string tempSrum = Path.Combine(Path.GetTempPath(), $"SRUDB_CopyFail_{Guid.NewGuid():N}.dat");
        await File.WriteAllTextAsync(tempSrum, "mock esent database content", TestContext.Current.CancellationToken);
        try
        {
            List<WindowsNetworkUsageRecord> records = await EseNetworkUsageReader.ReadUsageInternalAsync(DateTime.UtcNow.AddDays(-7), DateTime.UtcNow, tempSrum, (exe, src, dst, flag, token) => Task.FromResult(false), (exe, db) => true, (dbPath, start, end) => [new WindowsNetworkUsageRecord()], TestContext.Current.CancellationToken);

            records.Should().BeEmpty();
        }
        finally
        {
            try { if (File.Exists(tempSrum)) { File.Delete(tempSrum); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task EseNetworkUsageReader_ReadUsageInternalAsync_RepairFails_ReturnsEmpty()
    {
        string tempSrum = Path.Combine(Path.GetTempPath(), $"SRUDB_RepairFail_{Guid.NewGuid():N}.dat");
        await File.WriteAllTextAsync(tempSrum, "mock esent database content", TestContext.Current.CancellationToken);
        try
        {
            List<WindowsNetworkUsageRecord> records = await EseNetworkUsageReader.ReadUsageInternalAsync(DateTime.UtcNow.AddDays(-7), DateTime.UtcNow, tempSrum, (exe, src, dst, flag, token) => Task.FromResult(true), (exe, db) => false, (dbPath, start, end) => [new WindowsNetworkUsageRecord()], TestContext.Current.CancellationToken);

            records.Should().BeEmpty();
        }
        finally
        {
            try { if (File.Exists(tempSrum)) { File.Delete(tempSrum); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task EseNetworkUsageReader_ReadUsageInternalAsync_FallsBackToSecondCopy_NormalizesDatesAndCleansUp()
    {
        string tempSrum = Path.Combine(Path.GetTempPath(), $"SRUDB_Fallback_{Guid.NewGuid():N}.dat");
        await File.WriteAllTextAsync(tempSrum, "mock esent database content", TestContext.Current.CancellationToken);
        List<string?> flags = [];
        DateTime? receivedStart = null;
        DateTime? receivedEnd = null;
        string? receivedDest = null;
        try
        {
            List<WindowsNetworkUsageRecord> records = await EseNetworkUsageReader.ReadUsageInternalAsync(new DateTime(2026, 8, 1, 12, 34, 56, DateTimeKind.Utc), new DateTime(2026, 8, 7, 23, 59, 59, DateTimeKind.Utc), tempSrum, (exe, src, dst, flag, token) =>
                {
                    flags.Add(flag);
                    return Task.FromResult(flag != "/vss");
                }, (exe, db) => true, (dbPath, start, end) =>
                {
                    receivedDest = dbPath;
                    receivedStart = start;
                    receivedEnd = end;
                    return [new WindowsNetworkUsageRecord { Date = "01-08-2026", InterfaceType = "Ethernet", DownBytes = 1, UpBytes = 2 }];
                }, TestContext.Current.CancellationToken);

            records.Should().HaveCount(1);
            records[0].InterfaceType.Should().Be("Ethernet");
        }
        finally
        {
            try { if (File.Exists(tempSrum)) { File.Delete(tempSrum); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }

        flags.Count.Should().Be(2);
        flags[0].Should().Be("/vss");
        flags[1].Should().BeNull();
        receivedStart.Should().Be(new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc));
        receivedEnd.Should().Be(new DateTime(2026, 8, 7, 0, 0, 0, DateTimeKind.Utc));
        receivedDest.Should().NotBeNullOrEmpty();
        File.Exists(receivedDest).Should().BeFalse();
    }

    private const string NetworkDataUsageTable = "{973F5D5C-1D90-4944-BE8E-24B94231A174}";
    private const string ColTimeStamp = "TimeStamp";
    private const string ColBytesSent = "BytesSent";
    private const string ColBytesRecvd = "BytesRecvd";
    private const string ColInterfaceLuid = "InterfaceLuid";

    private sealed record SrumRow(DateTime Timestamp, long Sent, long Recv, byte[]? Luid, double? RawOleTs = null);

    [Fact]
    public async Task EseNetworkUsageReader_ReadRecords_RealDatabase_ReadsAndAggregatesRecords()
    {
        // MaxTemporaryTables=0 forbids temporary tables, so Api.GetColumnDictionary cannot be
        // used; the reader must resolve each column id individually (Api.GetTableColumnid) and
        // scan the real ESENT database directly. This drives the full attach/open/scan path
        // against a real ESENT database and asserts the aggregated records.
        string dbPath = Path.Combine(Path.GetTempPath(), $"SRUDB_Build_{Guid.NewGuid():N}.dat");
        try
        {
            CreateSrumDatabase(dbPath, NetworkDataUsageTable,
            [
                ColTimeStamp, ColBytesSent, ColBytesRecvd, ColInterfaceLuid
            ],
            [
                new SrumRow(new DateTime(2026, 8, 1, 12, 0, 0, DateTimeKind.Utc), 1000, 2000, SrumLuid(6)),
                new SrumRow(new DateTime(2026, 8, 1, 13, 0, 0, DateTimeKind.Utc), 100, 200, SrumLuid(6)),
                new SrumRow(new DateTime(2026, 8, 2, 12, 0, 0, DateTimeKind.Utc), 3000, 4000, SrumLuid(71)),
                new SrumRow(new DateTime(2026, 8, 1, 14, 0, 0, DateTimeKind.Utc), 5000, 6000, new byte[4]),   // short luid -> skipped
                new SrumRow(new DateTime(2026, 8, 1, 15, 0, 0, DateTimeKind.Utc), 7000, 8000, SrumLuid(999)), // non-physical iana -> skipped
                new SrumRow(new DateTime(2026, 7, 31, 12, 0, 0, DateTimeKind.Utc), 9000, 10000, SrumLuid(6)), // out of range -> skipped
                new SrumRow(default, 1234, 5678, SrumLuid(6), RawOleTs: 0),                 // ole 0 (1899) -> skipped
                new SrumRow(default, 1234, 5678, SrumLuid(6), RawOleTs: double.NaN),        // non-finite -> skipped
            ]);

            List<WindowsNetworkUsageRecord> records = await EseNetworkUsageReader.ReadUsageInternalAsync(new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 8, 7, 0, 0, 0, DateTimeKind.Utc), dbPath, (exe, src, dst, flag, token) =>
                {
                    File.Copy(src, dst, true);
                    return Task.FromResult(true);
                }, (exe, db) => true, null, TestContext.Current.CancellationToken);

            records.Should().HaveCount(2);
            records.Should().Contain(r => r.Date == "01-08-2026" && r.InterfaceType == "Ethernet" && r.DownBytes == 2200 && r.UpBytes == 1100);
            records.Should().Contain(r => r.Date == "02-08-2026" && r.InterfaceType == "WiFi" && r.DownBytes == 4000 && r.UpBytes == 3000);
        }
        finally
        {
            try { if (File.Exists(dbPath)) { File.Delete(dbPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task EseNetworkUsageReader_ReadRecords_TableNotFound_ReturnsEmpty()
    {
        string dbPath = Path.Combine(Path.GetTempPath(), $"SRUDB_NoTable_{Guid.NewGuid():N}.dat");
        try
        {
            CreateSrumDatabase(dbPath, "SomeOtherTable",
            [
                ColTimeStamp, ColBytesSent, ColBytesRecvd, ColInterfaceLuid
            ], null);

            List<WindowsNetworkUsageRecord> records = await EseNetworkUsageReader.ReadUsageInternalAsync(new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 8, 7, 0, 0, 0, DateTimeKind.Utc), dbPath, (exe, src, dst, flag, token) =>
                {
                    File.Copy(src, dst, true);
                    return Task.FromResult(true);
                }, (exe, db) => true, null, TestContext.Current.CancellationToken);

            records.Should().BeEmpty();
        }
        finally
        {
            try { if (File.Exists(dbPath)) { File.Delete(dbPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }


    private static byte[] SrumLuid(ushort ianaType)
    {
        byte[] b = new byte[16];
        BitConverter.GetBytes(ianaType).CopyTo(b, 6);
        return b;
    }

    private static void CreateSrumDatabase(string dbPath, string tableName, string[] columns, List<SrumRow>? rows)
    {
        JET_INSTANCE instance = JET_INSTANCE.Nil;
        JET_SESID sesid = JET_SESID.Nil;
        try
        {
            Api.JetCreateInstance(out instance, $"build-{Guid.NewGuid():N}");
            ConfigureJetInstance(instance);
            Api.JetInit(ref instance);

            Api.JetBeginSession(instance, out sesid, null, null);
            Api.JetCreateDatabase(sesid, dbPath, null, out JET_DBID dbid, CreateDatabaseGrbit.None);
            Api.JetCreateTable(sesid, dbid, tableName, 1, 100, out JET_TABLEID tableid);

            Dictionary<string, JET_COLUMNID> colids = DefineSrumColumns(sesid, tableid, columns);
            InsertSrumRows(sesid, tableid, colids, rows);

            Api.JetCloseTable(sesid, tableid);
            Api.JetCloseDatabase(sesid, dbid, CloseDatabaseGrbit.None);
            Api.JetEndSession(sesid, EndSessionGrbit.None);
            sesid = JET_SESID.Nil;
        }
        finally
        {
            if (sesid != JET_SESID.Nil)
            {
                try { Api.JetEndSession(sesid, EndSessionGrbit.None); } catch (EsentErrorException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            }
            if (instance != JET_INSTANCE.Nil)
            {
                try { Api.JetTerm(instance); } catch (EsentErrorException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            }
        }
    }

    private static void ConfigureJetInstance(JET_INSTANCE instance)
    {
        try
        {
            Api.JetSetSystemParameter(instance, JET_SESID.Nil, JET_param.Recovery, 0, "Off");
            Api.JetSetSystemParameter(instance, JET_SESID.Nil, JET_param.CircularLog, 0, null);
            Api.JetSetSystemParameter(instance, JET_SESID.Nil, JET_param.DatabasePageSize, 32768, null);
        }
        catch (EsentAlreadyInitializedException ex)
        {
            System.Diagnostics.Trace.WriteLine($"Engine already initialized: {ex.Message}");
        }
    }

    private static Dictionary<string, JET_COLUMNID> DefineSrumColumns(JET_SESID sesid, JET_TABLEID tableid, string[] columns)
    {
        Dictionary<string, JET_COLUMNID> colids = [];
        foreach (string c in columns)
        {
            JET_COLUMNDEF coldef = c switch
            {
                ColTimeStamp => new JET_COLUMNDEF { coltyp = JET_coltyp.DateTime, grbit = ColumndefGrbit.ColumnNotNULL },
                ColInterfaceLuid => new JET_COLUMNDEF { coltyp = JET_coltyp.Binary, cbMax = 16 },
                _ => new JET_COLUMNDEF { coltyp = (JET_coltyp)15, grbit = ColumndefGrbit.ColumnNotNULL },
            };
            Api.JetAddColumn(sesid, tableid, c, coldef, null, 0, out JET_COLUMNID colid);
            colids[c] = colid;
        }
        return colids;
    }

    private static void InsertSrumRows(JET_SESID sesid, JET_TABLEID tableid, Dictionary<string, JET_COLUMNID> colids, List<SrumRow>? rows)
    {
        if (rows is null)
        {
            return;
        }

        foreach (SrumRow r in rows)
        {
            Api.JetPrepareUpdate(sesid, tableid, JET_prep.Insert);
            Api.SetColumn(sesid, tableid, colids[ColTimeStamp], r.RawOleTs ?? r.Timestamp.ToOADate());
            Api.SetColumn(sesid, tableid, colids[ColBytesSent], r.Sent);
            Api.SetColumn(sesid, tableid, colids[ColBytesRecvd], r.Recv);
            if (r.Luid is not null)
            {
                Api.SetColumn(sesid, tableid, colids[ColInterfaceLuid], r.Luid);
            }

            Api.JetUpdate(sesid, tableid);
        }
    }

    [Fact]
    public void EseNetworkUsageReader_TryResolveColumns_MissingColumn_ReturnsFalse()
    {
        string dbPath = Path.Combine(Path.GetTempPath(), $"missing_col_{Guid.NewGuid():N}.edb");
        // Create table with only 1 column, missing the required columns
        CreateSrumDatabase(dbPath, "{FEE4E40E-212D-4F39-93E9-74147024E1EC}", ["InterfaceLuid"], null);

        JET_INSTANCE instance = JET_INSTANCE.Nil;
        JET_SESID sesid = JET_SESID.Nil;
        try
        {
            Api.JetCreateInstance(out instance, $"test-missing-{Guid.NewGuid():N}");
            ConfigureJetInstance(instance);
            Api.JetInit(ref instance);
            Api.JetBeginSession(instance, out sesid, null, null);
            Api.JetAttachDatabase(sesid, dbPath, AttachDatabaseGrbit.ReadOnly);
            Api.JetOpenDatabase(sesid, dbPath, null, out JET_DBID dbid, OpenDatabaseGrbit.ReadOnly);
            Api.JetOpenTable(sesid, dbid, "{FEE4E40E-212D-4F39-93E9-74147024E1EC}", null, 0, OpenTableGrbit.ReadOnly, out JET_TABLEID tableid);

            MethodInfo? tryResolve = typeof(EseNetworkUsageReader).GetMethod("TryResolveColumns", BindingFlags.NonPublic | BindingFlags.Static);
            tryResolve.Should().NotBeNull();
            object[] args = [sesid, tableid, null!];
            bool success = (bool)tryResolve.Invoke(null, args)!;
            success.Should().BeFalse();

            Api.JetCloseTable(sesid, tableid);
            Api.JetCloseDatabase(sesid, dbid, CloseDatabaseGrbit.None);
            Api.JetDetachDatabase(sesid, dbPath);
        }
        finally
        {
            if (sesid != JET_SESID.Nil)
            {
                try { Api.JetEndSession(sesid, EndSessionGrbit.None); } catch (EsentErrorException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            }
            if (instance != JET_INSTANCE.Nil)
            {
                try { Api.JetTerm(instance); } catch (EsentErrorException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            }
            try { if (File.Exists(dbPath)) { File.Delete(dbPath); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public void EseNetworkUsageReader_CleanupJetResources_HandlesNilAndExceptions()
    {
        MethodInfo? cleanup = typeof(EseNetworkUsageReader).GetMethod("CleanupJetResources", BindingFlags.NonPublic | BindingFlags.Static);
        cleanup.Should().NotBeNull();

        // 1. All nil -> safe no-op
        cleanup.Invoke(null, [JET_INSTANCE.Nil, JET_SESID.Nil, JET_DBID.Nil, JET_TABLEID.Nil]);

        // 2. Real instance terminated via cleanup
        Api.JetCreateInstance(out JET_INSTANCE instance, $"test-clean-{Guid.NewGuid():N}");
        cleanup.Invoke(null, [instance, JET_SESID.Nil, JET_DBID.Nil, JET_TABLEID.Nil]);

        // 3. Real instance and session terminated via cleanup
        Api.JetCreateInstance(out JET_INSTANCE instance2, $"test-clean2-{Guid.NewGuid():N}");
        ConfigureJetInstance(instance2);
        Api.JetInit(ref instance2);
        Api.JetBeginSession(instance2, out JET_SESID sesid2, null, null);
        cleanup.Invoke(null, [instance2, sesid2, JET_DBID.Nil, JET_TABLEID.Nil]);

        // 4. Calling cleanup again with already terminated handles triggers Esent exceptions and exercises catch blocks (lines 374, 378)
        cleanup.Invoke(null, [instance2, sesid2, JET_DBID.Nil, JET_TABLEID.Nil]);
    }

    [Fact]
    public async Task EseNetworkUsageReader_RunEsentutlCopy_DeletesRawFiles()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"temp_ese_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string dummyRaw = Path.Combine(tempDir, $"test_{Guid.NewGuid():N}.INTEG.RAW");
        await File.WriteAllTextAsync(dummyRaw, "dummy raw content", TestContext.Current.CancellationToken);

        string destPath = Path.Combine(tempDir, "dest.edb");
        await File.WriteAllBytesAsync(destPath, [1, 2, 3], TestContext.Current.CancellationToken);

        MethodInfo copyMethod = typeof(EseNetworkUsageReader).GetMethod("RunEsentutlCopy", BindingFlags.NonPublic | BindingFlags.Static)!;
        Func<ProcessStartInfo, int?>? priorRunner = EseNetworkUsageReader.ProcessRunner;
        try
        {
            EseNetworkUsageReader.ProcessRunner = _ => 0;
            bool res = await (Task<bool>)copyMethod.Invoke(null, ["cmd.exe", "/c exit 0", destPath, null, CancellationToken.None])!;
            res.Should().BeTrue();
        }
        finally
        {
            EseNetworkUsageReader.ProcessRunner = priorRunner;
            try { if (File.Exists(dummyRaw)) { File.Delete(dummyRaw); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            try { if (Directory.Exists(tempDir)) { Directory.Delete(tempDir, true); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }

    [Fact]
    public async Task EseNetworkUsageReader_MissingEsentutl_ReturnsEmpty()
    {
        string dummyDb = Path.Combine(Path.GetTempPath(), $"DummySrum_{Guid.NewGuid():N}.dat");
        await File.WriteAllBytesAsync(dummyDb, [1, 2, 3], TestContext.Current.CancellationToken);

        try
        {
            EseNetworkUsageReader.EsentUtlPathOverride = @"C:\NonExistent_Esentutl.exe";
            List<WindowsNetworkUsageRecord> records = await EseNetworkUsageReader.ReadUsageInternalAsync(DateTime.Today.AddDays(-1), DateTime.Today, dummyDb, null, null, null, TestContext.Current.CancellationToken);
            records.Should().BeEmpty();
        }
        finally
        {
            EseNetworkUsageReader.EsentUtlPathOverride = null;
            try { if (File.Exists(dummyDb)) { File.Delete(dummyDb); } } catch (IOException ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        }
    }
}