using System.Text.Json.Serialization;
using FoxPro.Domain.Qr86_26;

namespace FoxPro.Api.Contracts;

/// <summary>
/// One QR86_26A row, over the wire.
/// </summary>
/// <remarks>
/// The property names are the PRG's CREATE TABLE column names, verbatim and in
/// declaration order: <c>flag, accept, appgrp, mpc, dept, actnum, level,
/// ytd_lvl1..4, level1..4</c>. This is not a stylistic choice. The Commonwealth
/// already has consumers, spreadsheets and eyes trained on that table; an API
/// that renamed the columns to something tidier would make every one of them
/// wrong, and would make it impossible to diff this output against the file the
/// FoxPro job writes today.
/// </remarks>
public sealed record Qr86_26aDto(
    [property: JsonPropertyName("flag")] string Flag,
    [property: JsonPropertyName("accept")] string Accept,
    [property: JsonPropertyName("appgrp")] string AppGrp,
    [property: JsonPropertyName("mpc")] string Mpc,
    [property: JsonPropertyName("dept")] string Dept,
    [property: JsonPropertyName("actnum")] string ActNum,
    [property: JsonPropertyName("level")] int Level,
    [property: JsonPropertyName("ytd_lvl1")] decimal YtdLvl1,
    [property: JsonPropertyName("ytd_lvl2")] decimal YtdLvl2,
    [property: JsonPropertyName("ytd_lvl3")] decimal YtdLvl3,
    [property: JsonPropertyName("ytd_lvl4")] decimal YtdLvl4,
    [property: JsonPropertyName("level1")] decimal Level1,
    [property: JsonPropertyName("level2")] decimal Level2,
    [property: JsonPropertyName("level3")] decimal Level3,
    [property: JsonPropertyName("level4")] decimal Level4)
{
    public static Qr86_26aDto From(Qr86_26aRow r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new Qr86_26aDto(
            r.Flag, r.Accept, r.AppGrp, r.Mpc, r.Dept, r.ActNum, r.Level,
            r.YtdLvl1, r.YtdLvl2, r.YtdLvl3, r.YtdLvl4,
            r.Level1, r.Level2, r.Level3, r.Level4);
    }
}

/// <summary>
/// One QR86_26B row, over the wire, with the PRG's column names:
/// <c>flag, no_budget, appgrp, mpc, dept, actnum, level, level1..4, encumber,
/// expended, unexpended</c>.
/// </summary>
public sealed record Qr86_26bDto(
    [property: JsonPropertyName("flag")] string Flag,
    [property: JsonPropertyName("no_budget")] string NoBudget,
    [property: JsonPropertyName("appgrp")] string AppGrp,
    [property: JsonPropertyName("mpc")] string Mpc,
    [property: JsonPropertyName("dept")] string Dept,
    [property: JsonPropertyName("actnum")] string ActNum,
    [property: JsonPropertyName("level")] int Level,
    [property: JsonPropertyName("level1")] decimal Level1,
    [property: JsonPropertyName("level2")] decimal Level2,
    [property: JsonPropertyName("level3")] decimal Level3,
    [property: JsonPropertyName("level4")] decimal Level4,
    [property: JsonPropertyName("encumber")] decimal Encumber,
    [property: JsonPropertyName("expended")] decimal Expended,
    [property: JsonPropertyName("unexpended")] decimal Unexpended)
{
    public static Qr86_26bDto From(Qr86_26bRow r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new Qr86_26bDto(
            r.Flag, r.NoBudget, r.AppGrp, r.Mpc, r.Dept, r.ActNum, r.Level,
            r.Level1, r.Level2, r.Level3, r.Level4,
            r.Encumber, r.Expended, r.Unexpended);
    }
}

/// <summary>A page of module output, plus whatever the run could not honestly do.</summary>
public sealed record TableResponse<T>(
    [property: JsonPropertyName("table")] string Table,
    [property: JsonPropertyName("count")] int Count,
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("rows")] IReadOnlyList<T> Rows,
    [property: JsonPropertyName("diagnostics")] IReadOnlyList<string> Diagnostics);

/// <summary>
/// The cap-movement view: QR86_26A restricted to its level-1 rows, which is the
/// application-group total per accept date. Kept in the shape it was first
/// published in, because it is already in use.
/// </summary>
public sealed record CapMovementDto(
    [property: JsonPropertyName("accept_date")] string AcceptDate,
    [property: JsonPropertyName("app_grp")] string? AppGrp,
    [property: JsonPropertyName("level1")] decimal Level1,
    [property: JsonPropertyName("level2")] decimal Level2,
    [property: JsonPropertyName("level3")] decimal Level3,
    [property: JsonPropertyName("level4")] decimal Level4);

/// <summary>The batch run summary: what a scheduled execution produced.</summary>
public sealed record RunSummaryDto(
    [property: JsonPropertyName("module")] string Module,
    [property: JsonPropertyName("started_at")] DateTimeOffset StartedAt,
    [property: JsonPropertyName("duration_ms")] long DurationMs,
    [property: JsonPropertyName("journal_lines_read")] int JournalLinesRead,
    [property: JsonPropertyName("budget_lines_read")] int BudgetLinesRead,
    [property: JsonPropertyName("qr86_26a_rows")] int TableARows,
    [property: JsonPropertyName("qr86_26b_rows")] int TableBRows,
    [property: JsonPropertyName("flagged_rows")] int FlaggedRows,
    [property: JsonPropertyName("no_budget_rows")] int NoBudgetRows,
    [property: JsonPropertyName("diagnostics")] IReadOnlyList<string> Diagnostics);
