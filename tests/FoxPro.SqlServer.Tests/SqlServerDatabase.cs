using System.Data;
using System.Globalization;
using FoxPro.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Xunit;

namespace FoxPro.SqlServer.Tests;

/// <summary>
/// A test that needs a real SQL Server. Without FOXPRO_TEST_SQLSERVER it is
/// reported as skipped, never as passed.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SqlServerFactAttribute : FactAttribute
{
    public const string Variable = "FOXPRO_TEST_SQLSERVER";

    public static string? Server => Environment.GetEnvironmentVariable(Variable);

    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Server))
        {
            Skip = $"needs a SQL Server: set {Variable} to a connection string whose login may create databases";
        }
    }
}

/// <summary>
/// A database built from db/sqlserver/schema.sql and filled from data/ma.db,
/// dropped when the tests end.
/// </summary>
public sealed class SqlServerDatabase : IAsyncLifetime
{
    readonly List<string> _created = [];

    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(SqlServerFactAttribute.Server))
        {
            return;
        }

        await WaitForServerAsync();
        ConnectionString = await CreateAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "schema.sql")));
        await CopyAsync("x86_26");
        await CopyAsync("qrcap1");
    }

    /// <summary>A new database with the given statements run in it.</summary>
    public async Task<string> CreateAsync(string statements)
    {
        var name = $"foxpro_test_{Guid.NewGuid():n}";
        await ExecuteAsync(SqlServerFactAttribute.Server!, $"CREATE DATABASE [{name}]");
        _created.Add(name);

        var connectionString = new SqlConnectionStringBuilder(SqlServerFactAttribute.Server) { InitialCatalog = name }.ConnectionString;
        await ExecuteAsync(connectionString, statements);
        return connectionString;
    }

    public async Task DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        foreach (var name in _created)
        {
            await ExecuteAsync(
                SqlServerFactAttribute.Server!,
                $"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]");
        }
    }

    /// <summary>A container accepts connections some time after it starts.</summary>
    static async Task WaitForServerAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(120);
        while (true)
        {
            try
            {
                await ExecuteAsync(SqlServerFactAttribute.Server!, "SELECT 1");
                return;
            }
            catch (SqlException) when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }

    static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Copies a table, converting each value to the type the schema declares.
    /// Nothing is rounded here, so a column that cannot hold cents would show as
    /// a difference in the tests.
    /// </summary>
    async Task CopyAsync(string table)
    {
        await using var target = new SqlConnection(ConnectionString);
        await target.OpenAsync();

        using var rows = new DataTable();
        using (var shape = new SqlDataAdapter($"SELECT TOP 0 * FROM dbo.{table}", target))
        {
            shape.Fill(rows);
        }

        await using var source = new SqliteConnection($"Data Source={GoldenFile.DatabasePath};Mode=ReadOnly");
        await source.OpenAsync();
        await using var cmd = source.CreateCommand();
        cmd.CommandText = $"SELECT rowid AS recno, * FROM {table}";
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var row = rows.NewRow();
            foreach (DataColumn column in rows.Columns)
            {
                var value = reader[column.ColumnName];
                row[column] = value is DBNull ? value : Convert.ChangeType(value, column.DataType, CultureInfo.InvariantCulture);
            }

            rows.Rows.Add(row);
        }

        using var bulk = new SqlBulkCopy(target) { DestinationTableName = $"dbo.{table}" };
        foreach (DataColumn column in rows.Columns)
        {
            bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
        }

        await bulk.WriteToServerAsync(rows);
    }
}
