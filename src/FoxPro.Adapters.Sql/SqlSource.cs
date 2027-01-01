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
/// Every adapter derives from this and inherits the provider switch, so each
/// query is written once. If the two providers had separate queries they could
/// drift apart, and a result from one would say nothing about the other.
/// </para>
/// <para>
/// Three things are not portable and are kept here, small and visible: row
/// limiting (<see cref="LimitClause"/>), the column that holds record order
/// (<see cref="RecordNumber"/>), and the catalog query in
/// <see cref="ColumnExistsAsync"/>.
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
    /// Open a connection for the configured provider. The README states what has
    /// and has not been run against a SQL Server.
    /// </summary>
    protected async Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        DbConnection conn = Provider switch
        {
            SqlProvider.Sqlite => new Microsoft.Data.Sqlite.SqliteConnection(ConnectionString),
            SqlProvider.SqlServer => new Microsoft.Data.SqlClient.SqlConnection(ConnectionString),
            _ => throw new NotSupportedException($"unknown SQL provider: {Provider}"),
        };

        try
        {
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            return conn;
        }
        catch
        {
            await conn.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// The column that says where a record sat in the DBF. FoxPro reads a table
    /// in record order; SQL promises no order unless it is asked for one.
    /// SQLite numbers rows itself. The SQL Server schema in db/sqlserver
    /// declares <c>recno</c> for the purpose.
    /// </summary>
    protected string RecordNumber => Provider switch
    {
        SqlProvider.Sqlite => "rowid",
        SqlProvider.SqlServer => "recno",
        _ => throw new NotSupportedException($"unknown SQL provider: {Provider}"),
    };

    /// <summary>At most this many rows. SQL Server accepts it only after an ORDER BY.</summary>
    protected string LimitClause(string parameterName) => Provider switch
    {
        SqlProvider.Sqlite => $"LIMIT {parameterName}",
        SqlProvider.SqlServer => $"OFFSET 0 ROWS FETCH NEXT {parameterName} ROWS ONLY",
        _ => throw new NotSupportedException($"unknown SQL provider: {Provider}"),
    };

    /// <summary>
    /// A character column as the module compares it: trailing blanks removed,
    /// and a blank or missing field as the empty string, never null. Trailing
    /// blanks are padding in a FoxPro field and in a fixed-width CHAR column.
    /// </summary>
    protected static string Text(object? value) =>
        (Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty).TrimEnd(' ');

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
    protected async Task<bool> ColumnExistsAsync(
        DbConnection conn, string table, string column, CancellationToken cancellationToken)
    {
        await using var cmd = conn.CreateCommand();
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
        var count = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(count, System.Globalization.CultureInfo.InvariantCulture) > 0;
    }

    protected static void AddParameter(DbCommand cmd, string name, object value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value;
        cmd.Parameters.Add(p);
    }
}
