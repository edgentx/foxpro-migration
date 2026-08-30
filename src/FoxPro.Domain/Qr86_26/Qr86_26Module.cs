using FoxPro.Domain.Vfp;

namespace FoxPro.Domain.Qr86_26;

/// <summary>
/// QR86_26: cap movement by day for FY26, translated from QR86_26.PRG.
/// </summary>
/// <remarks>
/// <para>
/// Pure domain. No database, no HTTP, no configuration, no clock. It takes the
/// journal lines and the budget lines it needs and returns the two tables the
/// PRG writes. Everything about where those rows came from lives behind the
/// ports in FoxPro.Ports, which is what makes this method testable against the
/// VFP oracle without a server of any kind.
/// </para>
/// <para>
/// The structure follows the PRG section by section on purpose. Reviewers on
/// the Commonwealth's side will be reading the original next to this, and a
/// tidier factoring that no longer lines up with the source is worth less than
/// one that does.
/// </para>
/// <para>
/// The level sets are the invariant worth guarding: an account node accumulates
/// {4}, a department node {3,4}, an MPC node {2,3,4}, an application-group node
/// {1,2,3,4}. The first translation pass had these inverted and the equivalence
/// harness caught it before anything shipped, which is the argument for keeping
/// the harness in CI rather than treating it as a one-time exercise.
/// </para>
/// </remarks>
public static class Qr86_26Module
{
    /// <summary>Run the module.</summary>
    /// <param name="journal">X86_26 journal lines.</param>
    /// <param name="capitalProgram">
    /// QRCAP1 budget lines, driving the no-budget pass. Pass an empty sequence
    /// to run the movement half alone.
    /// </param>
    public static Qr86_26Result Run(
        IEnumerable<JournalLine> journal,
        IEnumerable<CapitalProgramLine> capitalProgram)
    {
        ArgumentNullException.ThrowIfNull(journal);
        ArgumentNullException.ThrowIfNull(capitalProgram);

        var diagnostics = new List<string>();

        // create table qr86_26a FREE (...) / index on accept+appgrp+mpc+dept+actnum
        var a = new VfpTable<Qr86_26aRow>(r => VfpValue.Key(r.Accept, r.AppGrp, r.Mpc, r.Dept, r.ActNum));

        // create table qr86_26b FREE (...) / index on appgrp+mpc+dept+actnum
        var b = new VfpTable<Qr86_26bRow>(r => VfpValue.Key(r.AppGrp, r.Mpc, r.Dept, r.ActNum));

        // select e / use x86_26 / SCAN for lineamt<>0
        foreach (var e in journal)
        {
            if (e.LineAmt == 0m)
            {
                continue;
            }

            // XACCEPT: the PRG reformats DTOC(accept,1) into yyyy-MM-dd when the
            // column is a date, and takes LEFT(accept,10) when it is character.
            // Both land on the same ISO string, which is what the adapters hand
            // over, so the branch collapses here.
            var xdate = VfpValue.Left(e.Accept, 10);
            var xamt = e.IncDec == 2 ? -e.LineAmt : e.LineAmt;
            var xmd = VfpValue.Left(e.MdNum, 3);
            var xact = VfpValue.Left(e.ActNum, 8);
            var xlevel = e.Level0;
            var grp = e.AppGrp ?? string.Empty;
            var mpc = e.Mpc ?? string.Empty;

            // ---- table A: the four hierarchy nodes, deepest first -----------
            var ra = SeekOrAppendA(a, xdate, grp, mpc, xmd, xact);
            ra.Level4 += xlevel == 4 ? xamt : 0m;

            ra = SeekOrAppendA(a, xdate, grp, mpc, xmd, string.Empty);
            ra.Level3 += xlevel == 3 ? xamt : 0m;
            ra.Level4 += xlevel == 4 ? xamt : 0m;

            ra = SeekOrAppendA(a, xdate, grp, mpc, string.Empty, string.Empty);
            ra.Level2 += xlevel == 2 ? xamt : 0m;
            ra.Level3 += xlevel == 3 ? xamt : 0m;
            ra.Level4 += xlevel == 4 ? xamt : 0m;

            ra = SeekOrAppendA(a, xdate, grp, string.Empty, string.Empty, string.Empty);
            ra.Level1 += xlevel == 1 ? xamt : 0m;
            ra.Level2 += xlevel == 2 ? xamt : 0m;
            ra.Level3 += xlevel == 3 ? xamt : 0m;
            ra.Level4 += xlevel == 4 ? xamt : 0m;

            // ---- table B: the same four nodes, no accept dimension ----------
            var rb = SeekOrAppendB(b, grp, mpc, xmd, xact);
            rb.Level4 += xlevel == 4 ? xamt : 0m;

            rb = SeekOrAppendB(b, grp, mpc, xmd, string.Empty);
            rb.Level3 += xlevel == 3 ? xamt : 0m;
            rb.Level4 += xlevel == 4 ? xamt : 0m;

            rb = SeekOrAppendB(b, grp, mpc, string.Empty, string.Empty);
            rb.Level2 += xlevel == 2 ? xamt : 0m;
            rb.Level3 += xlevel == 3 ? xamt : 0m;
            rb.Level4 += xlevel == 4 ? xamt : 0m;

            rb = SeekOrAppendB(b, grp, string.Empty, string.Empty, string.Empty);
            rb.Level1 += xlevel == 1 ? xamt : 0m;
            rb.Level2 += xlevel == 2 ? xamt : 0m;
            rb.Level3 += xlevel == 3 ? xamt : 0m;
            rb.Level4 += xlevel == 4 ? xamt : 0m;
        }

        // n(14,2) is the storage, and the flag rules below test these columns
        // for INEQUALITY. Quantize where VFP would have.
        foreach (var r in a.Records)
        {
            r.Level1 = VfpValue.Money(r.Level1);
            r.Level2 = VfpValue.Money(r.Level2);
            r.Level3 = VfpValue.Money(r.Level3);
            r.Level4 = VfpValue.Money(r.Level4);
        }

        foreach (var r in b.Records)
        {
            r.Level1 = VfpValue.Money(r.Level1);
            r.Level2 = VfpValue.Money(r.Level2);
            r.Level3 = VfpValue.Money(r.Level3);
            r.Level4 = VfpValue.Money(r.Level4);
        }

        // select a
        // replace level with 1 for not empty(appgrp) ... 4 for not empty(actnum)
        // Four sequential passes, so the deepest populated key field wins.
        foreach (var r in a.Records)
        {
            r.Level = DepthOf(r.AppGrp, r.Mpc, r.Dept, r.ActNum);
        }

        RollYearToDate(a.Records);

        // replace flag with 'X' for level=1 and ytd_lvl1<>ytd_lvl2
        foreach (var r in a.Records)
        {
            if (r.Level == 1 && r.YtdLvl1 != r.YtdLvl2)
            {
                r.Flag = "X";
            }
        }

        // replace flag with 'X' for level=2 and (ytd_lvl2<>ytd_lvl3 and ytd_lvl3<>0)
        foreach (var r in a.Records)
        {
            if (r.Level == 2 && r.YtdLvl2 != r.YtdLvl3 && r.YtdLvl3 != 0m)
            {
                r.Flag = "X";
            }
        }

        // select b: the same level assignment, then B's flags off the plain
        // level columns rather than the YTD ones.
        foreach (var r in b.Records)
        {
            r.Level = DepthOf(r.AppGrp, r.Mpc, r.Dept, r.ActNum);
        }

        foreach (var r in b.Records)
        {
            if (r.Level == 1 && r.Level1 != r.Level2)
            {
                r.Flag = "X";
            }
        }

        foreach (var r in b.Records)
        {
            if (r.Level == 2 && r.Level2 != r.Level3 && r.Level3 != 0m)
            {
                r.Flag = "X";
            }
        }

        // select c / use qrcap1 / SCAN: every budget line that has no movement
        // record at levels 1, 2 and 3 gets a NO_BUDGET placeholder row.
        MarkLinesWithoutBudget(b, capitalProgram, diagnostics);

        // select b / replace unexpended with level<N>-expended for level=<N>.
        // EXPENDED and ENCUMBER are declared by the PRG and never assigned by
        // it, so they are zero and UNEXPENDED equals the row's own level column.
        // That is the module's behavior, not a gap in the translation.
        foreach (var r in b.Records)
        {
            var own = r.Level switch
            {
                1 => r.Level1,
                2 => r.Level2,
                3 => r.Level3,
                4 => r.Level4,
                _ => (decimal?)null,
            };

            if (own is not null)
            {
                r.Unexpended = VfpValue.Money(own.Value - r.Expended);
            }
        }

        return new Qr86_26Result(a.Records, b.Records, diagnostics);
    }

