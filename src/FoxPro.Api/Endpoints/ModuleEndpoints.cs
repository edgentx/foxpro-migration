using FoxPro.Api.Contracts;
using FoxPro.Api.Infrastructure;
using FoxPro.Domain.Modules;
using FoxPro.Ports;

namespace FoxPro.Api.Endpoints;

/// <summary>
/// The inventory surface, and one published endpoint per module in it.
/// </summary>
/// <remarks>
/// <para>
/// The RFQ names 199 modules. One .prg was supplied. This file is how both of
/// those facts are true in the same Swagger document: every module gets a real,
/// callable endpoint, and each one answers with what is actually known about it.
/// QR86_26 runs. The other 198 return 501 with an RFC 7807 document naming the
/// missing artifact.
/// </para>
/// <para>
/// The alternative, publishing 198 endpoints that return invented numbers, would
/// demo better and be indefensible. A migration is judged on whether the new
/// system agrees with the old one, and there is nothing to agree with until the
/// source arrives.
/// </para>
/// </remarks>
public static class ModuleEndpoints
{
    const string InventoryTag = "Module inventory";

    public static void Map(WebApplication app, IModuleInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(inventory);

        MapInventory(app);
        MapPerModule(app, inventory);
    }

    static void MapInventory(WebApplication app)
    {
        app.MapGet("/api/modules", (string? status, string? name, string? q, HttpContext ctx, IModuleInventory inv) =>
            {
                if (RequestChecks.Refuse(ctx, RequestChecks.OneOf("status", status, "migrated", "awaiting-source")) is { } refusal)
                {
                    return refusal;
                }

                IEnumerable<ModuleDescriptor> modules = inv.All();

                if (!string.IsNullOrWhiteSpace(status))
                {
                    var want = status.Trim().Equals("migrated", StringComparison.OrdinalIgnoreCase)
                        ? ModuleStatus.Migrated
                        : ModuleStatus.AwaitingSource;
                    modules = modules.Where(m => m.Status == want);
                }

                if (!string.IsNullOrWhiteSpace(name))
                {
                    modules = modules.Where(m => m.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
                }

                if (!string.IsNullOrWhiteSpace(q))
                {
                    modules = modules.Where(m => m.PrgName.Contains(q, StringComparison.OrdinalIgnoreCase));
                }

                var all = inv.All();
                var rows = modules.Select(ModuleDto.From).ToList();
                return Results.Ok(new ModuleInventoryDto(
                    Total: all.Count,
                    Migrated: all.Count(m => m.Status == ModuleStatus.Migrated),
                    AwaitingSource: all.Count(m => m.Status == ModuleStatus.AwaitingSource),
                    Count: rows.Count,
                    Modules: rows));
            })
            .WithTags(InventoryTag)
            .WithName("ModuleInventory")
            .Produces<ModuleInventoryDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest, "application/problem+json")
            .Document(op => op
                .Describe(
                    "The Commonwealth's 199-module inventory, with each module's true state",
                    "Every module named in the RFQ's inventory spreadsheet, and for each one an honest "
                    + "status.\n\n"
                    + "`migrated` means the FoxPro source was supplied, translated into this solution, "
                    + "and its output is proven on every build against an oracle transcribed from that "
                    + "source. That set has exactly one member today, QR86_26, because exactly one .prg "
                    + "was attached to the RFQ.\n\n"
                    + "`awaiting-source` means the module is named in the inventory and its source has "
                    + "not been supplied. No logic is implemented for it and none is guessed at. Its "
                    + "endpoint exists, is callable, and answers 501 naming what is missing.\n\n"
                    + "The example below shows one of each, side by side, which is the honest picture "
                    + "of where this migration stands.")
                .Example("status", "migrated", "Filter by state: migrated or awaiting-source.")
                .Example("name", "Capital Queries", "Filter by the inventory's functional grouping.")
                .Example("q", "QR86", "Substring match on the FoxPro program name.")
                .Response("200", "modules.200", "The inventory, with totals by state.")
                .WithProblemResponses(StatusCodes.Status400BadRequest));

        app.MapGet("/api/modules/{prgName}", (string prgName, HttpContext ctx, IModuleInventory inv) =>
            {
                var module = inv.Find(prgName);
                return module is null
                    ? Problems.ModuleNotFound(ctx, prgName)
                    : Results.Ok(ModuleDto.From(module));
            })
            .WithTags(InventoryTag)
            .WithName("ModuleDetail")
            .Produces<ModuleDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound, "application/problem+json")
            .Document(op => op
                .Describe(
                    "One module's entry in the inventory",
                    "Looks a FoxPro program name up in the inventory and reports its grouping, its "
                    + "state, the endpoint it is published at, and any note that is true of it. "
                    + "Try QR86_26 for the migrated case and QRCAP2B for the awaiting-source case.")
                .Example("prgName", "QR86_26", "A FoxPro program name from the inventory, e.g. QR86_26, QRCAP1, DRILL2B.")
                .Response("200", "modules.item.200", "The module's inventory entry.")
                .WithProblemResponses(StatusCodes.Status404NotFound));
    }

    /// <summary>
    /// Publishes one operation per inventory module, driven by the inventory
    /// itself rather than by hand, so the Swagger document and the spreadsheet
    /// can never disagree about which modules exist.
    /// </summary>
    static void MapPerModule(WebApplication app, IModuleInventory inventory)
    {
        foreach (var module in inventory.All())
        {
            if (module.Status == ModuleStatus.Migrated)
            {

                MapMigratedRun(app, module);
                continue;
            }

            MapAwaitingSourceRun(app, module);
        }
    }

    static void MapMigratedRun(WebApplication app, ModuleDescriptor module)
    {
        // The link runs the module itself. It used to redirect to the POST-only
        // /api/qr86_26/run, which a followed GET can only answer with 405. A
        // module marked migrated without a handler here stops the host at
        // startup, so the inventory cannot promise a run that does not exist.
        Delegate run = module.PrgName switch
        {
            "QR86_26" => Qr86_26Endpoints.RunAsync,
            _ => throw new InvalidOperationException($"{module.PrgName} is marked migrated and has no run handler"),
        };

        app.MapGet($"/api/modules/{module.PrgName}/run", run)
            .WithTags($"{module.Name} (inventory)")
            .WithName($"Run_{module.PrgName}")
            .Produces<RunSummaryDto>(StatusCodes.Status200OK)
            .Document(op => op
                .Describe(
                    $"{module.PrgName}: migrated, translated and equivalence-proven",
                    $"{module.PrgName} is one of the {module.Name} modules. Its FoxPro source was "
                    + "supplied with the RFQ, translated into this solution's domain layer, and is "
                    + "checked on every build against an oracle transcribed line for line from that "
                    + "source.\n\n"
                    + "This link runs the module and returns its run summary, the same answer as "
                    + "POST /api/qr86_26/run. The run only reads, so GET is safe. The two tables it "
                    + "computes are at GET /api/qr86_26/table-a and /api/qr86_26/table-b.")
                .Response("200", "qr86_26.run.200", "Run summary: counts, duration and any diagnostics."));
    }

    static void MapAwaitingSourceRun(WebApplication app, ModuleDescriptor module)
    {
        app.MapGet($"/api/modules/{module.PrgName}/run", (HttpContext ctx) =>
                Problems.SourceNotSupplied(ctx, module))
            .WithTags($"{module.Name} (inventory)")
            .WithName($"Run_{module.PrgName}")
            .ProducesProblem(StatusCodes.Status501NotImplemented, "application/problem+json")
            .Document(op => op
                .Describe(
                    $"{module.PrgName}: awaiting source, not implemented",
                    $"{module.PrgName} is one of the {module.Name} modules named in the RFQ's "
                    + "inventory. Its FoxPro source was not supplied, so nothing is known about what "
                    + "it computes and nothing has been written that pretends to.\n\n"
                    + "This endpoint exists so the inventory and the API surface stay in agreement, "
                    + "and it answers 501 with an RFC 7807 document naming the artifact that is "
                    + $"missing ({module.PrgName}.PRG). Supply the source and this module follows the "
                    + "same path QR86_26 took: translate the domain logic, transcribe an oracle from "
                    + "the original, and let the equivalence test decide when it is done.")
                .WithProblemResponses(StatusCodes.Status501NotImplemented));
    }
}
