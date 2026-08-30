namespace FoxPro.Domain.Vfp;

/// <summary>Value semantics the PRG relies on, named so the translation can point at them.</summary>
public static class VfpValue
{
    /// <summary>
    /// <c>LEFT(expr, n)</c>. Null is a blank character field, which is what an
    /// empty DBF column reads back as.
    /// </summary>
    public static string Left(string? s, int n)
    {
        if (string.IsNullOrEmpty(s))
        {
            return string.Empty;
        }

        return s.Length <= n ? s : s[..n];
    }

    /// <summary>
    /// An <c>n(14,2)</c> field. VFP rounds on every REPLACE into the column, so
    /// a stored money value never carries sub-cent noise. The flag rules in
    /// QR86_26 compare these columns for INEQUALITY, so quantizing at the same
    /// points the PRG stores is not a nicety; it is what makes the comparison
    /// mean the same thing.
    /// </summary>
    public static decimal Money(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The index key for a VFP compound index over blank-padded character
    /// fields, e.g. <c>accept+appgrp+mpc+dept+actnum</c>. The unit separator
    /// keeps two different field splits from colliding on one key, which the
    /// fixed-width original could not do.
    /// </summary>
    public static string Key(params string[] parts) => string.Join(Separator, parts);

    const char Separator = '\u001f';

    /// <summary><c>NOT EMPTY(field)</c> for a character field.</summary>
    public static bool NotEmpty(string? s) => !string.IsNullOrWhiteSpace(s);
}
