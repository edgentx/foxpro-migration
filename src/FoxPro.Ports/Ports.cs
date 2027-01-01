using FoxPro.Domain.Modules;
using FoxPro.Domain.Qr86_26;

namespace FoxPro.Ports;

/// <summary>
/// The X86_26 journal lines QR86_26 scans.
/// </summary>
/// <remarks>
/// This is the port the RFQ's "egress data using a specific adapter that
/// extracts from SQL" refers to. The domain depends on this interface and never
/// on a driver, a connection string or a dialect, which is what lets the same
/// translated module run against the SQLite extract used for the demonstration
/// and against the Commonwealth's SQL Server without a line changing on the
/// domain side.
/// </remarks>
public interface IJournalLineSource
{
    /// <summary>Every X86_26 line, in record order.</summary>
    Task<IReadOnlyList<JournalLine>> JournalLinesAsync(CancellationToken cancellationToken);
}

/// <summary>The QRCAP1 budget lines the no-budget pass walks.</summary>
public interface ICapitalProgramSource
{
    /// <summary>Every QRCAP1 line, in record order.</summary>
    Task<IReadOnlyList<CapitalProgramLine>> ProgramLinesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The read side of the capital program summary. Separate from
/// <see cref="ICapitalProgramSource"/> on purpose: one feeds the module, the
/// other answers a query, and they have no reason to change together.
/// </summary>
public interface IProgramCatalog
{
    Task<IReadOnlyList<ProgramSummary>> SearchAsync(string? q, int limit, CancellationToken cancellationToken);
}

/// <summary>A QRCAP1 row as the catalog endpoint publishes it.</summary>
public sealed record ProgramSummary(
    string Program,
    string ProgName,
    string Mpc,
    string MpcName,
    decimal? Budget,
    decimal? ExpTot,
    decimal? EncTot)
{
    /// <summary>Budget less expended less encumbered, to the cent.</summary>
    public decimal Unexpended =>
        Math.Round((Budget ?? 0m) - (ExpTot ?? 0m) - (EncTot ?? 0m), 2, MidpointRounding.AwayFromZero);
}

/// <summary>The Commonwealth's module inventory: what exists and what state it is in.</summary>
public interface IModuleInventory
{
    IReadOnlyList<ModuleDescriptor> All();

    ModuleDescriptor? Find(string prgName);
}
