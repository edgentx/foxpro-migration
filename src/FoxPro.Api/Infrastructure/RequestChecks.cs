using System.Globalization;

namespace FoxPro.Api.Infrastructure;

/// <summary>
/// Checks on caller-supplied filters. Each returns null when the value is usable
/// and otherwise a sentence that starts with the parameter's name.
/// </summary>
/// <remarks>
/// An omitted or blank value means "no filter" and is always usable. A value
/// that is well formed but absent from the data is usable too: it answers 200
/// with no rows, which is a true statement about the data.
/// </remarks>
public static class RequestChecks
{
    /// <summary>A 400 for the first check that failed, or null if none did.</summary>
    public static IResult? Refuse(HttpContext ctx, params string?[] checks) =>
        checks.FirstOrDefault(c => c is not null) is { } detail ? Problems.BadRequest(ctx, detail) : null;

    /// <summary>
    /// A whole number, taken as text. A parameter declared as a number is
    /// converted by the framework before any handler runs, and a value it cannot
    /// convert then answers 500 in Development and an unnamed 400 in Production.
    /// </summary>
    public static string? WholeNumber(string name, string? text, int min, int max, out int? value)
    {
        value = int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;
        return string.IsNullOrWhiteSpace(text) || (value >= min && value <= max)
            ? null
            : $"{name} must be a whole number from {min} to {max}.";
    }

    public static string? IsoDate(string name, string? value) =>
        string.IsNullOrWhiteSpace(value)
        || DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            ? null
            : $"{name} must be a calendar date written yyyy-MM-dd.";

    public static string? OneOf(string name, string? value, params string[] allowed) =>
        string.IsNullOrWhiteSpace(value) || allowed.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase)
            ? null
            : $"{name} must be {string.Join(" or ", allowed)}.";
}
