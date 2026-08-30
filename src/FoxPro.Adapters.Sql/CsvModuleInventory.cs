using System.Reflection;
using FoxPro.Domain.Modules;
using FoxPro.Ports;

namespace FoxPro.Adapters.Sql;

/// <summary>
/// The 199-module inventory, read from the spreadsheet the Commonwealth
/// attached to the RFQ (converted to CSV by tools/inventory_to_csv.py and
/// embedded in the assembly so the deployed image carries it).
/// </summary>
/// <remarks>
/// <para>
/// Status is derived from one fact and one fact only: whether this repository
/// holds the module's FoxPro source. That set is currently {QR86_26}, because
/// QR86_26.PRG is the single .prg supplied. Everything else is
/// <see cref="ModuleStatus.AwaitingSource"/> and its endpoint answers 501.
/// </para>
/// <para>
/// This is not a stub waiting to be filled with guesses. A module whose source
/// we have never seen has no knowable behavior, and publishing an endpoint that
/// returned plausible-looking numbers for it would be the single worst thing
/// this codebase could do to the Commonwealth.
/// </para>
/// </remarks>
public sealed class CsvModuleInventory : IModuleInventory
{
    /// <summary>The modules whose .prg source is in this repository under prg/.</summary>
    static readonly HashSet<string> WithSource = new(StringComparer.OrdinalIgnoreCase) { "QR86_26" };

    /// <summary>
    /// Facts worth stating that status alone does not carry. Keep this honest:
    /// only things that are true of the artifacts actually in the repository.
    /// </summary>
    static readonly Dictionary<string, string> Notes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["QR86_26"] =
            "Source supplied and translated. Output tables QR86_26A and QR86_26B are served at "
            + "/api/qr86_26/table-a and /api/qr86_26/table-b, and the translation is proven against "
            + "an oracle transcribed from the PRG on every CI run.",
        ["QRCAP1"] =
            "Source NOT supplied, so its logic is not implemented. Its OUTPUT table was attached to "
            + "the RFQ, migrated, and is readable at /api/qrcap1/programs; that is a data migration, "
            + "not a translation of this module.",
    };

    readonly List<ModuleDescriptor> _modules;
    readonly Dictionary<string, ModuleDescriptor> _byPrg;

    public CsvModuleInventory(TextReader csv)
    {
        ArgumentNullException.ThrowIfNull(csv);
        _modules = Parse(csv);
        _byPrg = _modules.ToDictionary(m => m.PrgName, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Load the inventory embedded in this assembly.</summary>
    public static CsvModuleInventory FromEmbeddedResource()
    {
        var asm = Assembly.GetExecutingAssembly();
        const string Name = "FoxPro.Adapters.Sql.module-inventory.csv";
        using var stream = asm.GetManifestResourceStream(Name)
            ?? throw new InvalidOperationException($"embedded inventory {Name} is missing from the build");
        using var reader = new StreamReader(stream);
        return new CsvModuleInventory(reader);
    }

    public IReadOnlyList<ModuleDescriptor> All() => _modules;

    public ModuleDescriptor? Find(string prgName) =>
        string.IsNullOrWhiteSpace(prgName) ? null
            : _byPrg.TryGetValue(prgName.Trim(), out var m) ? m : null;

    static List<ModuleDescriptor> Parse(TextReader csv)
    {
        var modules = new List<ModuleDescriptor>();
        var header = csv.ReadLine();
        if (header is null)
        {
            throw new InvalidOperationException("module inventory is empty");
        }

        string? line;
        while ((line = csv.ReadLine()) is not null)
        {
            if (line.Length == 0)
            {
                continue;
            }

            // The inventory carries two plain columns and no embedded commas or
            // quotes; a full CSV parser here would be more machinery than the
            // file justifies. Split on the LAST comma so a category containing
            // one would still land the program name correctly.
            var cut = line.LastIndexOf(',');
            if (cut < 0)
            {
                continue;
            }

            var name = line[..cut].Trim().Trim('"');
            var prg = line[(cut + 1)..].Trim().Trim('"');
            if (prg.Length == 0)
            {
                continue;
            }

            var status = WithSource.Contains(prg) ? ModuleStatus.Migrated : ModuleStatus.AwaitingSource;
            Notes.TryGetValue(prg, out var note);
            modules.Add(new ModuleDescriptor(name, prg, status, note));
        }

        return modules;
    }
}
