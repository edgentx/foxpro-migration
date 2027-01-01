using FoxPro.Domain.Qr86_26;
using FoxPro.Ports;

namespace FoxPro.Adapters.Sql;

/// <summary>
/// Extracts QRCAP1 budget lines for the module's no-budget pass.
/// </summary>
/// <remarks>
/// The PRG reads three columns here: APPRGRP, MPC and MDNUM. The extract
/// supplied with the RFQ has the first two and not the third, so the adapter
/// probes for MDNUM and reports its absence to the domain as a null rather than
/// inventing a value or failing the whole run. The domain then skips exactly
/// the one pass that needed it and says so in the result's diagnostics. When
/// the Commonwealth points this at a QRCAP1 that has the column, the pass runs
/// with no code change.
/// </remarks>
public sealed class SqlCapitalProgramSource : SqlSource, ICapitalProgramSource
{
    const string WithMdNum = """
        SELECT apprgrp, mpc, mdnum
        FROM qrcap1
        """;

    const string WithoutMdNum = """
        SELECT apprgrp, mpc
        FROM qrcap1
        """;

    public SqlCapitalProgramSource(string connectionString, SqlProvider provider)
        : base(connectionString, provider)
    {
    }

    public async Task<IReadOnlyList<CapitalProgramLine>> ProgramLinesAsync(CancellationToken cancellationToken)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var hasMdNum = await ColumnExistsAsync(conn, "qrcap1", "mdnum", cancellationToken).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"{(hasMdNum ? WithMdNum : WithoutMdNum)} ORDER BY {RecordNumber}";

        var rows = new List<CapitalProgramLine>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(new CapitalProgramLine(
                AppGrp: Text(reader["apprgrp"]),
                Mpc: Text(reader["mpc"]),
                MdNum: hasMdNum ? Text(reader["mdnum"]) : null));
        }

        return rows;
    }
}
