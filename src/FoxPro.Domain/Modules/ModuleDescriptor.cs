namespace FoxPro.Domain.Modules;

/// <summary>Where a module from the Commonwealth's inventory actually stands.</summary>
public enum ModuleStatus
{
    /// <summary>
    /// The FoxPro source was supplied, translated into this solution, and its
    /// output is proven against an oracle transcribed from that source.
    /// </summary>
    Migrated,

    /// <summary>
    /// Named in the inventory, no source supplied. Nothing about its logic is
    /// known, so nothing about its logic is implemented. Its endpoint exists and
    /// answers 501.
    /// </summary>
    AwaitingSource,
}

/// <summary>
/// One row of the 199-module inventory, plus the only two facts we can honestly
/// assert about it: whether we hold its source, and whether any of its data has
/// been migrated.
/// </summary>
/// <param name="Name">The functional grouping from the inventory, e.g. "Capital Queries".</param>
/// <param name="PrgName">The FoxPro program name, e.g. "QR86_26". Unique across the inventory.</param>
/// <param name="Notes">
/// Anything true and specific worth saying, such as an output table having been
/// migrated even though the program that writes it was not supplied.
/// </param>
public sealed record ModuleDescriptor(
    string Name,
    string PrgName,
    ModuleStatus Status,
    string? Notes = null)
{
    /// <summary>The route segment this module's endpoint is published under.</summary>
    public string Slug => PrgName.ToLowerInvariant();
}
