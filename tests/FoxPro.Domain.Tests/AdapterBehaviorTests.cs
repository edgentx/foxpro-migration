using FoxPro.Adapters.Sql;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Xunit;

namespace FoxPro.Domain.Tests;

/// <summary>
/// Adapter rules the supplied extract does not exercise, on small databases
/// built for each one.
/// </summary>
public sealed class AdapterBehaviorTests : IDisposable
{
    readonly string _path = Path.Combine(Path.GetTempPath(), $"foxpro-{Guid.NewGuid():n}.db");

    string Conn => $"Data Source={_path};Pooling=False";

    public void Dispose() => File.Delete(_path);

    void Execute(string sql)
    {
        using var conn = new SqliteConnection(Conn);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// The covering indexes make SQLite answer an unordered query in key order,
    /// which is what any database is free to do when no order is asked for.
    /// </summary>
    [Fact]
    public async Task Rows_come_back_in_record_order_even_when_an_index_would_reorder_them()
    {
        Execute("""
            CREATE TABLE x86_26 (lineamt NUMERIC, incdec NUMERIC, mdnum TEXT, actnum TEXT, level0 NUMERIC, app_grp TEXT, mpc TEXT, accept DATE, unread VARCHAR(2000));
            CREATE INDEX x ON x86_26 (app_grp, lineamt, incdec, mdnum, actnum, level0, mpc, accept);
            INSERT INTO x86_26 VALUES (1,1,'','',1,'ZZZZ','','2025-07-01',''), (2,1,'','',1,'AAAA','','2025-07-01','');
            CREATE TABLE qrcap1 (apprgrp TEXT, mpc TEXT, unread VARCHAR(2000));
            CREATE INDEX y ON qrcap1 (apprgrp, mpc);
            INSERT INTO qrcap1 VALUES ('ZZZZ','M',''), ('AAAA','M','');
            """);

        var journal = await new SqlJournalLineSource(Conn, SqlProvider.Sqlite).JournalLinesAsync(default);
        var budget = await new SqlCapitalProgramSource(Conn, SqlProvider.Sqlite).ProgramLinesAsync(default);

        Assert.Equal(["ZZZZ", "AAAA"], journal.Select(l => l.AppGrp));
        Assert.Equal(["ZZZZ", "AAAA"], budget.Select(l => l.AppGrp));
    }

    /// <summary>
    /// A fixed-width CHAR column returns its padding. "AGO     " and "AGO" are
    /// one key to FoxPro, and must not become two hierarchy nodes here.
    /// </summary>
    [Fact]
    public async Task Blank_padding_is_removed_from_character_columns()
    {
        Execute("""
            CREATE TABLE x86_26 (lineamt NUMERIC, incdec NUMERIC, mdnum TEXT, actnum TEXT, level0 NUMERIC, app_grp TEXT, mpc TEXT, accept DATE);
            INSERT INTO x86_26 VALUES (1.25,1,'AGO     ','        ',3,'DCAM  ','MP  ','2025-07-01');
            CREATE TABLE qrcap1 (apprgrp TEXT, mpc TEXT, mdnum TEXT);
            INSERT INTO qrcap1 VALUES ('DCAM  ','    ','AGO ');
            """);

        var line = Assert.Single(await new SqlJournalLineSource(Conn, SqlProvider.Sqlite).JournalLinesAsync(default));
        Assert.Equal(("AGO", "", "DCAM", "MP"), (line.MdNum, line.ActNum, line.AppGrp, line.Mpc));

        var budget = Assert.Single(await new SqlCapitalProgramSource(Conn, SqlProvider.Sqlite).ProgramLinesAsync(default));
        Assert.Equal(("DCAM", "", "AGO"), (budget.AppGrp, budget.Mpc, budget.MdNum));
    }

    /// <summary>Percent, underscore and bracket are wildcards to one database or the other, and text to a caller.</summary>
    [Theory]
    [InlineData("_", "B_X")]
    [InlineData("%", "C%X")]
    [InlineData("[", "D[X")]
    [InlineData("\\", "E\\X")]
    [InlineData("a", "AXX")]
    public async Task Search_text_is_matched_literally_and_without_regard_to_case(string search, string expected)
    {
        Execute("""
            CREATE TABLE qrcap1 (program TEXT, progname TEXT, mpc TEXT, mpc_name TEXT, budget NUMERIC, exptot NUMERIC, enctot NUMERIC);
            INSERT INTO qrcap1 VALUES ('1','AXX','','',0,0,0), ('2','B_X','','',0,0,0), ('3','C%X','','',0,0,0), ('4','D[X','','',0,0,0), ('5','E\X','','',0,0,0);
            """);

        var rows = await new SqlProgramCatalog(Conn, SqlProvider.Sqlite).SearchAsync(search, 200, default);

        Assert.Equal([expected], rows.Select(r => r.ProgName));
    }

    /// <summary>Two programs share a code in the supplied extract, so the code alone does not fix the order.</summary>
    [Fact]
    public async Task Programs_with_the_same_code_come_back_in_record_order()
    {
        Execute("""
            CREATE TABLE qrcap1 (program TEXT, progname TEXT, mpc TEXT, mpc_name TEXT, budget NUMERIC, exptot NUMERIC, enctot NUMERIC);
            CREATE INDEX z ON qrcap1 (program, progname, mpc, mpc_name, budget, exptot, enctot);
            INSERT INTO qrcap1 VALUES ('1','second by name','','',0,0,0), ('1','first by name','','',0,0,0);
            """);

        var rows = await new SqlProgramCatalog(Conn, SqlProvider.Sqlite).SearchAsync(null, 200, default);

        Assert.Equal(["second by name", "first by name"], rows.Select(r => r.ProgName));
    }

    /// <summary>
    /// SQLite keeps a -wal file beside a database in WAL mode while any
    /// connection is open and deletes it when the last one closes, so a file
    /// left behind is a connection nobody closed.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Every_adapter_closes_its_connection_whether_or_not_its_query_succeeds(bool tablesExist)
    {
        Execute("PRAGMA journal_mode = WAL; CREATE TABLE other (x);");
        if (tablesExist)
        {
            Execute("""
                CREATE TABLE x86_26 (lineamt NUMERIC, incdec NUMERIC, mdnum TEXT, actnum TEXT, level0 NUMERIC, app_grp TEXT, mpc TEXT, accept DATE);
                CREATE TABLE qrcap1 (program TEXT, progname TEXT, apprgrp TEXT, mpc TEXT, mpc_name TEXT, budget NUMERIC, exptot NUMERIC, enctot NUMERIC);
                """);
        }

        using (var open = new SqliteConnection(Conn))
        {
            open.Open();
            using var cmd = open.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM other";
            cmd.ExecuteScalar();
            Assert.True(File.Exists(_path + "-wal"), "an open connection should be visible to this test");
        }

        foreach (var (adapter, read) in new (string, Func<Task>)[]
        {
            ("journal", () => new SqlJournalLineSource(Conn, SqlProvider.Sqlite).JournalLinesAsync(default)),
            ("budget", () => new SqlCapitalProgramSource(Conn, SqlProvider.Sqlite).ProgramLinesAsync(default)),
            ("catalog", () => new SqlProgramCatalog(Conn, SqlProvider.Sqlite).SearchAsync("a", 5, default)),
        })
        {
            var error = await Record.ExceptionAsync(read);

            Assert.Equal(tablesExist, error is null);
            Assert.False(File.Exists(_path + "-wal"), $"the {adapter} adapter left its connection open");
        }
    }

    /// <summary>
    /// SqlClient refuses to open any connection when the runtime is in
    /// globalization invariant mode. With nothing listening on the port, the
    /// failure must be the network's and not that refusal.
    /// </summary>
    [Fact]
    public async Task The_sql_server_driver_is_allowed_to_open_a_connection()
    {
        const string NothingListens =
            "Server=tcp:127.0.0.1,1;Database=x;User Id=u;Password=p;Connect Timeout=2;ConnectRetryCount=0;Encrypt=False";

        await Assert.ThrowsAsync<SqlException>(() =>
            new SqlJournalLineSource(NothingListens, SqlProvider.SqlServer).JournalLinesAsync(default));
    }

    [Fact]
    public async Task A_read_stops_when_its_caller_has_gone_away()
    {
        var gone = new CancellationToken(canceled: true);
        var extract = $"Data Source={TestData.DatabasePath}";

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new SqlJournalLineSource(extract, SqlProvider.Sqlite).JournalLinesAsync(gone));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new SqlCapitalProgramSource(extract, SqlProvider.Sqlite).ProgramLinesAsync(gone));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new SqlProgramCatalog(extract, SqlProvider.Sqlite).SearchAsync(null, 5, gone));
    }
}
