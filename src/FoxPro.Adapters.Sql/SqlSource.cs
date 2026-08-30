using System.Data.Common;

namespace FoxPro.Adapters.Sql;

/// <summary>
/// Which relational store the adapters open. Nothing above this layer knows the
/// value exists.
/// </summary>
public enum SqlProvider
{
    /// <summary>The migrated extract used for the demonstration.</summary>
    Sqlite,

    /// <summary>The Commonwealth's target platform per the RFQ.</summary>
    SqlServer,
}

/// <summary>
/// The one place in the solution that knows a database exists.
/// </summary>
/// <remarks>
/// <para>
/// Every adapter derives from this and inherits the provider switch, so the
/// SQL text is written once and both providers execute the same statement. The
/// only thing that varies is which <see cref="DbConnection"/> is constructed.
/// That is deliberate: if the two providers were allowed to drift apart, the
/// demonstration would stop being evidence about the production system.
/// </para>
/// <para>
/// Parameter markers are the reason the SQL is portable here: <c>@name</c> is
/// accepted by both Microsoft.Data.Sqlite and Microsoft.Data.SqlClient. Row
/// limiting is not portable, so <see cref="LimitClause"/> is the single
/// dialect-aware fragment, kept small and visible rather than spread through
/// the queries.
/// </para>
/// </remarks>
public abstract class SqlSource
{
    protected SqlSource(string connectionString, SqlProvider provider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ConnectionString = connectionString;
        Provider = provider;
    }

    protected string ConnectionString { get; }

    protected SqlProvider Provider { get; }

    /// <summary>
    /// Open a connection for the configured provider.
    /// </summary>
    /// <remarks>
    /// SQL Server support is compiled and exercised by the provider-selection
    /// tests, but it has NOT been run against a live SQL Server instance: none
    /// was supplied with the RFQ package. Treat the SQL Server path as reviewed
    /// and unproven until it is pointed at a real database.
    /// </remarks>
    protected DbConnection OpenConnection()
    {
        DbConnection conn = Provider switch
        {
            SqlProvider.Sqlite => new Microsoft.Data.Sqlite.SqliteConnection(ConnectionString),
            SqlProvider.SqlServer => new Microsoft.Data.SqlClient.SqlConnection(ConnectionString),
            _ => throw new NotSupportedException($"unknown SQL provider: {Provider}"),
        };

        conn.Open();
        return conn;
    }

    /// <summary>The only dialect-dependent fragment in the adapter layer.</summary>
    protected string LimitClause(string parameterName) => Provider switch
    {
        SqlProvider.Sqlite => $"LIMIT {parameterName}",
        SqlProvider.SqlServer => $"OFFSET 0 ROWS FETCH NEXT {parameterName} ROWS ONLY",
        _ => throw new NotSupportedException($"unknown SQL provider: {Provider}"),
    };

    /// <summary>
    /// A character column as VFP hands it back: a blank field reads as the empty
    /// string, never null, because the module compares these for emptiness.
    /// </summary>
    protected static string Text(object? value) =>
        value is null || value is DBNull ? string.Empty : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

    protected static decimal Number(object? value) =>
        value is null || value is DBNull ? 0m : Convert.ToDecimal(value, System.Globalization.CultureInfo.InvariantCulture);

    protected static decimal? NullableNumber(object? value) =>
        value is null || value is DBNull ? null : Convert.ToDecimal(value, System.Globalization.CultureInfo.InvariantCulture);

    protected static int Integer(object? value) =>
        value is null || value is DBNull ? 0 : Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// A date column normalized to ISO yyyy-MM-dd, which is exactly what the
    /// PRG's <c>DTOC(accept,1)</c> reformat produces. SQLite hands back a
    /// string, SQL Server a <see cref="DateTime"/>; the module must not have to
    /// care which.
    /// </summary>
    protected static string IsoDate(object? value) => value switch
    {
        null or DBNull => string.Empty,
        DateTime d => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        _ => Text(value).Length >= 10 ? Text(value)[..10] : Text(value),
    };

    /// <summary>Does the table carry this column? Used to detect the missing QRCAP1.MDNUM.</summary>
    protected bool ColumnExists(DbConnection conn, string table, string column)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = Provider switch
        {
            // A parameterized catalog query, so the table name never reaches
            // the statement as text.
            SqlProvider.Sqlite =>
                "SELECT COUNT(*) FROM pragma_table_info(@t) WHERE lower(name) = lower(@c)",
            SqlProvider.SqlServer =>
                "SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE lower(TABLE_NAME) = lower(@t) AND lower(COLUMN_NAME) = lower(@c)",
            _ => throw new NotSupportedException($"unknown SQL provider: {Provider}"),
        };
        AddParameter(cmd, "@t", table);
        AddParameter(cmd, "@c", column);
        return Convert.ToInt32(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) > 0;
    }

    protected static void AddParameter(DbCommand cmd, string name, object value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value;
        cmd.Parameters.Add(p);
    }
}
