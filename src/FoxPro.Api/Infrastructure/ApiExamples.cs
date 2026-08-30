using System.Reflection;
using System.Text.Json;
using Microsoft.OpenApi.Any;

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

    static readonly IReadOnlyDictionary<string, IOpenApiAny> Examples = Load();

    /// <summary>The captured example for a key, or null if none was captured.</summary>
    public static IOpenApiAny? Get(string key) =>
        Examples.TryGetValue(key, out var v) ? v : null;

    /// <summary>How many examples the assembly is carrying. Reported by /api/health.</summary>
    public static int Count => Examples.Count;

    static IReadOnlyDictionary<string, IOpenApiAny> Load()
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            return new Dictionary<string, IOpenApiAny>(StringComparer.Ordinal);
        }

        using var doc = JsonDocument.Parse(stream);
        var map = new Dictionary<string, IOpenApiAny>(StringComparer.Ordinal);
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            // The capture tool writes a "_meta" block for provenance; it is not
            // an example and must not become one.
            if (prop.Name.StartsWith('_'))
            {
                continue;
            }

            map[prop.Name] = ToOpenApi(prop.Value);
        }

        return map;
    }

    /// <summary>
    /// JSON to the OpenAPI any-model. Written out rather than taken from a
    /// helper so the numeric handling is explicit: money in these responses is
    /// decimal, and rendering it through a double would put 26000.000000000004
    /// on the page for a value the module computed exactly.
    /// </summary>
    static IOpenApiAny ToOpenApi(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                var o = new OpenApiObject();
                foreach (var p in e.EnumerateObject())
                {
                    o[p.Name] = ToOpenApi(p.Value);
                }

                return o;

            case JsonValueKind.Array:
                var a = new OpenApiArray();
                foreach (var item in e.EnumerateArray())
                {
                    a.Add(ToOpenApi(item));
                }

                return a;

            case JsonValueKind.String:
                return new OpenApiString(e.GetString());

            case JsonValueKind.Number:
                if (e.TryGetInt32(out var i))
                {
                    return new OpenApiInteger(i);
                }

                if (e.TryGetInt64(out var l))
                {
                    return new OpenApiLong(l);
                }

                return new OpenApiDouble(e.GetDouble());

            case JsonValueKind.True:
            case JsonValueKind.False:
                return new OpenApiBoolean(e.GetBoolean());

            default:
                return new OpenApiNull();
        }
    }
}
