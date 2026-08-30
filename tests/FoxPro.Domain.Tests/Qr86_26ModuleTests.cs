using FoxPro.Domain.Qr86_26;
using FoxPro.Domain.Vfp;
using Xunit;

namespace FoxPro.Domain.Tests;

/// <summary>
/// Unit tests over the translated module, on hand-built inputs.
/// </summary>
/// <remarks>
/// The equivalence test proves the module agrees with the original on the
/// Commonwealth's data. These prove the individual rules, one at a time, on
/// inputs chosen to exercise a rule in isolation. Both are needed: equivalence
/// tells you the whole thing is right today, and these tell you which rule
/// broke when it stops being right.
/// </remarks>
public sealed class Qr86_26ModuleTests
{
    static JournalLine Line(
        decimal amount, int level0, string appGrp = "DCAM", string mpc = "MPCA",
        string mdNum = "AAA", string actNum = "", int incDec = 1, string accept = "2025-06-27")
        => new(amount, incDec, mdNum, actNum, level0, appGrp, mpc, accept);

    static Qr86_26Result Run(params JournalLine[] lines) =>
        Qr86_26Module.Run(lines, Array.Empty<CapitalProgramLine>());

    [Fact]
    public void Zero_amount_lines_are_skipped_entirely()
    {
        // SCAN for lineamt<>0: a zero line does not even create a node.
        var result = Run(Line(0m, 1));
        Assert.Empty(result.TableA);
        Assert.Empty(result.TableB);
    }

    [Fact]
    public void Incdec_of_two_negates_the_amount()
    {
        var result = Run(Line(100m, 1, incDec: 2));
        var group = result.TableA.Single(r => r.Level == 1);
        Assert.Equal(-100m, group.Level1);
    }

    [Theory]
    // The invariant the first translation pass got backwards: which level
    // columns each hierarchy node accumulates.
    [InlineData(1, 1, 0, 0, 0)]
    [InlineData(2, 0, 1, 0, 0)]
    [InlineData(3, 0, 0, 1, 0)]
    [InlineData(4, 0, 0, 0, 1)]
    public void Application_group_node_accumulates_every_level(
        int level0, int in1, int in2, int in3, int in4)
    {
        var result = Run(Line(10m, level0));
        var group = result.TableA.Single(r => r.Level == 1);
        Assert.Equal(10m * in1, group.Level1);
        Assert.Equal(10m * in2, group.Level2);
        Assert.Equal(10m * in3, group.Level3);
        Assert.Equal(10m * in4, group.Level4);
    }

    [Fact]
    public void Department_node_accumulates_only_levels_three_and_four()
    {
        var result = Run(Line(10m, 2), Line(20m, 3), Line(40m, 4, actNum: "ACCT0001"));
        var dept = result.TableA.Single(r => r.Level == 3);
        Assert.Equal(0m, dept.Level1);
        Assert.Equal(0m, dept.Level2);
        Assert.Equal(20m, dept.Level3);
        Assert.Equal(40m, dept.Level4);
    }

    [Fact]
    public void Mpc_node_accumulates_levels_two_three_and_four()
    {
        var result = Run(Line(10m, 1), Line(20m, 2), Line(30m, 3));
        var mpc = result.TableA.Single(r => r.Level == 2);
        Assert.Equal(0m, mpc.Level1);
        Assert.Equal(20m, mpc.Level2);
        Assert.Equal(30m, mpc.Level3);
    }

    [Fact]
    public void Department_is_truncated_to_three_characters_and_account_to_eight()
    {
        var result = Run(Line(10m, 4, mdNum: "ABCDEF", actNum: "0123456789"));
        var deepest = result.TableA.Single(r => r.Level == 4);
        Assert.Equal("ABC", deepest.Dept);
        Assert.Equal("01234567", deepest.ActNum);
    }

    [Fact]
    public void Ytd_accumulates_forward_in_time_within_a_node()
    {
        // Three dates, one node. Each row's YTD is the running total to that
        // date, so the last date carries the sum of all three.
        var result = Run(
            Line(10m, 1, accept: "2025-06-01"),
            Line(20m, 1, accept: "2025-06-02"),
            Line(30m, 1, accept: "2025-06-03"));

        var byDate = result.TableA.Where(r => r.Level == 1)
            .ToDictionary(r => r.Accept, r => r.YtdLvl1);

        Assert.Equal(10m, byDate["2025-06-01"]);
        Assert.Equal(30m, byDate["2025-06-02"]);
        Assert.Equal(60m, byDate["2025-06-03"]);
    }

    [Fact]
    public void Ytd_does_not_leak_across_application_groups()
    {
        var result = Run(
            Line(10m, 1, appGrp: "DCAM", accept: "2025-06-01"),
            Line(99m, 1, appGrp: "EOEA", accept: "2025-06-01"));

        var dcam = result.TableA.Single(r => r.Level == 1 && r.AppGrp == "DCAM");
        Assert.Equal(10m, dcam.YtdLvl1);
    }

