using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FoxPro.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace FoxPro.Api.Tests;

/// <summary>The real application, in process, over the migrated extract.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Production");
        builder.UseSetting("DB_PATH", GoldenFile.DatabasePath);
    }
}

internal static class HttpAssertions
{
    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    /// <summary>
    /// An RFC 7807 answer: the media type, a status member that agrees with the
    /// status line, and the same correlation id in the body and the header.
    /// </summary>
    public static async Task<JsonElement> AssertProblemAsync(this HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(new MediaTypeHeaderValue("application/problem+json"), response.Content.Headers.ContentType);

        var body = await response.JsonAsync();
        Assert.Equal((int)expected, body.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("title").GetString()));
        Assert.Equal(response.CorrelationId(), body.GetProperty("correlation_id").GetString());
        Assert.False(body.TryGetProperty("traceId", out _), "one identifier per problem document, the correlation id");
        return body;
    }

    /// <summary>The 400 this API documents for a query value it cannot use.</summary>
    public static async Task AssertInvalidRequestAsync(this HttpResponseMessage response, string parameter)
    {
        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("tag:edgentllc.com,2026:foxpro-migration/problems/invalid-request", problem.GetProperty("type").GetString());
        Assert.StartsWith(parameter + " must be ", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(response.RequestMessage!.RequestUri!.AbsolutePath, problem.GetProperty("instance").GetString());
    }

    public static string CorrelationId(this HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues("X-Correlation-Id", out var values), "the answer has no X-Correlation-Id header");
        return Assert.Single(values!);
    }
}
