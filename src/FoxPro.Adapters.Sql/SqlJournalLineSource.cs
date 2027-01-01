using FoxPro.Domain.Qr86_26;
using FoxPro.Ports;

namespace FoxPro.Adapters.Sql;

/// <summary>
/// Extracts X86_26 journal lines from SQL, in record order.
/// </summary>
/// <remarks>
/// The projection names every column the module reads and nothing else. That is
/// not micro-optimization: an explicit column list is what makes a schema change
/// on the Commonwealth's side fail here, loudly, in the adapter, instead of
/// arriving in the domain as a silently absent field.
/// </remarks>
public sealed class SqlJournalLineSource : SqlSource, IJournalLineSource
{
    const string Sql = """
        SELECT lineamt, incdec, mdnum, actnum, level0, app_grp, mpc, accept
        FROM x86_26
        """;

    public SqlJournalLineSource(string connectionString, SqlProvider provider)
        : base(connectionString, provider)
    {
    }

    public async Task<IReadOnlyList<JournalLine>> JournalLinesAsync(CancellationToken cancellationToken)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"{Sql} ORDER BY {RecordNumber}";

        var rows = new List<JournalLine>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(new JournalLine(
                LineAmt: Number(reader["lineamt"]),
                IncDec: Integer(reader["incdec"]),
                MdNum: Text(reader["mdnum"]),
                ActNum: Text(reader["actnum"]),
                Level0: Integer(reader["level0"]),
                AppGrp: Text(reader["app_grp"]),
                Mpc: Text(reader["mpc"]),
                Accept: IsoDate(reader["accept"])));
        }

        return rows;
    }
}
