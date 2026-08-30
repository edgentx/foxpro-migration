using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;

namespace FoxPro.Api.Infrastructure;

/// <summary>
/// The Swagger annotations every endpoint in this API is expected to carry.
/// </summary>
/// <remarks>
/// The rule the endpoints below follow: an evaluator must be able to open
/// /swagger, press Try-it-out on any operation, and get a working call without
/// having read a single line of documentation first. That means every parameter
/// arrives prefilled with a value that exists in the Commonwealth's data, and
/// every documented status carries a response body captured from a real call.
/// </remarks>
public static class OpenApiConventions
{
    /// <summary>Prefill a query or path parameter with a value drawn from the attached data.</summary>
    public static OpenApiOperation Example(this OpenApiOperation op, string parameter, string value, string? description = null)
    {
        ArgumentNullException.ThrowIfNull(op);
        var p = op.Parameters?.FirstOrDefault(x =>
            string.Equals(x.Name, parameter, StringComparison.OrdinalIgnoreCase));
        if (p is null)
        {
            return op;
        }

        p.Example = new OpenApiString(value);
        if (description is not null)
        {
            p.Description = description;
        }

        return op;
    }

    /// <summary>Prefill a numeric parameter.</summary>
    public static OpenApiOperation Example(this OpenApiOperation op, string parameter, int value, string? description = null)
    {
        ArgumentNullException.ThrowIfNull(op);
        var p = op.Parameters?.FirstOrDefault(x =>
            string.Equals(x.Name, parameter, StringComparison.OrdinalIgnoreCase));
        if (p is null)
        {
            return op;
        }

        p.Example = new OpenApiInteger(value);
        if (description is not null)
        {
            p.Description = description;
        }

        return op;
    }

    /// <summary>
    /// Attach a captured response example to a status code, creating the
    /// response entry if the framework did not infer one.
    /// </summary>
    public static OpenApiOperation Response(
        this OpenApiOperation op, string statusCode, string exampleKey, string description, string mediaType = "application/json")
    {
        ArgumentNullException.ThrowIfNull(op);

        var example = ApiExamples.Get(exampleKey);
        if (!op.Responses.TryGetValue(statusCode, out var response))
        {
            response = new OpenApiResponse();
            op.Responses[statusCode] = response;
        }

        response.Description = description;

        if (example is null)
        {
            return op;
        }

        if (!response.Content.TryGetValue(mediaType, out var content))
        {
            content = new OpenApiMediaType();
            response.Content[mediaType] = content;
        }

        content.Example = example;
        return op;
    }

    /// <summary>
    /// Replace the inferred 200 with the 302 this operation actually returns.
    /// A documented status the endpoint cannot produce is worse than an
    /// undocumented one: it sends a client generator down a path that never runs.
    /// </summary>
    public static OpenApiOperation RedirectsTo(this OpenApiOperation op, string location)
    {
        ArgumentNullException.ThrowIfNull(op);

        op.Responses.Clear();
        op.Responses["302"] = new OpenApiResponse
        {
            Description = $"Redirects to {location}, where this module is published.",
            Headers =
            {
                ["Location"] = new OpenApiHeader
                {
                    Description = "The module's own endpoint.",
                    Schema = new OpenApiSchema { Type = "string" },
                    Example = new OpenApiString(location),
                },
            },
        };

        return op;
    }

    /// <summary>Summary plus the long-form description an evaluator reads on the page.</summary>
    public static OpenApiOperation Describe(this OpenApiOperation op, string summary, string description)
    {
        ArgumentNullException.ThrowIfNull(op);
        op.Summary = summary;
        op.Description = description;
        return op;
    }

    /// <summary>
    /// The RFC 7807 problem responses every endpoint can return, with captured
    /// examples so the failure shape is as documented as the success shape.
    /// </summary>
    public static OpenApiOperation WithProblemResponses(this OpenApiOperation op, params int[] statuses)
    {
        ArgumentNullException.ThrowIfNull(op);
        ArgumentNullException.ThrowIfNull(statuses);

        foreach (var status in statuses)
        {
            var key = status switch
            {
                StatusCodes.Status400BadRequest => "problem.400",
                StatusCodes.Status404NotFound => "problem.404",
                StatusCodes.Status501NotImplemented => "problem.501",
                _ => throw new ArgumentOutOfRangeException(
                    nameof(statuses),
                    status,
                    "only statuses with a CAPTURED example can be documented. Provoke a real "
                    + "response of this kind from tools/capture_examples.py first; do not "
                    + "hand-write one."),
            };

            var description = status switch
            {
                StatusCodes.Status400BadRequest => "The request parameters were not usable. RFC 7807 problem document.",
                StatusCodes.Status404NotFound => "No such module in the Commonwealth's inventory. RFC 7807 problem document.",
                _ => "The module is named in the inventory but its FoxPro source has not been supplied, so no logic exists for it. RFC 7807 problem document.",
            };

            op.Response(
                status.ToString(System.Globalization.CultureInfo.InvariantCulture),
                key,
                description,
                "application/problem+json");
        }

        return op;
    }
}
