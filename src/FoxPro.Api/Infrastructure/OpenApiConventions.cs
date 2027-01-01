using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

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
    /// <summary>Attach documentation to an endpoint. <see cref="EndpointDocumentationFilter"/> applies it.</summary>
    public static TBuilder Document<TBuilder>(this TBuilder builder, Action<OpenApiOperation> describe)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new EndpointDocumentation(describe));

    /// <summary>Prefill a query or path parameter with a value drawn from the attached data.</summary>
    public static OpenApiOperation Example(this OpenApiOperation op, string parameter, string value, string description) =>
        Example(op, parameter, JsonValue.Create(value), description);

    /// <summary>Prefill a numeric parameter.</summary>
    public static OpenApiOperation Example(this OpenApiOperation op, string parameter, int value, string description) =>
        Example(op, parameter, JsonValue.Create(value), description);

    static OpenApiOperation Example(OpenApiOperation op, string parameter, JsonNode value, string description)
    {
        ArgumentNullException.ThrowIfNull(op);

        // A name that matches nothing is a mistake in this repository, not in a
        // request, so it stops the document instead of losing the example.
        var p = op.Parameters?.OfType<OpenApiParameter>().SingleOrDefault(x =>
            string.Equals(x.Name, parameter, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"{op.OperationId} has no parameter named {parameter}");

        p.Example = value;
        p.Description = description;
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
        op.Responses ??= [];
        if (!op.Responses.TryGetValue(statusCode, out var known) || known is not OpenApiResponse response)
        {
            response = new OpenApiResponse();
            op.Responses[statusCode] = response;
        }

        response.Description = description;

        if (example is null)
        {
            return op;
        }

        response.Content ??= new Dictionary<string, OpenApiMediaType>(StringComparer.Ordinal);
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

        op.Responses = [];
        op.Responses["302"] = new OpenApiResponse
        {
            Description = $"Redirects to {location}, where this module is published.",
            Headers = new Dictionary<string, IOpenApiHeader>(StringComparer.Ordinal)
            {
                ["Location"] = new OpenApiHeader
                {
                    Description = "The module's own endpoint.",
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                    Example = JsonValue.Create(location),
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

/// <summary>The documentation an endpoint carries as metadata.</summary>
public sealed record EndpointDocumentation(Action<OpenApiOperation> Describe);

/// <summary>Applies each endpoint's own documentation to the operation generated for it.</summary>
public sealed class EndpointDocumentationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);

        foreach (var doc in context.ApiDescription.ActionDescriptor.EndpointMetadata.OfType<EndpointDocumentation>())
        {
            doc.Describe(operation);
        }
    }
}
