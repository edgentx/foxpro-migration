// Composition root. This file wires adapters into ports, maps HTTP onto the
// pure domain, and does nothing else. No business rule lives here, which is the
// whole argument for the architecture: the translated FoxPro logic is testable
// with no database and no server, the SQL adapters are replaceable without the
// domain noticing, and the published API contract has exactly one definition.
using System.Text.Json.Serialization;
using FoxPro.Adapters.Sql;
using FoxPro.Api;
using FoxPro.Api.Contracts;
using FoxPro.Api.Endpoints;
using FoxPro.Api.Infrastructure;
using FoxPro.Ports;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------- logging --
// Structured, one JSON object per line, so the cluster's collector can index
// fields rather than regex a message. Scopes are on because that is how the
// correlation id reaches every line of a request.
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o =>
{
    o.IncludeScopes = true;
    o.UseUtcTimestamp = true;
});

// -------------------------------------------------------------- data path --
// One switch decides the whole data path. Sqlite is the migrated extract the
// demonstration runs on; SqlServer is the target platform the solicitation
// names. The adapters share their queries, so only the driver changes.
var (provider, connectionString) = DatabaseSettings.From(builder.Configuration);

builder.Services.AddSingleton<IJournalLineSource>(_ => new SqlJournalLineSource(connectionString, provider));
builder.Services.AddSingleton<ICapitalProgramSource>(_ => new SqlCapitalProgramSource(connectionString, provider));
builder.Services.AddSingleton<IProgramCatalog>(_ => new SqlProgramCatalog(connectionString, provider));
builder.Services.AddSingleton<IModuleInventory>(_ => CsvModuleInventory.FromEmbeddedResource());

// ------------------------------------------------------------ http basics --
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    o.SerializerOptions.WriteIndented = false;
});

// RFC 7807 for everything, including the failures the framework produces rather
// than the handlers, with the correlation id attached in one place.
builder.Services.AddProblemDetails(o =>
{
    o.CustomizeProblemDetails = ctx =>
    {
        ctx.ProblemDetails.Instance = ctx.HttpContext.Request.Path;
        ctx.ProblemDetails.Extensions["correlation_id"] = CorrelationIdMiddleware.Of(ctx.HttpContext);

        // .NET 10 adds a second identifier to every problem document. This API
        // publishes one, the correlation id, and one is what a caller quotes.
        ctx.ProblemDetails.Extensions.Remove("traceId");
    };
});

// The API is published behind ingress-nginx, so the scheme and host the client
// used arrive in forwarded headers. Without this the Swagger document would
// advertise the pod's internal origin.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Commonwealth of Massachusetts A&F: FoxPro module APIs",
        Version = "v1",
        Description =
            "A demonstrator by Edgent LLC: one FoxPro module of the A&F budget system rewritten as a "
            + "C# web API over SQL. It is not a service of the Commonwealth. The FoxPro source, the "
            + "data and the module inventory are the Commonwealth's, from a public solicitation.\n\n"
            + "**What is real.** QR86_26 is translated in full from the supplied QR86_26.PRG. Both "
            + "tables it writes, QR86_26A and QR86_26B, are served with the PRG's own column names, "
            + "and the translation is checked on every build against Edgent's own Python "
            + "transcription of that source, not against output captured from FoxPro. QRCAP1's output table was attached and is migrated and readable.\n\n"
            + "**What is not.** The inventory names 199 modules and one .prg was attached. The other "
            + "198 modules are published, callable, and answer 501 naming the source file that is "
            + "missing. Nothing has been invented for them. GET /api/modules lists the state of each.\n\n"
            + "**Architecture.** Hexagonal: a pure domain holding the translated logic, ports "
            + "describing what it needs, and SQL adapters as the only thing that touches a database. "
            + "This demonstration reads SQLite. The same adapters can be pointed at SQL Server by "
            + "configuration; that path has a schema and an integration test and has not yet been "
            + "run against a live SQL Server. It is not in production use anywhere.\n\n"
            + "Every operation below carries worked examples captured from real calls against the "
            + "Commonwealth's own extract. Press Try it out; the parameters are already filled in.",
        Contact = new OpenApiContact { Name = "Edgent LLC" },
    });

    c.SchemaFilter<DtoExampleSchemaFilter>();

    // 199 module operations plus the module surface: without stable, unique ids
    // the generated document is unusable by a client generator.
    c.CustomOperationIds(d => d.ActionDescriptor.EndpointMetadata
        .OfType<IEndpointNameMetadata>().LastOrDefault()?.EndpointName);

    var xml = Path.Combine(AppContext.BaseDirectory, "FoxPro.Api.xml");
    if (File.Exists(xml))
    {
        c.IncludeXmlComments(xml);
    }

    // After the XML comments, so an endpoint's own documentation wins over the
    // comment on the method that implements it.
    c.OperationFilter<EndpointDocumentationFilter>();
});

var app = builder.Build();

// ------------------------------------------------------- batch entry point --
// The RFQ requires standalone execution as well as an API. `--run <MODULE>`
// executes the module against the same adapters and exits without ever opening
// a socket, which is what a scheduler needs.
if (BatchRunner.WasRequested(args))
{
    return await BatchRunner.RunAsync(app.Services, args).ConfigureAwait(false);
}