    [Fact]
    public void Level_one_row_is_flagged_when_the_hierarchy_does_not_balance()
    {
        // A level-1 line with no matching level-2 line: ytd_lvl1 <> ytd_lvl2,
        // which is exactly the imbalance the PRG's flag exists to surface.
        var result = Run(Line(10m, 1));
        Assert.Equal("X", result.TableA.Single(r => r.Level == 1).Flag);
    }

    [Fact]
    public void Level_one_row_is_not_flagged_when_the_hierarchy_balances()
    {
        var result = Run(Line(10m, 1), Line(10m, 2));
        Assert.Equal(string.Empty, result.TableA.Single(r => r.Level == 1).Flag);
    }

    [Fact]
    public void Budget_lines_with_no_movement_produce_no_budget_placeholders()
    {
        var result = Qr86_26Module.Run(
            new[] { Line(10m, 1) },
            new[] { new CapitalProgramLine("NEWG", "NEWM", null) });

        var placeholders = result.TableB.Where(r => r.NoBudget == "X").ToList();
        Assert.Contains(placeholders, r => r.Level == 1 && r.AppGrp == "NEWG");
        Assert.Contains(placeholders, r => r.Level == 2 && r.AppGrp == "NEWG" && r.Mpc == "NEWM");
    }

    [Fact]
    public void Budget_lines_that_already_have_movement_add_nothing()
    {
        var result = Qr86_26Module.Run(
            new[] { Line(10m, 1) },
            new[] { new CapitalProgramLine("DCAM", "MPCA", null) });

        Assert.DoesNotContain(result.TableB, r => r.NoBudget == "X");
    }

    /// <summary>
    /// The missing QRCAP1.MDNUM column must produce a stated diagnostic, not a
    /// silent skip and not an invented department number.
    /// </summary>
    [Fact]
    public void A_budget_source_without_mdnum_reports_the_skipped_pass_once()
    {
        var result = Qr86_26Module.Run(
            new[] { Line(10m, 1) },
            new[]
            {
                new CapitalProgramLine("NEWG", "NEWM", null),
                new CapitalProgramLine("OTHG", "OTHM", null),
            });

        Assert.Single(result.Diagnostics);
        Assert.Contains("MDNUM", result.Diagnostics[0], StringComparison.Ordinal);
        Assert.DoesNotContain(result.TableB, r => r.Level == 3 && r.NoBudget == "X");
    }

    [Fact]
    public void A_budget_source_with_mdnum_runs_the_level_three_pass_and_says_nothing()
    {
        var result = Qr86_26Module.Run(
            new[] { Line(10m, 1) },
            new[] { new CapitalProgramLine("NEWG", "NEWM", "XYZ") });

        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.TableB, r => r.Level == 3 && r.Dept == "XYZ" && r.NoBudget == "X");
    }

    [Fact]
    public void Unexpended_is_the_rows_own_level_column_less_expended()
    {
        var result = Run(Line(10m, 1));
        var group = result.TableB.Single(r => r.Level == 1);
        Assert.Equal(group.Level1 - group.Expended, group.Unexpended);
    }
}

/// <summary>The VFP value semantics the translation leans on.</summary>
public sealed class VfpValueTests
{
    [Theory]
    [InlineData(null, 3, "")]
    [InlineData("", 3, "")]
    [InlineData("AB", 3, "AB")]
    [InlineData("ABCD", 3, "ABC")]
    public void Left_truncates_and_treats_null_as_blank(string? input, int n, string expected) =>
        Assert.Equal(expected, VfpValue.Left(input, n));

    [Fact]
    public void Money_quantizes_to_the_cent_away_from_zero() =>
        Assert.Equal(1.24m, VfpValue.Money(1.235m));

    [Fact]
    public void Key_does_not_let_different_field_splits_collide() =>
        Assert.NotEqual(VfpValue.Key("AB", "C"), VfpValue.Key("A", "BC"));

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("A", true)]
    public void NotEmpty_reads_a_blank_character_field_as_empty(string? input, bool expected) =>
        Assert.Equal(expected, VfpValue.NotEmpty(input));
}

/// <summary>The two VFP table behaviors the module depends on.</summary>
public sealed class VfpTableTests
{
    sealed record Row(string Key, int Ordinal);

    [Fact]
    public void Seek_positions_on_the_first_record_carrying_a_key()
    {
        var t = new VfpTable<Row>(r => r.Key);
        t.Append(new Row("A", 1));
        t.Append(new Row("A", 2));

        Assert.Equal(1, t.Seek("A")!.Ordinal);
    }

    [Fact]
    public void Append_always_adds_a_physical_record_even_on_a_duplicate_key()
    {
        var t = new VfpTable<Row>(r => r.Key);
        t.Append(new Row("A", 1));
        t.Append(new Row("A", 2));

        Assert.Equal(2, t.Records.Count);
    }

    [Fact]
    public void Locate_scans_physical_order_and_takes_the_first_match()
    {
        var t = new VfpTable<Row>(r => r.Key);
        t.Append(new Row("A", 1));
        t.Append(new Row("B", 2));

        Assert.Equal(2, t.Locate(r => r.Ordinal > 1)!.Ordinal);
        Assert.Null(t.Locate(r => r.Ordinal > 99));
    }
}
