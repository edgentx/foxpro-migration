using System.Net;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace FoxPro.Api.Tests;

/// <summary>
/// A filter value the API cannot use is refused. Answering 200 with no rows, or
/// with the rows of a different filter, would let a typing mistake pass for a
/// finding about the data.
/// </summary>
public sealed class RequestValidationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    readonly HttpClient _client = factory.CreateClient();

    [Theory]
    [InlineData("/api/modules?status=banana", "status")]
    [InlineData("/api/qr86_26/table-a?date=notadate", "date")]
    [InlineData("/api/qr86_26/table-a?date=2025-02-30", "date")]
    [InlineData("/api/qr86_26/table-a?level=99", "level")]
    [InlineData("/api/qr86_26/table-a?limit=-5", "limit")]
    [InlineData("/api/qr86_26/table-a?limit=5001", "limit")]
    [InlineData("/api/qr86_26/table-b?level=0", "level")]
    [InlineData("/api/qr86_26/table-b?no_budget=yes", "no_budget")]
    [InlineData("/api/qr86_26/table-b?limit=0", "limit")]
    [InlineData("/api/qr86_26/cap-movement?date=06/27/2025", "date")]
    [InlineData("/api/qr86_26/cap-movement?limit=0", "limit")]
    [InlineData("/api/qrcap1/programs?limit=201", "limit")]
    public async Task An_unusable_filter_answers_400_and_names_the_parameter(string path, string parameter) =>
        await (await _client.GetAsync(path)).AssertInvalidRequestAsync(parameter);

    /// <summary>
    /// Left to the framework, text that is not a number answers 500 in
    /// Development and a 400 that names nothing in Production.
    /// </summary>
    [Theory]
    [InlineData("Development", "/api/qr86_26/table-a?level=abc", "level")]
    [InlineData("Development", "/api/qr86_26/table-a?level=1.5", "level")]
    [InlineData("Development", "/api/qr86_26/table-a?limit=abc", "limit")]
    [InlineData("Development", "/api/qr86_26/table-a?limit=99999999999", "limit")]
    [InlineData("Development", "/api/qr86_26/table-b?level=abc", "level")]
    [InlineData("Development", "/api/qr86_26/table-b?limit=99999999999", "limit")]
    [InlineData("Development", "/api/qr86_26/cap-movement?limit=abc", "limit")]
    [InlineData("Development", "/api/qrcap1/programs?limit=abc", "limit")]
    [InlineData("Production", "/api/qr86_26/table-a?level=abc", "level")]
    [InlineData("Production", "/api/qr86_26/table-a?level=1.5", "level")]
    [InlineData("Production", "/api/qr86_26/table-a?limit=abc", "limit")]
    [InlineData("Production", "/api/qr86_26/table-a?limit=99999999999", "limit")]
    [InlineData("Production", "/api/qr86_26/table-b?level=abc", "level")]
    [InlineData("Production", "/api/qr86_26/table-b?limit=99999999999", "limit")]
    [InlineData("Production", "/api/qr86_26/cap-movement?limit=abc", "limit")]
    [InlineData("Production", "/api/qrcap1/programs?limit=abc", "limit")]
    public async Task A_value_that_is_not_a_number_is_refused_the_same_way_in_every_environment(
        string environment, string path, string parameter)
    {
        using var host = factory.WithWebHostBuilder(b => b.UseEnvironment(environment));

        await (await host.CreateClient().GetAsync(path)).AssertInvalidRequestAsync(parameter);
    }

    [Theory]
    [InlineData("/api/modules?status=migrated", "count", 1)]
    [InlineData("/api/modules?status=Awaiting-Source", "count", 198)]
    [InlineData("/api/modules?status=", "count", 199)]
    [InlineData("/api/qr86_26/table-a?level=1", "total", 100)]
    [InlineData("/api/qr86_26/table-a?limit=5000&date=", "total", 603)]
    [InlineData("/api/qr86_26/table-a?level=&limit=", "total", 603)]
    [InlineData("/api/qr86_26/table-b?no_budget=x", "total", 16)]
    [InlineData("/api/qrcap1/programs?limit=200", "count", 200)]
    public async Task A_usable_filter_still_answers_200(string path, string member, int expected)
    {
        var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, (await response.JsonAsync()).GetProperty(member).GetInt32());
    }
}
