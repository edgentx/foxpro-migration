using FoxPro.Api.Contracts;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace FoxPro.Api.Infrastructure;

/// <summary>
/// Puts a captured example on each DTO schema, so the example shows up in the
/// Schemas section and in every operation that references the type, not only in
/// the operations that were annotated by hand.
/// </summary>
public sealed class DtoExampleSchemaFilter : ISchemaFilter
{
    static readonly Dictionary<Type, string> Keys = new()
    {
        [typeof(Qr86_26aDto)] = "schema.qr86_26a",
        [typeof(Qr86_26bDto)] = "schema.qr86_26b",
        [typeof(CapMovementDto)] = "schema.cap_movement",
        [typeof(ProgramSummaryDto)] = "schema.program_summary",
        [typeof(ModuleDto)] = "schema.module",
        [typeof(RunSummaryDto)] = "schema.run_summary",
        [typeof(HealthDto)] = "schema.health",
    };

    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        if (schema is OpenApiSchema concrete && Keys.TryGetValue(context.Type, out var key))
        {
            concrete.Example = ApiExamples.Get(key);
        }
    }
}
