using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Xunit;

namespace FoxPro.Domain.Tests;

/// <summary>
/// The SQL Server schema against the migrated extract, without a server: every
/// column is there, every value fits, and no column would round a value.
/// FoxPro.SqlServer.Tests is the test that needs a server.
/// </summary>
public sealed class SqlServerSchemaTests
{
    static readonly string Schema = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "schema.sql"));

    [Theory]
    [InlineData("x86_26", 24)]
    [InlineData("qrcap1", 43)]
    public void Every_column_is_declared_with_a_type_that_holds_every_value(string table, int columns)
    {
        var declared = Declared(table);
        using var conn = new SqliteConnection($"Data Source={TestData.DatabasePath};Mode=ReadOnly");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT * FROM {table}";
        using var reader = cmd.ExecuteReader();

        Assert.Equal(columns, reader.FieldCount);
        Assert.Equal(
            Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).Prepend("recno"),
            declared.Keys);

        while (reader.Read())
        {
            for (var i = 0; i < reader.FieldCount; i++)
            {
                var type = declared[reader.GetName(i)];
                Assert.True(
                    Holds(type, reader.GetValue(i)),
                    $"{table}.{reader.GetName(i)} is {type}, which does not hold '{reader.GetValue(i)}'");
            }
        }
    }

    static Dictionary<string, string> Declared(string table)
    {
        var body = Regex.Match(Schema, $@"CREATE TABLE dbo\.{table} \((.*?)\n\);", RegexOptions.Singleline).Groups[1].Value;
        return Regex.Matches(body, @"^\s*\[(\w+)\] (.+?),?$", RegexOptions.Multiline)
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value, StringComparer.Ordinal);
    }

    static bool Holds(string type, object value)
    {
        if (value is DBNull)
        {
            return !type.Contains("NOT NULL", StringComparison.Ordinal);
        }

        if (type.StartsWith("nvarchar(", StringComparison.Ordinal))
        {
            return ((string)value).Length <= int.Parse(Regex.Match(type, @"\d+").Value, CultureInfo.InvariantCulture);
        }

        if (type.StartsWith("date", StringComparison.Ordinal))
        {
            return DateOnly.TryParseExact((string)value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
        }

        var number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        return type.StartsWith("decimal(14,2)", StringComparison.Ordinal)
            ? decimal.Round(number, 2) == number && Math.Abs(number) < 1_000_000_000_000m
            : type.StartsWith("int", StringComparison.Ordinal) && decimal.Truncate(number) == number && Math.Abs(number) <= int.MaxValue;
    }
}
