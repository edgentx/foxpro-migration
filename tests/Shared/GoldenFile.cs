using System.Globalization;
using System.Text.Json;

namespace FoxPro.TestSupport;

/// <summary>
/// The committed golden file, flattened to one comparable string per row, so
/// that every test project compares against it in exactly the same way.
/// </summary>
public static class GoldenFile
{
    public static readonly string[] TableAColumns =
    [
        "flag", "accept", "appgrp", "mpc", "dept", "actnum", "level",
        "ytd_lvl1", "ytd_lvl2", "ytd_lvl3", "ytd_lvl4", "level1", "level2", "level3", "level4",
    ];

    public static readonly string[] TableBColumns =
    [
        "flag", "no_budget", "appgrp", "mpc", "dept", "actnum", "level",
        "level1", "level2", "level3", "level4", "encumber", "expended", "unexpended",
    ];

    static readonly string[] TextColumns = ["flag", "no_budget", "accept", "appgrp", "mpc", "dept", "actnum"];

    static readonly JsonDocument Document = JsonDocument.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden", "qr86_26.golden.json")));

    /// <summary>The migrated extract, copied beside the test assembly.</summary>
    public static string DatabasePath => Path.Combine(AppContext.BaseDirectory, "ma.db");

    public static IReadOnlyList<string> TableA { get; } = Rows(Document.RootElement.GetProperty("table_a"), TableAColumns);

    public static IReadOnlyList<string> TableB { get; } = Rows(Document.RootElement.GetProperty("table_b"), TableBColumns);

    /// <summary>
    /// Every named column of every row of a JSON array. Money is written to the
    /// cent, so 5 and 5.00 compare equal and 5.00 and 5.01 do not.
    /// </summary>
    public static IReadOnlyList<string> Rows(JsonElement array, IReadOnlyList<string> columns) =>
        array.EnumerateArray()
            .Select(row => string.Join('|', columns.Select(c => Cell(c, row.GetProperty(c)))))
            .ToList();

    static string Cell(string column, JsonElement value)
    {
        if (TextColumns.Contains(column, StringComparer.Ordinal))
        {
            return value.GetString() ?? string.Empty;
        }

        var number = decimal.Parse(value.GetRawText(), NumberStyles.Float, CultureInfo.InvariantCulture);
        return column == "level"
            ? number.ToString(CultureInfo.InvariantCulture)
            : number.ToString("0.00##########", CultureInfo.InvariantCulture);
    }
}
