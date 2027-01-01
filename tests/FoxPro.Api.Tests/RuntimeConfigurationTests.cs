using System.Text.Json;
using Xunit;

namespace FoxPro.Api.Tests;

/// <summary>
/// The settings the API is published with. A test process runs under its own, so
/// these are read from the file the API's build writes.
/// </summary>
public sealed class RuntimeConfigurationTests
{
    /// <summary>In globalization invariant mode SqlClient refuses every connection.</summary>
    [Fact]
    public void The_api_is_not_built_in_globalization_invariant_mode()
    {
        using var config = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "FoxPro.Api.runtimeconfig.json")));
        var properties = config.RootElement.GetProperty("runtimeOptions").GetProperty("configProperties");

        Assert.False(
            properties.TryGetProperty("System.Globalization.Invariant", out var invariant) && invariant.GetBoolean(),
            "FoxPro.Api is built with InvariantGlobalization on");
    }
}
