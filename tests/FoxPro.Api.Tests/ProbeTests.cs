using System.Net;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace FoxPro.Api.Tests;

/// <summary>
/// Liveness asks whether the process should be restarted, readiness whether it
/// can serve. A database outage is a reason to stop sending traffic and not a
/// reason to restart, so only readiness may read the database.
/// </summary>
public sealed class ProbeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/healthz/live", HttpStatusCode.OK)]
    [InlineData("/api/health", HttpStatusCode.InternalServerError)]
    public async Task With_the_database_gone_the_process_is_alive_and_not_ready(string path, HttpStatusCode expected)
    {
        using var broken = factory.WithWebHostBuilder(b => b.UseSetting(
            "Database:ConnectionString", $"Data Source={Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n"))};Mode=ReadOnly"));

        Assert.Equal(expected, (await broken.CreateClient().GetAsync(path)).StatusCode);
    }
}
