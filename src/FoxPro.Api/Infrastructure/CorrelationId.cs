using Microsoft.Extensions.Primitives;

namespace FoxPro.Api.Infrastructure;

/// <summary>
/// Stamps every request with a correlation id, echoes it on the response, and
/// pushes it into the logging scope so every line emitted while handling the
/// request carries it.
/// </summary>
/// <remarks>
/// An inbound <c>X-Correlation-Id</c> is honored so a caller can tie its own
/// trace to ours, but it is length-capped and stripped of anything outside a
/// conservative character set before it reaches a log line: a header is
/// attacker-controlled, and an unsanitized one in a log is how log forging
/// works.
/// </remarks>
public sealed class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";

    const int MaxLength = 64;

    readonly RequestDelegate _next;
    readonly ILogger<CorrelationIdMiddleware> _log;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> log)
    {
        _next = next;
        _log = log;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var correlationId = Sanitize(context.Request.Headers[HeaderName]) ?? Guid.NewGuid().ToString("n");
        context.Items[HeaderName] = correlationId;

        // Set as the response starts, not here: the exception handler clears
        // the headers before it writes a 500, and that is the answer whose
        // correlation id matters most.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (_log.BeginScope(new Dictionary<string, object> { ["correlation_id"] = correlationId }))
        {
            await _next(context).ConfigureAwait(false);
        }
    }

    /// <summary>The correlation id for the current request, for handlers and error responses.</summary>
    public static string Of(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Items.TryGetValue(HeaderName, out var v) && v is string s ? s : string.Empty;
    }

    static string? Sanitize(StringValues raw)
    {
        var value = raw.ToString();
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        Span<char> buffer = stackalloc char[MaxLength];
        var n = 0;
        foreach (var c in value)
        {
            if (n == MaxLength)
            {
                break;
            }

            if (char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
            {
                buffer[n++] = c;
            }
        }

        return n == 0 ? null : new string(buffer[..n]);
    }
}
