using FoxPro.Domain.Modules;
using Microsoft.AspNetCore.Mvc;

namespace FoxPro.Api.Infrastructure;

/// <summary>
/// Every failure this API returns, as an RFC 7807 problem document.
/// </summary>
/// <remarks>
/// One shape for all errors, always <c>application/problem+json</c>, always
/// carrying the request's correlation id in an extension member so a caller can
/// quote it and the matching log line can be found. The <c>type</c> URIs are
/// stable identifiers a client can branch on. They are tag URIs (RFC 4151), which
/// name a thing and are not meant to be opened. The <c>detail</c> is for a human
/// and is the only part that should ever change wording.
/// </remarks>
public static class Problems
{
    const string TypeBase = "tag:edgentllc.com,2026:foxpro-migration/problems/";

    /// <summary>The module is in the inventory but its FoxPro source was never supplied.</summary>
    public static IResult SourceNotSupplied(HttpContext ctx, ModuleDescriptor module)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(module);

        return Results.Problem(new ProblemDetails
        {
            Type = $"{TypeBase}source-not-supplied",
            Title = "Module source not supplied",
            Status = StatusCodes.Status501NotImplemented,
            Detail =
                $"{module.PrgName} is listed in the Commonwealth's module inventory under "
                + $"\"{module.Name}\", but {module.PrgName}.PRG was not included in the RFQ package. "
                + "Its logic is therefore not implemented, and no behavior has been inferred for it. "
                + "Supplying the source is the only thing standing between this endpoint and a "
                + "working, equivalence-tested implementation.",
            Instance = ctx.Request.Path,
            Extensions =
            {
                ["correlation_id"] = CorrelationIdMiddleware.Of(ctx),
                ["prgname"] = module.PrgName,
                ["module_group"] = module.Name,
                ["required_artifact"] = $"{module.PrgName}.PRG",
                // Not "status": RFC 7807 reserves that name for the number.
                ["module_status"] = "awaiting-source",
            },
        });
    }

    /// <summary>No such program name anywhere in the inventory.</summary>
    public static IResult ModuleNotFound(HttpContext ctx, string prgName)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        return Results.Problem(new ProblemDetails
        {
            Type = $"{TypeBase}module-not-found",
            Title = "No such module",
            Status = StatusCodes.Status404NotFound,
            Detail =
                $"'{Sanitize(prgName)}' does not appear in the Commonwealth's 199-module inventory. "
                + "GET /api/modules lists every program name the inventory carries.",
            Instance = ctx.Request.Path,
            Extensions =
            {
                ["correlation_id"] = CorrelationIdMiddleware.Of(ctx),
            },
        });
    }

    /// <summary>A parameter the caller supplied cannot be used.</summary>
    public static IResult BadRequest(HttpContext ctx, string detail)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        return Results.Problem(new ProblemDetails
        {
            Type = $"{TypeBase}invalid-request",
            Title = "Invalid request",
            Status = StatusCodes.Status400BadRequest,
            Detail = detail,
            Instance = ctx.Request.Path,
            Extensions =
            {
                ["correlation_id"] = CorrelationIdMiddleware.Of(ctx),
            },
        });
    }

    /// <summary>
    /// Caller-supplied text is echoed back in <c>detail</c>, so it is clipped
    /// and stripped of control characters first.
    /// </summary>
    static string Sanitize(string? s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return string.Empty;
        }

        var clipped = s.Length > 64 ? s[..64] : s;
        return new string(clipped.Where(c => !char.IsControl(c)).ToArray());
    }
}
