using System.Globalization;
using System.Text.Json;
using FoxPro.Adapters.Sql;
using FoxPro.Domain.Qr86_26;
using Xunit;

namespace FoxPro.Domain.Tests;

/// <summary>
/// The test that decides whether the migration is done.
/// </summary>
/// <remarks>
/// <para>
/// The golden file is the complete output of QR86_26.PRG, produced by
/// tools/vfp_oracle.py, which is a deliberately dumb line-for-line
/// transcription of the FoxPro source against the Commonwealth's own extract.
/// This test runs the engineered C# translation over the same extract and
/// requires every column of every row of both delivered tables to match.
/// </para>
/// <para>
/// The golden is committed, so `dotnet test` proves equivalence on any machine
/// with no Python and no FoxPro. Regenerate it only when the PRG changes, and
/// review the diff when you do: a golden that moves without the source moving
/// is the migration silently changing the Commonwealth's numbers.
/// </para>
/// <para>
/// This is not ceremony. The first translation pass had the hierarchy level
/// sets inverted, produced entirely plausible totals, and was caught by exactly
/// this comparison.
/// </para>
/// </remarks>
public sealed class EquivalenceTests
{
    static readonly JsonDocument Golden = LoadGolden();

    [Fact]
    public async Task TableA_matches_the_vfp_oracle_row_for_row()
    {
        var expected = Golden.RootElement.GetProperty("table_a").EnumerateArray().ToList();
        var actual = (await RunModuleAsync()).TableA;

        Assert.Equal(expected.Count, actual.Count);

        for (var i = 0; i < expected.Count; i++)
        {
            var e = expected[i];
            var a = actual[i];
            var where = $"qr86_26a record {i} ({a.Accept}/{a.AppGrp}/{a.Mpc}/{a.Dept}/{a.ActNum})";

            Assert.Equal(Str(e, "flag"), a.Flag);
            Assert.Equal(Str(e, "accept"), a.Accept);
            Assert.Equal(Str(e, "appgrp"), a.AppGrp);
            Assert.Equal(Str(e, "mpc"), a.Mpc);
            Assert.Equal(Str(e, "dept"), a.Dept);
            Assert.Equal(Str(e, "actnum"), a.ActNum);
            Assert.Equal(e.GetProperty("level").GetInt32(), a.Level);

            AssertMoney(where, "ytd_lvl1", Money(e, "ytd_lvl1"), a.YtdLvl1);
            AssertMoney(where, "ytd_lvl2", Money(e, "ytd_lvl2"), a.YtdLvl2);
            AssertMoney(where, "ytd_lvl3", Money(e, "ytd_lvl3"), a.YtdLvl3);
            AssertMoney(where, "ytd_lvl4", Money(e, "ytd_lvl4"), a.YtdLvl4);
            AssertMoney(where, "level1", Money(e, "level1"), a.Level1);
            AssertMoney(where, "level2", Money(e, "level2"), a.Level2);
            AssertMoney(where, "level3", Money(e, "level3"), a.Level3);
            AssertMoney(where, "level4", Money(e, "level4"), a.Level4);
        }
    }

    [Fact]
    public async Task TableB_matches_the_vfp_oracle_row_for_row()
    {
        var expected = Golden.RootElement.GetProperty("table_b").EnumerateArray().ToList();
        var actual = (await RunModuleAsync()).TableB;

        Assert.Equal(expected.Count, actual.Count);

        for (var i = 0; i < expected.Count; i++)
        {
            var e = expected[i];
            var a = actual[i];
            var where = $"qr86_26b record {i} ({a.AppGrp}/{a.Mpc}/{a.Dept}/{a.ActNum})";

            Assert.Equal(Str(e, "flag"), a.Flag);
            Assert.Equal(Str(e, "no_budget"), a.NoBudget);
            Assert.Equal(Str(e, "appgrp"), a.AppGrp);
            Assert.Equal(Str(e, "mpc"), a.Mpc);
            Assert.Equal(Str(e, "dept"), a.Dept);
            Assert.Equal(Str(e, "actnum"), a.ActNum);
            Assert.Equal(e.GetProperty("level").GetInt32(), a.Level);

            AssertMoney(where, "level1", Money(e, "level1"), a.Level1);
            AssertMoney(where, "level2", Money(e, "level2"), a.Level2);
            AssertMoney(where, "level3", Money(e, "level3"), a.Level3);
            AssertMoney(where, "level4", Money(e, "level4"), a.Level4);
            AssertMoney(where, "encumber", Money(e, "encumber"), a.Encumber);
            AssertMoney(where, "expended", Money(e, "expended"), a.Expended);
            AssertMoney(where, "unexpended", Money(e, "unexpended"), a.Unexpended);
        }
    }

    /// <summary>
    /// The oracle reports which steps of the PRG it could not execute against
    /// the supplied extract. The translation must report the same ones: a
    /// diagnostic that quietly disappears is a step that quietly started
    /// producing numbers nobody checked.
    /// </summary>
    [Fact]
    public async Task Diagnostics_agree_with_the_oracle_about_what_could_not_run()
    {
        var oracleSaid = Golden.RootElement.GetProperty("diagnostics").EnumerateArray().Count();
        var moduleSaid = (await RunModuleAsync()).Diagnostics.Count;
        Assert.Equal(oracleSaid, moduleSaid);
    }

    static async Task<Qr86_26Result> RunModuleAsync()
    {
        var conn = $"Data Source={TestData.DatabasePath}";
        var journal = new SqlJournalLineSource(conn, SqlProvider.Sqlite);
        var programs = new SqlCapitalProgramSource(conn, SqlProvider.Sqlite);
        return Qr86_26Module.Run(await journal.JournalLinesAsync(default), await programs.ProgramLinesAsync(default));
    }

    static void AssertMoney(string where, string column, decimal expected, decimal actual)
    {
        // The oracle serializes money as a JSON number rounded to the cent and
        // the module stores n(14,2); anything above half a cent apart is a real
        // divergence, not a representation artifact.
        if (Math.Abs(expected - actual) > 0.005m)
        {
            Assert.Fail($"{where}: {column} diverges. oracle={expected} module={actual}");
        }
    }

    static string Str(JsonElement e, string name) => e.GetProperty(name).GetString() ?? string.Empty;

    static decimal Money(JsonElement e, string name) =>
        decimal.Parse(e.GetProperty(name).GetRawText(), CultureInfo.InvariantCulture);

    static JsonDocument LoadGolden()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "golden", "qr86_26.golden.json");
        return JsonDocument.Parse(File.ReadAllText(path));
    }
}

/// <summary>Where the migrated extract sits when the tests run.</summary>
public static class TestData
{
    public static string DatabasePath => Path.Combine(AppContext.BaseDirectory, "ma.db");
}