app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseSwagger(c =>
{
    // The document's server list is rewritten per request to the origin the
    // request arrived on, so Try it out calls the address the reader is
    // actually browsing rather than the pod's internal one. PathBase is empty
    // when ingress publishes at the root, which is the deployed arrangement.
    c.PreSerializeFilters.Add((doc, req) =>
    {
        doc.Servers = new List<OpenApiServer>
        {
            new()
            {
                Url = string.IsNullOrEmpty(req.PathBase) ? "/" : req.PathBase.Value,
                Description = "This deployment, relative to the URL that served this document.",
            },
        };
    });
});

app.UseSwaggerUI(o =>
{
    // Relative, so the UI finds its document under whatever host and path the
    // ingress publishes.
    o.SwaggerEndpoint("v1/swagger.json", "FoxPro module APIs v1");
    o.RoutePrefix = "swagger";
    o.DocumentTitle = "MA A&F FoxPro module APIs";
    o.DefaultModelsExpandDepth(1);
    o.DisplayRequestDuration();
});

app.MapGet("/", () => Results.Redirect("/swagger"))
    .ExcludeFromDescription();

// For the orchestrator's liveness probe: the process answers, and that is all it
// says. It is not part of the published API.
app.MapGet("/healthz/live", () => Results.Text("alive"))
    .ExcludeFromDescription();

app.MapGet("/api/health", async (IJournalLineSource journal, IModuleInventory inv, CancellationToken cancellationToken) =>
    {
        // Readiness: it proves the adapters can read the migrated tables, not
        // merely that the process is up.
        var lines = await journal.JournalLinesAsync(cancellationToken).ConfigureAwait(false);
        var modules = inv.All();
        return Results.Ok(new HealthDto(
            Status: "ok",
            Provider: provider.ToString().ToLowerInvariant(),
            JournalLines: lines.Count,
            ModulesInInventory: modules.Count,
            ModulesMigrated: modules.Count(m => m.Status == FoxPro.Domain.Modules.ModuleStatus.Migrated)));
    })
    .WithTags("Operations")
    .WithName("Health")
    .Produces<HealthDto>(StatusCodes.Status200OK)
    .Document(op => op
        .Describe(
            "Readiness, proven by reading the migrated tables",
            "Returns ok only if the SQL adapter can actually read X86_26, so a green probe means the "
            + "data path works rather than that the process started. Reports which provider is "
            + "configured and how much of the inventory is migrated.")
        .Response("200", "health.200", "The service is up and the adapters can read."));

app.MapGet("/api/qrcap1/programs", async (string? q, int? limit, HttpContext ctx, IProgramCatalog catalog, CancellationToken cancellationToken) =>
    {
        if (RequestChecks.Refuse(ctx, RequestChecks.Range("limit", limit, 1, SqlProgramCatalog.MaxLimit)) is { } refusal)
        {
            return refusal;
        }

        var found = await catalog.SearchAsync(q, limit ?? 25, cancellationToken).ConfigureAwait(false);
        var rows = found
            .Select(r => new ProgramSummaryDto(
                r.Program, r.ProgName, r.Mpc, r.MpcName, r.Budget, r.ExpTot, r.EncTot, r.Unexpended))
            .ToList();
        return Results.Ok(new ListResponse<ProgramSummaryDto>(rows.Count, rows));
    })
    .WithTags("QRCAP1 (data migrated)")
    .WithName("Qrcap1Programs")
    .Produces<ListResponse<ProgramSummaryDto>>(StatusCodes.Status200OK)
    .ProducesProblem(StatusCodes.Status400BadRequest, "application/problem+json")
    .Document(op => op
        .Describe(
            "The capital program summary from the migrated QRCAP1 table",
            "QRCAP1.DBF was attached to the RFQ as an output table and migrated into SQL. This "
            + "endpoint reads it and derives the unexpended balance as budget less expended less "
            + "encumbered.\n\n"
            + "Note what this is not: QRCAP1.PRG, the program that PRODUCES this table, was not "
            + "supplied, so its logic is not implemented. This is a migrated dataset, readable and "
            + "queryable, and the module that writes it is still listed as awaiting-source in "
            + "/api/modules. The distinction matters and is kept everywhere in this API.")
        .Example("q", "park", "Substring match on program name or program code. Omit for all programs.")
        .Example("limit", 5, "Maximum rows returned. 1 to 200, default 25.")
        .Response("200", "qrcap1.programs.200", "Capital programs with their derived unexpended balance.")
        .WithProblemResponses(StatusCodes.Status400BadRequest));

Qr86_26Endpoints.Map(app);
ModuleEndpoints.Map(app, app.Services.GetRequiredService<IModuleInventory>());

app.Logger.LogInformation(
    "FoxPro module API starting: provider={Provider} modules={Modules} examples={Examples}",
    provider,
    app.Services.GetRequiredService<IModuleInventory>().All().Count,
    ApiExamples.Count);

await app.RunAsync().ConfigureAwait(false);
return 0;
