using System.Diagnostics;
using FoxPro.Api.Contracts;
using FoxPro.Api.Infrastructure;
using FoxPro.Domain.Qr86_26;
using FoxPro.Ports;

namespace FoxPro.Api.Endpoints;

/// <summary>
/// The QR86_26 surface: the two tables the PRG writes, the batch run, and the
/// cap-movement view.
/// </summary>
/// <remarks>
/// Every handler here is the same three lines in a different order: pull rows
/// through a port, call the pure domain, project to the contract DTO. There is
/// no business logic in this file and there must never be, because a rule that
/// lands here is a rule the equivalence harness cannot see.
/// </remarks>
public static class Qr86_26Endpoints
{
    const string Tag = "QR86_26 (migrated)";

    public static void Map(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/api/qr86_26/table-a", async (
                string? appgrp, string? date, string? level, string? limit, HttpContext ctx,
                IJournalLineSource journal, ICapitalProgramSource programs, CancellationToken cancellationToken) =>
            {
                if (RequestChecks.Refuse(
                        ctx,
                        RequestChecks.IsoDate("date", date),
                        RequestChecks.WholeNumber("level", level, 1, 4, out var depth),
                        RequestChecks.WholeNumber("limit", limit, 1, MaxLimit, out var most)) is { } refusal)
                {
                    return refusal;
                }

                var result = Qr86_26Module.Run(
                    await journal.JournalLinesAsync(cancellationToken).ConfigureAwait(false),
                    await programs.ProgramLinesAsync(cancellationToken).ConfigureAwait(false));
                IEnumerable<Qr86_26aRow> rows = result.TableA;

                if (!string.IsNullOrWhiteSpace(appgrp))
                {
                    rows = rows.Where(r => string.Equals(r.AppGrp, appgrp, StringComparison.OrdinalIgnoreCase));
                }

                if (!string.IsNullOrWhiteSpace(date))
                {
                    rows = rows.Where(r => r.Accept == date);
                }

                if (depth is not null)
                {
                    rows = rows.Where(r => r.Level == depth);
                }

                var all = rows.ToList();
                var page = all.Take(most ?? DefaultLimit).Select(Qr86_26aDto.From).ToList();
                return Results.Ok(new TableResponse<Qr86_26aDto>(
                    "qr86_26a", page.Count, all.Count, page, result.Diagnostics));
            })
            .WithTags(Tag)
            .WithName("Qr86_26TableA")
            // Declared so the document carries the real response model, not an
            // opaque 200. A generated client is only as good as this line.
            .Produces<TableResponse<Qr86_26aDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest, "application/problem+json")
            .Document(op => op
                .Describe(
                    "QR86_26A: cap movement by accept date, rolled up the four-level hierarchy",
                    "The first of the two tables QR86_26.PRG writes. The FoxPro module scans X86_26 "
                    + "journal lines, negates INCDEC=2 amounts, and accumulates each line into four "
                    + "hierarchy nodes for its accept date: account, department, MPC and application "
                    + "group. It then computes a running year-to-date figure per node and flags rows "
                    + "where the hierarchy does not balance.\n\n"
                    + "The response rows carry the PRG's own column names in its own order: "
                    + "flag, accept, appgrp, mpc, dept, actnum, level, ytd_lvl1..ytd_lvl4, level1..level4. "
                    + "Row order is the order the module appends them and has not been compared with "
                    + "the order FoxPro writes.")
                .Example("appgrp", "DCAM", "Application group, e.g. DCAM, EOEA. Omit for all groups.")
                .Example("date", "2025-06-27", "Accept date as yyyy-MM-dd. Omit for all dates.")
                .Example("level", 1, "Hierarchy depth: 1 application group, 2 MPC, 3 department, 4 account.")
                .Example("limit", 5, "Maximum rows returned. 1 to 5000, default 500.")
                .Response("200", "qr86_26.table-a.200", "QR86_26A rows, plus the total before paging and any run diagnostics.")
                .WithProblemResponses(StatusCodes.Status400BadRequest));

        app.MapGet("/api/qr86_26/table-b", async (
                string? appgrp, string? level, string? no_budget, string? limit, HttpContext ctx,
                IJournalLineSource journal, ICapitalProgramSource programs, CancellationToken cancellationToken) =>
            {
                if (RequestChecks.Refuse(
                        ctx,
                        RequestChecks.WholeNumber("level", level, 1, 4, out var depth),
                        RequestChecks.OneOf("no_budget", no_budget, "X"),
                        RequestChecks.WholeNumber("limit", limit, 1, MaxLimit, out var most)) is { } refusal)
                {
                    return refusal;
                }

                var result = Qr86_26Module.Run(
                    await journal.JournalLinesAsync(cancellationToken).ConfigureAwait(false),
                    await programs.ProgramLinesAsync(cancellationToken).ConfigureAwait(false));
                IEnumerable<Qr86_26bRow> rows = result.TableB;

                if (!string.IsNullOrWhiteSpace(appgrp))
                {
                    rows = rows.Where(r => string.Equals(r.AppGrp, appgrp, StringComparison.OrdinalIgnoreCase));
                }

                if (depth is not null)
                {
                    rows = rows.Where(r => r.Level == depth);
                }

                if (!string.IsNullOrWhiteSpace(no_budget))
                {
                    rows = rows.Where(r => string.Equals(r.NoBudget, no_budget.Trim(), StringComparison.OrdinalIgnoreCase));
                }

                var all = rows.ToList();
                var page = all.Take(most ?? DefaultLimit).Select(Qr86_26bDto.From).ToList();
                return Results.Ok(new TableResponse<Qr86_26bDto>(
                    "qr86_26b", page.Count, all.Count, page, result.Diagnostics));
            })
            .WithTags(Tag)
            .WithName("Qr86_26TableB")
            .Produces<TableResponse<Qr86_26bDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest, "application/problem+json")
            .Document(op => op
                .Describe(
                    "QR86_26B: the same rollup without the date dimension, plus the no-budget marks",
                    "The second table QR86_26.PRG writes. Same four-node rollup as QR86_26A but keyed "
                    + "on appgrp+mpc+dept+actnum with no accept date, so each row is a period total. "
                    + "The module then walks QRCAP1 and appends a NO_BUDGET='X' placeholder for every "
                    + "budget line that has no movement row at levels 1, 2 and 3, and sets UNEXPENDED "
                    + "to the row's own level column less EXPENDED.\n\n"
                    + "Response columns are the PRG's: flag, no_budget, appgrp, mpc, dept, actnum, level, "
                    + "level1..level4, encumber, expended, unexpended. ENCUMBER and EXPENDED are declared "
                    + "by the module and never assigned by it, so they are zero here and in Edgent's "
                    + "transcription of the PRG, which is what this table is compared with.")
                .Example("appgrp", "DCAM", "Application group, e.g. DCAM, EOEA. Omit for all groups.")
                .Example("level", 1, "Hierarchy depth: 1 application group, 2 MPC, 3 department, 4 account.")
                .Example("no_budget", "X", "Pass X to see only the placeholder rows added from QRCAP1.")
                .Example("limit", 5, "Maximum rows returned. 1 to 5000, default 500.")
                .Response("200", "qr86_26.table-b.200", "QR86_26B rows, plus the total before paging and any run diagnostics.")
                .WithProblemResponses(StatusCodes.Status400BadRequest));

        app.MapPost("/api/qr86_26/run", RunAsync)
            .WithTags(Tag)
            .WithName("Qr86_26Run")
            .Produces<RunSummaryDto>(StatusCodes.Status200OK)
            .Document(op => op
                .Describe(
                    "Execute QR86_26 as a batch job and return the run summary",
                    "The RFQ requires each module to run both on demand and unattended. This is the "
                    + "unattended entry point: it performs the same full execution the FoxPro job "
                    + "performs and returns counts and timings rather than rows, which is what a "
                    + "scheduler needs to log and alert on. The rows themselves stay available at "
                    + "/api/qr86_26/table-a and /api/qr86_26/table-b.\n\n"
                    + "The same execution is available with no HTTP server at all: "
                    + "`dotnet FoxPro.Api.dll --run QR86_26 --out ./out` writes qr86_26a.csv and "
                    + "qr86_26b.csv and exits, for a cron or SQL Agent schedule.")
                .Response("200", "qr86_26.run.200", "Run summary: counts, duration and any diagnostics."));

        app.MapGet("/api/qr86_26/cap-movement", async (
                string? appgrp, string? date, string? limit, HttpContext ctx,
                IJournalLineSource journal, ICapitalProgramSource programs, CancellationToken cancellationToken) =>
            {
                if (RequestChecks.Refuse(
                        ctx,
                        RequestChecks.IsoDate("date", date),
                        RequestChecks.WholeNumber("limit", limit, 1, MaxLimit, out var most)) is { } refusal)
                {
                    return refusal;
                }

                var result = Qr86_26Module.Run(
                    await journal.JournalLinesAsync(cancellationToken).ConfigureAwait(false),
                    await programs.ProgramLinesAsync(cancellationToken).ConfigureAwait(false));
                var rows = result.TableA
                    .Where(r => r.Mpc.Length == 0 && r.Dept.Length == 0 && r.ActNum.Length == 0)
                    .Where(r => string.IsNullOrWhiteSpace(appgrp)
                        || string.Equals(r.AppGrp, appgrp, StringComparison.OrdinalIgnoreCase))
                    .Where(r => string.IsNullOrWhiteSpace(date) || r.Accept == date)
                    .OrderBy(r => r.Accept, StringComparer.Ordinal)
                    .ThenBy(r => r.AppGrp, StringComparer.Ordinal)
                    .Take(most ?? DefaultLimit)
                    .Select(r => new CapMovementDto(
                        r.Accept, r.AppGrp.Length == 0 ? null : r.AppGrp,
                        r.Level1, r.Level2, r.Level3, r.Level4))
                    .ToList();

                return Results.Ok(new ListResponse<CapMovementDto>(rows.Count, rows));
            })
            .WithTags(Tag)
            .WithName("Qr86_26CapMovement")
            .Produces<ListResponse<CapMovementDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest, "application/problem+json")
            .Document(op => op
                .Describe(
                    "Cap movement by day: QR86_26A restricted to its application-group rows",
                    "A convenience view over QR86_26A: the level-1 rows, sorted by accept date then "
                    + "application group. This is the question the module's title asks, 'look at cap "
                    + "movement by day for FY26', with the deeper hierarchy nodes filtered out.\n\n"
                    + "The column names here are this API's own, not the PRG's. "
                    + "For the delivered table's exact contract use "
                    + "/api/qr86_26/table-a.")
                .Example("appgrp", "DCAM", "Application group, e.g. DCAM, EOEA. Omit for all groups.")
                .Example("date", "2025-06-27", "Accept date as yyyy-MM-dd. Omit for all dates.")
                .Example("limit", 5, "Maximum rows returned. 1 to 5000, default 500.")
                .Response("200", "qr86_26.cap-movement.200", "Application-group totals per accept date.")
                .WithProblemResponses(StatusCodes.Status400BadRequest));
    }

    /// <summary>
    /// Run the module and summarize it. Published twice, as POST here and as GET
    /// on the inventory's run link. The run reads two tables and stores nothing,
    /// so GET is safe and both verbs give the same answer.
    /// </summary>
    internal static async Task<IResult> RunAsync(
        IJournalLineSource journal, ICapitalProgramSource programs, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var clock = Stopwatch.StartNew();
        var lines = await journal.JournalLinesAsync(cancellationToken).ConfigureAwait(false);
        var budget = await programs.ProgramLinesAsync(cancellationToken).ConfigureAwait(false);
        var result = Qr86_26Module.Run(lines, budget);
        clock.Stop();

        return Results.Ok(new RunSummaryDto(
            Module: "QR86_26",
            StartedAt: started,
            DurationMs: clock.ElapsedMilliseconds,
            JournalLinesRead: lines.Count,
            BudgetLinesRead: budget.Count,
            TableARows: result.TableA.Count,
            TableBRows: result.TableB.Count,
            FlaggedRows: result.TableA.Count(r => r.Flag == "X") + result.TableB.Count(r => r.Flag == "X"),
            NoBudgetRows: result.TableB.Count(r => r.NoBudget == "X"),
            Diagnostics: result.Diagnostics));
    }

    // Every list response is bounded. An unbounded read against a full journal
    // is a way to take the service down by accident.
    const int DefaultLimit = 500;
    const int MaxLimit = 5000;
}
