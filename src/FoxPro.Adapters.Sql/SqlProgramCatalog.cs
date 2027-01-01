using FoxPro.Ports;

namespace FoxPro.Adapters.Sql;

/// <summary>The QRCAP1 read side: filterable, always bounded.</summary>
public sealed class SqlProgramCatalog : SqlSource, IProgramCatalog
{
    /// <summary>The most rows one search returns.</summary>
    public const int MaxLimit = 200;

    const string Columns = "program, progname, mpc, mpc_name, budget, exptot, enctot";

    public SqlProgramCatalog(string connectionString, SqlProvider provider)
        : base(connectionString, provider)
    {
    }

    public async Task<IReadOnlyList<ProgramSummary>> SearchAsync(string? q, int limit, CancellationToken cancellationToken)
    {
        limit = Math.Clamp(limit, 1, MaxLimit);

        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();

        var filter = string.IsNullOrWhiteSpace(q)
            ? string.Empty
            : @"WHERE UPPER(progname) LIKE UPPER(@q) ESCAPE '\' OR UPPER(program) LIKE UPPER(@q) ESCAPE '\' ";

        // Program codes repeat in the supplied extract, so record order breaks
        // the tie and the same search always returns the same rows.
        cmd.CommandText =
            $"SELECT {Columns} FROM qrcap1 {filter}ORDER BY program, {RecordNumber} {LimitClause("@lim")}";

        if (filter.Length > 0)
        {
            AddParameter(cmd, "@q", $"%{EscapeLike(q!)}%");
        }

        AddParameter(cmd, "@lim", limit);

        var rows = new List<ProgramSummary>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(new ProgramSummary(
                Program: Text(reader["program"]),
                ProgName: Text(reader["progname"]),
                Mpc: Text(reader["mpc"]),
                MpcName: Text(reader["mpc_name"]),
                Budget: NullableNumber(reader["budget"]),
                ExpTot: NullableNumber(reader["exptot"]),
                EncTot: NullableNumber(reader["enctot"])));
        }

        return rows;
    }

    /// <summary>
    /// The caller's text with every LIKE wildcard made literal. The bracket is a
    /// wildcard to SQL Server only; escaping it is harmless to SQLite.
    /// </summary>
    static string EscapeLike(string text) =>
        text.Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal)
            .Replace("[", @"\[", StringComparison.Ordinal);
}
