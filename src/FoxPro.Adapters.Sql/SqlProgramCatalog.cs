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

    public IReadOnlyList<ProgramSummary> Search(string? q, int limit)
    {
        limit = Math.Clamp(limit, 1, MaxLimit);

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();

        var filter = string.IsNullOrWhiteSpace(q)
            ? string.Empty
            : "WHERE progname LIKE @q OR program LIKE @q ";

        // ORDER BY is required before the SQL Server form of LimitClause and
        // harmless before SQLite's, so it is unconditional.
        cmd.CommandText = $"SELECT {Columns} FROM qrcap1 {filter}ORDER BY program {LimitClause("@lim")}";

        if (filter.Length > 0)
        {
            AddParameter(cmd, "@q", $"%{q}%");
        }

        AddParameter(cmd, "@lim", limit);

        var rows = new List<ProgramSummary>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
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
}