    /// <summary>
    /// The YTD SCAN. Every record contributes its own level1..4 to the
    /// ytd_lvl1..4 of each record sharing its (appgrp, mpc, dept, actnum) whose
    /// accept date is on or after its own, itself included. The PRG reads
    /// XLVL1..4 into locals before the REPLACE and never writes level1..4 in
    /// this pass, so there is no feedback and the result does not depend on
    /// record order. Grouping first turns the original's quadratic REPLACE FOR
    /// into a pass per group; the arithmetic is identical.
    /// </summary>
    static void RollYearToDate(IReadOnlyList<Qr86_26aRow> records)
    {
        var groups = new Dictionary<string, List<Qr86_26aRow>>(StringComparer.Ordinal);
        foreach (var r in records)
        {
            var k = VfpValue.Key(r.AppGrp, r.Mpc, r.Dept, r.ActNum);
            if (!groups.TryGetValue(k, out var bucket))
            {
                groups[k] = bucket = new List<Qr86_26aRow>();
            }

            bucket.Add(r);
        }

        foreach (var bucket in groups.Values)
        {
            foreach (var r in bucket)
            {
                foreach (var s in bucket)
                {
                    // The accept column is ISO yyyy-MM-dd, so an ordinal string
                    // compare is a date compare.
                    if (string.CompareOrdinal(s.Accept, r.Accept) >= 0)
                    {
                        s.YtdLvl1 += r.Level1;
                        s.YtdLvl2 += r.Level2;
                        s.YtdLvl3 += r.Level3;
                        s.YtdLvl4 += r.Level4;
                    }
                }
            }
        }

        foreach (var r in records)
        {
            r.YtdLvl1 = VfpValue.Money(r.YtdLvl1);
            r.YtdLvl2 = VfpValue.Money(r.YtdLvl2);
            r.YtdLvl3 = VfpValue.Money(r.YtdLvl3);
            r.YtdLvl4 = VfpValue.Money(r.YtdLvl4);
        }
    }

