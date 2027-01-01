using System.Reflection;
using System.Text.Json.Nodes;

namespace FoxPro.Api.Infrastructure;

/// <summary>
/// The worked examples the Swagger document publishes, loaded from
/// <c>openapi-examples.json</c>.
/// </summary>
/// <remarks>
/// <para>
/// Every example in that file was CAPTURED from this API running against the
/// Commonwealth's own extract, by tools/capture_examples.py. None of it is
/// hand-typed. That matters more than it sounds: a hand-written example drifts
/// from the real response the first time a column is added, and an evaluator
/// who clicks Try-it-out and gets something different from the example on the
/// page learns not to trust the document. Capturing makes the examples a
/// regression surface instead of decoration.
/// </para>
/// <para>
/// The file is optional at build time so the assembly can be compiled before the
/// first capture exists. It is NOT optional in CI: ci.yml fails the build if the
/// captured examples are missing or stale.
/// </para>
/// </remarks>
public static class ApiExamples
{
    const string ResourceName = "FoxPro.Api.openapi-examples.json";

    static readonly IReadOnlyDictionary<string, JsonNode> Examples = Load();

    /// <summary>The captured example for a key, or null if none was captured.</summary>
    public static JsonNode? Get(string key) =>
        Examples.TryGetValue(key, out var v) ? v.DeepClone() : null;

    /// <summary>How many examples the assembly is carrying. Logged at startup.</summary>
    public static int Count => Examples.Count;

    static IReadOnlyDictionary<string, JsonNode> Load()
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            return new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        }

        // JsonNode keeps each number as it was written, so money is never
        // rendered through a double.
        var root = JsonNode.Parse(stream)?.AsObject()
            ?? throw new InvalidOperationException($"{ResourceName} is not a JSON object");

        // The capture tool writes a "_meta" block for provenance; it is not an
        // example and must not become one.
        return root
            .Where(p => !p.Key.StartsWith('_') && p.Value is not null)
            .ToDictionary(p => p.Key, p => p.Value!.DeepClone(), StringComparer.Ordinal);
    }
}
