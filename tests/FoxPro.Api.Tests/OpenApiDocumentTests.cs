using System.Text.Json;
using Xunit;

namespace FoxPro.Api.Tests;

/// <summary>The published document: complete, usable by a client generator, and truthful.</summary>
public sealed class OpenApiDocumentTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task The_document_publishes_207_operations_with_unique_ids_and_199_run_links()
    {
        var operations = await OperationsAsync();
        var ids = operations.Select(o => o.Operation.GetProperty("operationId").GetString()).ToList();

        Assert.Equal(207, operations.Count);
        Assert.Equal(207, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(199, operations.Count(o =>
            o.Path.StartsWith("/api/modules/", StringComparison.Ordinal) && o.Path.EndsWith("/run", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Every_operation_parameter_and_response_is_documented_with_an_example()
    {
        foreach (var (path, operation) in await OperationsAsync())
        {
            Assert.False(string.IsNullOrWhiteSpace(operation.GetProperty("description").GetString()), $"{path}: no description");

            if (operation.TryGetProperty("parameters", out var parameters))
            {
                Assert.All(parameters.EnumerateArray(), p =>
                    Assert.True(p.TryGetProperty("example", out _), $"{path}: {p.GetProperty("name")} has no example"));
            }

            foreach (var content in operation.GetProperty("responses").EnumerateObject()
                .Where(r => r.Value.TryGetProperty("content", out _))
                .SelectMany(r => r.Value.GetProperty("content").EnumerateObject()))
            {
                Assert.True(content.Value.TryGetProperty("example", out _), $"{path}: {content.Name} has no example");
            }
        }
    }

    /// <summary>The handlers take these as text to check them. A generated client must still see numbers.</summary>
    [Fact]
    public async Task Level_and_limit_are_published_as_integers()
    {
        var numbers = (await OperationsAsync())
            .Where(o => o.Operation.TryGetProperty("parameters", out _))
            .SelectMany(o => o.Operation.GetProperty("parameters").EnumerateArray())
            .Where(p => p.GetProperty("name").GetString() is "level" or "limit")
            .ToList();

        Assert.Equal(6, numbers.Count);
        Assert.All(numbers, p => Assert.Equal("integer", p.GetProperty("schema").GetProperty("type").GetString()));
    }

    [Fact]
    public async Task An_endpoints_own_summary_wins_over_the_comment_on_its_handler()
    {
        var run = (await OperationsAsync()).Single(o => o.Path == "/api/modules/QR86_26/run").Operation;

        Assert.StartsWith("QR86_26: migrated", run.GetProperty("summary").GetString(), StringComparison.Ordinal);
    }

    async Task<List<(string Path, JsonElement Operation)>> OperationsAsync()
    {
        var document = await (await factory.CreateClient().GetAsync("/swagger/v1/swagger.json")).JsonAsync();
        return document.GetProperty("paths").EnumerateObject()
            .SelectMany(p => p.Value.EnumerateObject().Select(m => (p.Name, m.Value)))
            .ToList();
    }
}
