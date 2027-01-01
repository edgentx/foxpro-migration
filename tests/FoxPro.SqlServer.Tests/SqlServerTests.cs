using System.Text.Json;
using FoxPro.Adapters.Sql;
using FoxPro.Domain.Qr86_26;
using FoxPro.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace FoxPro.SqlServer.Tests;

/// <summary>
/// The adapters and the QR86_26 report against a real SQL Server, compared with
/// the SQLite path and with the same golden file the other tests use.
/// </summary>
public sealed class SqlServerTests(SqlServerDatabase database) : IClassFixture<SqlServerDatabase>
{
    static string Sqlite => $"Data Source={GoldenFile.DatabasePath};Mode=ReadOnly";

    [SqlServerFact]
    public async Task The_journal_adapter_reads_the_same_lines_in_the_same_order()
    {
        var expected = await new SqlJournalLineSource(Sqlite, SqlProvider.Sqlite).JournalLinesAsync(default);
        var actual = await new SqlJournalLineSource(database.ConnectionString, SqlProvider.SqlServer).JournalLinesAsync(default);

        Assert.Equal(1038, actual.Count);
        Assert.Contains(actual, l => decimal.Truncate(l.LineAmt) != l.LineAmt);
        Assert.Equal(expected, actual);
    }

    [SqlServerFact]
    public async Task The_budget_adapter_reads_the_same_lines_in_the_same_order()
    {
        var expected = await new SqlCapitalProgramSource(Sqlite, SqlProvider.Sqlite).ProgramLinesAsync(default);
        var actual = await new SqlCapitalProgramSource(database.ConnectionString, SqlProvider.SqlServer).ProgramLinesAsync(default);

        Assert.Equal(5655, actual.Count);
        Assert.Equal(expected, actual);
    }

    [SqlServerFact]
    public async Task The_catalog_adapter_returns_the_same_rows_for_the_same_search()
    {
        var expected = new SqlProgramCatalog(Sqlite, SqlProvider.Sqlite);
        var actual = new SqlProgramCatalog(database.ConnectionString, SqlProvider.SqlServer);

        foreach (var search in new[] { null, "park", "PARK", "_", "%", "[", "no program has this name" })
        {
            Assert.Equal(await expected.SearchAsync(search, 200, default), await actual.SearchAsync(search, 200, default));
        }

        Assert.NotEmpty(await actual.SearchAsync("park", 200, default));
        Assert.Equal(5, (await actual.SearchAsync(null, 5, default)).Count);
    }

    /// <summary>The whole application on the sqlserver setting, against the golden file.</summary>
    [SqlServerFact]
    public async Task The_report_served_from_sql_server_matches_the_golden_file()
    {
        await using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b
            .UseEnvironment("Production")
            .UseSetting("Database:Provider", "sqlserver")
            .UseSetting("Database:ConnectionString", database.ConnectionString));
        using var client = api.CreateClient();

        using var health = JsonDocument.Parse(await client.GetStringAsync("/api/health"));
        using var a = JsonDocument.Parse(await client.GetStringAsync("/api/qr86_26/table-a?limit=5000"));
        using var b = JsonDocument.Parse(await client.GetStringAsync("/api/qr86_26/table-b?limit=5000"));

        Assert.Equal("sqlserver", health.RootElement.GetProperty("provider").GetString());
        Assert.Equal(GoldenFile.TableA, GoldenFile.Rows(a.RootElement.GetProperty("rows"), GoldenFile.TableAColumns));
        Assert.Equal(GoldenFile.TableB, GoldenFile.Rows(b.RootElement.GetProperty("rows"), GoldenFile.TableBColumns));
    }

    /// <summary>A table with fixed-width CHAR columns, and a QRCAP1 that does have MDNUM.</summary>
    [SqlServerFact]
    public async Task Fixed_width_columns_and_a_present_mdnum_are_read_correctly()
    {
        var connectionString = await database.CreateAsync("""
            CREATE TABLE dbo.x86_26 (recno int, lineamt decimal(14,2), incdec int, mdnum char(8), actnum char(8), level0 int, app_grp char(6), mpc char(6), accept date);
            INSERT INTO dbo.x86_26 VALUES (1, 10.25, 1, 'AGO', '', 3, 'DCAM', 'MPCA', '2025-07-01');
            CREATE TABLE dbo.qrcap1 (recno int, apprgrp char(6), mpc char(6), mdnum char(8));
            INSERT INTO dbo.qrcap1 VALUES (1, 'NEWG', 'NEWM', 'XYZ');
            """);

        var line = Assert.Single(await new SqlJournalLineSource(connectionString, SqlProvider.SqlServer).JournalLinesAsync(default));
        var budget = Assert.Single(await new SqlCapitalProgramSource(connectionString, SqlProvider.SqlServer).ProgramLinesAsync(default));

        Assert.Equal(new JournalLine(10.25m, 1, "AGO", "", 3, "DCAM", "MPCA", "2025-07-01"), line);
        Assert.Equal(new CapitalProgramLine("NEWG", "NEWM", "XYZ"), budget);
    }
}
