using FoxPro.Adapters.Sql;

namespace FoxPro.Api.Infrastructure;

/// <summary>Which database the adapters open, resolved once at startup.</summary>
public sealed record DatabaseSettings(SqlProvider Provider, string ConnectionString)
{
    /// <summary>
    /// Reads <c>Database:Provider</c> and the connection string. SQLite over the
    /// bundled extract is the default only when no provider is named. A name
    /// that is not recognized throws: serving the bundled extract to someone
    /// who asked for another database would be a wrong answer that looks right.
    /// </summary>
    public static DatabaseSettings From(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var name = configuration["Database:Provider"];
        var connectionString = configuration["Database:ConnectionString"] ?? configuration["ConnectionStrings:FoxPro"];

        if (string.IsNullOrWhiteSpace(name) || name.Equals("sqlite", StringComparison.OrdinalIgnoreCase))
        {
            return new(SqlProvider.Sqlite, connectionString ?? $"Data Source={configuration["DB_PATH"] ?? "ma.db"}");
        }

        if (!name.Equals("sqlserver", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Database:Provider is '{name}'. It must be sqlite or sqlserver.");
        }

        return string.IsNullOrWhiteSpace(connectionString)
            ? throw new InvalidOperationException("Database:Provider is sqlserver, so Database:ConnectionString is required.")
            : new(SqlProvider.SqlServer, connectionString);
    }
}
