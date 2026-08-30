using System.Text.Json.Serialization;
using FoxPro.Domain.Modules;

namespace FoxPro.Api.Contracts;

/// <summary>
/// One module of the Commonwealth's inventory as the API reports it.
/// </summary>
/// <param name="Status">
/// <c>migrated</c> means the FoxPro source was supplied, translated, and is
/// proven against an oracle transcribed from that source. <c>awaiting-source</c>
/// means the module is named in the inventory and its source has not been
/// supplied, so none of its logic exists here. There is no third state and no
/// partial credit.
/// </param>
public sealed record ModuleDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("prgname")] string PrgName,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("endpoint")] string Endpoint,
    [property: JsonPropertyName("notes")] string? Notes)
{
    public static ModuleDto From(ModuleDescriptor m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return new ModuleDto(
            m.Name,
            m.PrgName,
            m.Status == ModuleStatus.Migrated ? "migrated" : "awaiting-source",
            $"/api/modules/{m.PrgName}/run",
            m.Notes);
    }
}

/// <summary>The inventory, with the counts an evaluator will check first.</summary>
public sealed record ModuleInventoryDto(
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("migrated")] int Migrated,
    [property: JsonPropertyName("awaiting_source")] int AwaitingSource,
    [property: JsonPropertyName("count")] int Count,
    [property: JsonPropertyName("modules")] IReadOnlyList<ModuleDto> Modules);

/// <summary>The QRCAP1 catalog row, with the derived unexpended balance.</summary>
public sealed record ProgramSummaryDto(
    [property: JsonPropertyName("program")] string Program,
    [property: JsonPropertyName("progname")] string ProgName,
    [property: JsonPropertyName("mpc")] string Mpc,
    [property: JsonPropertyName("mpc_name")] string MpcName,
    [property: JsonPropertyName("budget")] decimal? Budget,
    [property: JsonPropertyName("exptot")] decimal? ExpTot,
    [property: JsonPropertyName("enctot")] decimal? EncTot,
    [property: JsonPropertyName("unexpended")] decimal Unexpended);

/// <summary>A bounded list response.</summary>
public sealed record ListResponse<T>(
    [property: JsonPropertyName("count")] int Count,
    [property: JsonPropertyName("rows")] IReadOnlyList<T> Rows);

/// <summary>Liveness plus the two numbers that say the adapters can actually read.</summary>
public sealed record HealthDto(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("provider")] string Provider,
    [property: JsonPropertyName("journal_lines")] int JournalLines,
    [property: JsonPropertyName("modules_in_inventory")] int ModulesInInventory,
    [property: JsonPropertyName("modules_migrated")] int ModulesMigrated);
