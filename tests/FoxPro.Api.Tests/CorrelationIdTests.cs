using System.Net;
using FoxPro.Domain.Qr86_26;
using FoxPro.Ports;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FoxPro.Api.Tests;

/// <summary>Every answer carries X-Correlation-Id, whatever produced it.</summary>
public sealed class CorrelationIdTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/api/health", HttpStatusCode.OK)]
    [InlineData("/swagger/v1/swagger.json", HttpStatusCode.OK)]
    [InlineData("/api/qr86_26/table-a?limit=abc", HttpStatusCode.BadRequest)]
    [InlineData("/no/such/path", HttpStatusCode.NotFound)]
    [InlineData("/api/modules/QRCAP2B/run", HttpStatusCode.NotImplemented)]
    public async Task Every_answer_carries_the_header(string path, HttpStatusCode expected)
    {
        var response = await factory.CreateClient().GetAsync(path);

        Assert.Equal(expected, response.StatusCode);
        Assert.NotEmpty(response.CorrelationId());
    }

    [Fact]
    public async Task A_500_carries_the_callers_id_in_the_header_and_the_body_and_no_exception_text()
    {
        using var broken = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddSingleton<IJournalLineSource, BrokenSource>()));
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        request.Headers.Add("X-Correlation-Id", "caller-42");

        var response = await broken.CreateClient().SendAsync(request);

        await response.AssertProblemAsync(HttpStatusCode.InternalServerError);
        Assert.Equal("caller-42", response.CorrelationId());
        Assert.DoesNotContain(BrokenSource.Secret, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_inbound_id_is_stripped_to_a_safe_character_set_and_capped()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/modules/QR86_26");
        request.Headers.Add("X-Correlation-Id", "a b{\"c\"}" + new string('z', 100));

        var id = (await factory.CreateClient().SendAsync(request)).CorrelationId();

        Assert.Equal("abc" + new string('z', 61), id);
    }

    sealed class BrokenSource : IJournalLineSource
    {
        public const string Secret = "server=db;password=hunter2";

        public Task<IReadOnlyList<JournalLine>> JournalLinesAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Secret);
    }
}
