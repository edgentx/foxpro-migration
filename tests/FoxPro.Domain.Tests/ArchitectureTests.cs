using System.Reflection;
using FoxPro.Domain.Qr86_26;
using Xunit;

namespace FoxPro.Domain.Tests;

/// <summary>
/// The hexagonal boundary, asserted rather than described.
/// </summary>
/// <remarks>
/// The README claims the domain project depends on nothing: no database driver,
/// no web framework, no configuration, no logging. That claim is the reason the
/// translated FoxPro logic can be tested against the VFP oracle with no server
/// of any kind, and it is worth exactly as much as whatever enforces it.
///
/// A reference creeping into the domain does not announce itself. It arrives as
/// one convenient `using`, the tests keep passing, and by the time anyone
/// notices, the module can no longer be run without standing something up. This
/// is the check that makes that arrive as a red build instead.
/// </remarks>
public sealed class ArchitectureTests
{
    [Fact]
    public void The_domain_depends_on_nothing_but_the_base_library()
    {
        var referenced = typeof(Qr86_26Module).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .Where(n => !n.StartsWith("System", StringComparison.Ordinal))
            .Where(n => !string.Equals(n, "netstandard", StringComparison.Ordinal))
            .Where(n => !string.Equals(n, "mscorlib", StringComparison.Ordinal))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            referenced.Count == 0,
            "FoxPro.Domain has acquired dependencies it must not have: "
            + string.Join(", ", referenced)
            + ". The domain holds the translated FoxPro logic and is meant to be runnable "
            + "with no database, no web framework and no configuration. Whatever needs that "
            + "reference belongs behind a port in FoxPro.Ports, with the implementation in "
            + "FoxPro.Adapters.Sql.");
    }

    [Fact]
    public void The_ports_layer_depends_only_on_the_domain()
    {
        var referenced = typeof(FoxPro.Ports.IJournalLineSource).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .Where(n => !n.StartsWith("System", StringComparison.Ordinal))
            .Where(n => !string.Equals(n, "netstandard", StringComparison.Ordinal))
            .Where(n => !string.Equals(n, "mscorlib", StringComparison.Ordinal))
            .Where(n => !string.Equals(n, "FoxPro.Domain", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            referenced.Count == 0,
            "FoxPro.Ports should describe what the domain needs, not how it is obtained. "
            + "It has picked up: " + string.Join(", ", referenced));
    }

    /// <summary>
    /// The adapters are allowed to reference drivers. Both of them, in fact:
    /// the point of the layer is that the SQLite and SQL Server paths share
    /// their SQL, so if only one driver were present the provider switch would
    /// be decoration.
    /// </summary>
    [Fact]
    public void The_adapter_layer_carries_both_sql_drivers()
    {
        var referenced = typeof(FoxPro.Adapters.Sql.SqlSource).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToList();

        Assert.Contains("Microsoft.Data.Sqlite", referenced);
        Assert.Contains("Microsoft.Data.SqlClient", referenced);
    }
}