    /// <summary>
    /// The QRCAP1 pass. Note the PRG uses LOCATE FOR, a linear scan over
    /// physical record order, not the index, and that the appended rows carry
    /// their LEVEL explicitly.
    /// </summary>
    static void MarkLinesWithoutBudget(
        VfpTable<Qr86_26bRow> b,
        IEnumerable<CapitalProgramLine> capitalProgram,
        List<string> diagnostics)
    {
        var reportedMissingMdNum = false;

        foreach (var c in capitalProgram)
        {
            var grp = c.AppGrp ?? string.Empty;
            var mpc = c.Mpc ?? string.Empty;

            if (b.Locate(r => r.Level == 1 && string.Equals(r.AppGrp, grp, StringComparison.Ordinal)) is null)
            {
                b.Append(new Qr86_26bRow { Level = 1, AppGrp = grp, NoBudget = "X" });
            }

            if (b.Locate(r => r.Level == 2
                    && string.Equals(r.AppGrp, grp, StringComparison.Ordinal)
                    && string.Equals(r.Mpc, mpc, StringComparison.Ordinal)) is null)
            {
                b.Append(new Qr86_26bRow { Level = 2, AppGrp = grp, Mpc = mpc, NoBudget = "X" });
            }

            // The PRG's third pass reads c.mdnum. QRCAP1 as extracted for this
            // engagement has no MDNUM column, so in VFP this line would raise
            // "Variable MDNUM is not found". The pass is implemented; when the
            // source cannot supply the column it is skipped and SAID, because a
            // fabricated department number would be worse than a missing row.
            if (c.MdNum is null)
            {
                if (!reportedMissingMdNum)
                {
                    diagnostics.Add(
                        "QRCAP1 supplied no MDNUM column, so the level-3 no-budget pass "
                        + "(LOCATE FOR level=3 ... AND dept=c.mdnum) did not run. Supply MDNUM "
                        + "and the pass executes with no code change.");
                    reportedMissingMdNum = true;
                }

                continue;
            }

            var dept = VfpValue.Left(c.MdNum, 3);
            if (b.Locate(r => r.Level == 3
                    && string.Equals(r.AppGrp, grp, StringComparison.Ordinal)
                    && string.Equals(r.Mpc, mpc, StringComparison.Ordinal)
                    && string.Equals(r.Dept, dept, StringComparison.Ordinal)) is null)
            {
                b.Append(new Qr86_26bRow
                {
                    Level = 3, AppGrp = grp, Mpc = mpc, Dept = dept, NoBudget = "X",
                });
            }
        }
    }

    /// <summary>
    /// The PRG's four sequential LEVEL replaces, collapsed: the deepest
    /// populated key field wins, and a row with no application group stays 0.
    /// </summary>
    static int DepthOf(string appGrp, string mpc, string dept, string actNum)
    {
        var level = 0;
        if (VfpValue.NotEmpty(appGrp))
        {
            level = 1;
        }

        if (VfpValue.NotEmpty(mpc))
        {
            level = 2;
        }

        if (VfpValue.NotEmpty(dept))
        {
            level = 3;
        }

        if (VfpValue.NotEmpty(actNum))
        {
            level = 4;
        }

        return level;
    }

    static Qr86_26aRow SeekOrAppendA(
        VfpTable<Qr86_26aRow> a, string accept, string grp, string mpc, string dept, string act)
    {
        var found = a.Seek(VfpValue.Key(accept, grp, mpc, dept, act));
        if (found is not null)
        {
            return found;
        }

        return a.Append(new Qr86_26aRow
        {
            Accept = accept, AppGrp = grp, Mpc = mpc, Dept = dept, ActNum = act,
        });
    }

    static Qr86_26bRow SeekOrAppendB(
        VfpTable<Qr86_26bRow> b, string grp, string mpc, string dept, string act)
    {
        var found = b.Seek(VfpValue.Key(grp, mpc, dept, act));
        if (found is not null)
        {
            return found;
        }

        return b.Append(new Qr86_26bRow { AppGrp = grp, Mpc = mpc, Dept = dept, ActNum = act });
    }
}
