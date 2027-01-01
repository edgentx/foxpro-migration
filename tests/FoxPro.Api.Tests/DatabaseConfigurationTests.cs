using System.Net;
using FoxPro.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace FoxPro.Api.Tests;

/// <summary>
/// The database setting decides whose data is served, so a value the host does
/// not recognize must stop it rather than select something else.
/// </summary>
public sealed class DatabaseConfigurationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("oracle")]
    [InlineData("sqlservr")]
    [InlineData("sql server")]
    public void An_unrecognized_provider_stops_startup_and_names_the_choices(string provider)
    {
        using var host = factory.WithWebHostBuilder(b => b.UseSetting("Database:Provider", provider));

        var error = Assert.ThrowsAny<Exception>(() => host.CreateClient());

        Assert.Contains($"Database:Provider is '{provider}'", error.Message, StringComparison.Ordinal);
        Assert.Contains("sqlite", error.Message, StringComparison.Ordinal);
        Assert.Contains("sqlserver", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Sql_server_without_a_connection_string_stops_startup()
    {
        using var host = factory.WithWebHostBuilder(b => b.UseSetting("Database:Provider", "sqlserver"));

        var error = Assert.ThrowsAny<Exception>(() => host.CreateClient());

        Assert.Contains("Database:ConnectionString", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SQLSERVER")]
    [InlineData("SqlServer")]
    public async Task The_provider_name_is_not_case_sensitive(string provider)
    {
        // The connection string is a good SQLite one that SqlClient rejects. If
        // the name fell through to SQLite, health would answer 200.
        using var host = factory.WithWebHostBuilder(b => b
            .UseSetting("Database:Provider", provider)
            .UseSetting("Database:ConnectionString", $"Data Source={GoldenFile.DatabasePath};Mode=ReadOnly"));

        var response = await host.CreateClient().GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("SQLite")]
    public async Task Sqlite_is_the_default_and_can_be_named(string provider)
    {
        using var host = factory.WithWebHostBuilder(b => b.UseSetting("Database:Provider", provider));

        Assert.Equal(HttpStatusCode.OK, (await host.CreateClient().GetAsync("/api/health")).StatusCode);
    }
}
