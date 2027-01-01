namespace FoxPro.Domain.Qr86_26;

/// <summary>
/// One X86_26 journal line, as the module consumes it. Field names follow the
/// PRG's reads (<c>lineamt</c>, <c>incdec</c>, <c>mdnum</c>, <c>actnum</c>,
/// <c>level0</c>, <c>app_grp</c>, <c>mpc</c>, <c>accept</c>) so a reviewer
/// holding the FoxPro source can follow the translation without a mapping
/// table.
/// </summary>
/// <param name="Accept">The accept date, already normalized to ISO yyyy-MM-dd,
/// which is what <c>DTOC(accept,1)</c> plus the PRG's reformat produces.</param>
public sealed record JournalLine(
    decimal LineAmt,
    int IncDec,
    string MdNum,
    string ActNum,
    int Level0,
    string AppGrp,
    string Mpc,
    string Accept);

/// <summary>
/// One QRCAP1 budget line, as the module's no-budget pass consumes it. Only the
/// three columns the PRG reads are modelled.
/// </summary>
/// <param name="MdNum">Null when the source extract carries no MDNUM column.
/// See <see cref="Qr86_26Result.Diagnostics"/>.</param>
public sealed record CapitalProgramLine(string AppGrp, string Mpc, string? MdNum);

/// <summary>
/// A QR86_26A record. Column names and order are the PRG's CREATE TABLE, because
/// this table is a delivered artifact and its shape is the contract:
/// <c>flag c(1), accept c(10), appgrp c(4), mpc c(4), dept c(3), actnum c(8),
/// level n(1,0), ytd_lvl1..4 n(14,2), level1..4 n(14,2)</c>.
/// </summary>
public sealed class Qr86_26aRow
{
    public string Flag { get; set; } = string.Empty;

    public string Accept { get; set; } = string.Empty;

    public string AppGrp { get; set; } = string.Empty;

    public string Mpc { get; set; } = string.Empty;

    public string Dept { get; set; } = string.Empty;

    public string ActNum { get; set; } = string.Empty;

    public int Level { get; set; }

    public decimal YtdLvl1 { get; set; }

    public decimal YtdLvl2 { get; set; }

    public decimal YtdLvl3 { get; set; }

    public decimal YtdLvl4 { get; set; }

    public decimal Level1 { get; set; }

    public decimal Level2 { get; set; }

    public decimal Level3 { get; set; }

    public decimal Level4 { get; set; }
}

/// <summary>
/// A QR86_26B record: <c>flag c(1), no_budget c(1), appgrp c(4), mpc c(4),
/// dept c(3), actnum c(8), level n(1,0), level1..4 n(14,2), encumber n(14,2),
/// expended n(14,2), unexpended n(14,2)</c>.
/// </summary>
public sealed class Qr86_26bRow
{
    public string Flag { get; set; } = string.Empty;

    public string NoBudget { get; set; } = string.Empty;

    public string AppGrp { get; set; } = string.Empty;

    public string Mpc { get; set; } = string.Empty;

    public string Dept { get; set; } = string.Empty;

    public string ActNum { get; set; } = string.Empty;

    public int Level { get; set; }

    public decimal Level1 { get; set; }

    public decimal Level2 { get; set; }

    public decimal Level3 { get; set; }

    public decimal Level4 { get; set; }

    public decimal Encumber { get; set; }

    public decimal Expended { get; set; }

    public decimal Unexpended { get; set; }
}

/// <summary>Both output tables plus the steps of the PRG that could not run.</summary>
/// <param name="Diagnostics">
/// Steps of the PRG that could not execute against the supplied extract, stated
/// rather than silently skipped. An empty list means the module ran end to end.
/// </param>
public sealed record Qr86_26Result(
    IReadOnlyList<Qr86_26aRow> TableA,
    IReadOnlyList<Qr86_26bRow> TableB,
    IReadOnlyList<string> Diagnostics);
