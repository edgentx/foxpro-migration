using System.Globalization;
using System.Text;
using FoxPro.Domain.Qr86_26;
using FoxPro.Ports;

namespace FoxPro.Api;

/// <summary>
/// Standalone execution: run a module from a scheduler with no HTTP server.
/// </summary>
/// <remarks>
/// <para>
/// The RFQ asks for batch and on-demand execution of the same logic. Two entry
/// points calling one domain method is the way to get that without the two
/// drifting: <c>POST /api/qr86_26/run</c> and
/// <c>dotnet FoxPro.Api.dll --run QR86_26 --out ./out</c> execute the same code
/// through the same adapters, so a nightly job and an interactive call cannot
/// produce different numbers.
/// </para>
/// <para>
/// Output is CSV with the PRG's column headers in the PRG's order. The FoxPro
/// job writes its CSV through MAKE_CSV, whose source was not supplied, so
/// quoting, number format and row order are this program's own and have not been
/// compared with the file the job writes today.
/// </para>
/// </remarks>
public static class BatchRunner
{
    public static bool WasRequested(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Contains("--run", StringComparer.Ordinal);
    }

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(args);

        var module = ValueOf(args, "--run") ?? string.Empty;
        var outDir = ValueOf(args, "--out") ?? ".";

        if (!string.Equals(module, "QR86_26", StringComparison.OrdinalIgnoreCase))
        {
            await Console.Error.WriteLineAsync(
                $"{module}: no source was supplied for this module, so there is nothing to run. "
                + "QR86_26 is the only module whose FoxPro source was attached to the RFQ. "
                + "GET /api/modules lists the full inventory and each module's state.")
                .ConfigureAwait(false);
            return 2;
        }

        using var scope = services.CreateScope();
        var journal = scope.ServiceProvider.GetRequiredService<IJournalLineSource>();
        var programs = scope.ServiceProvider.GetRequiredService<ICapitalProgramSource>();

        var result = Qr86_26Module.Run(
            await journal.JournalLinesAsync(CancellationToken.None).ConfigureAwait(false),
            await programs.ProgramLinesAsync(CancellationToken.None).ConfigureAwait(false));

        Directory.CreateDirectory(outDir);
        var pathA = Path.Combine(outDir, "qr86_26a.csv");
        var pathB = Path.Combine(outDir, "qr86_26b.csv");

        await File.WriteAllTextAsync(pathA, TableACsv(result.TableA), Encoding.UTF8).ConfigureAwait(false);
        await File.WriteAllTextAsync(pathB, TableBCsv(result.TableB), Encoding.UTF8).ConfigureAwait(false);

        Console.WriteLine($"qr86_26a: {result.TableA.Count} rows -> {pathA}");
        Console.WriteLine($"qr86_26b: {result.TableB.Count} rows -> {pathB}");
        foreach (var d in result.Diagnostics)
        {
            Console.WriteLine($"diagnostic: {d}");
        }

        return 0;
    }

    static string TableACsv(IReadOnlyList<Qr86_26aRow> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("flag,accept,appgrp,mpc,dept,actnum,level,ytd_lvl1,ytd_lvl2,ytd_lvl3,ytd_lvl4,level1,level2,level3,level4");
        foreach (var r in rows)
        {
            sb.Append(Csv(r.Flag)).Append(',')
                .Append(Csv(r.Accept)).Append(',')
                .Append(Csv(r.AppGrp)).Append(',')
                .Append(Csv(r.Mpc)).Append(',')
                .Append(Csv(r.Dept)).Append(',')
                .Append(Csv(r.ActNum)).Append(',')
                .Append(r.Level.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(Money(r.YtdLvl1)).Append(',')
                .Append(Money(r.YtdLvl2)).Append(',')
                .Append(Money(r.YtdLvl3)).Append(',')
                .Append(Money(r.YtdLvl4)).Append(',')
                .Append(Money(r.Level1)).Append(',')
                .Append(Money(r.Level2)).Append(',')
                .Append(Money(r.Level3)).Append(',')
                .Append(Money(r.Level4)).AppendLine();
        }

        return sb.ToString();
    }

    static string TableBCsv(IReadOnlyList<Qr86_26bRow> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("flag,no_budget,appgrp,mpc,dept,actnum,level,level1,level2,level3,level4,encumber,expended,unexpended");
        foreach (var r in rows)
        {
            sb.Append(Csv(r.Flag)).Append(',')
                .Append(Csv(r.NoBudget)).Append(',')
                .Append(Csv(r.AppGrp)).Append(',')
                .Append(Csv(r.Mpc)).Append(',')
                .Append(Csv(r.Dept)).Append(',')
                .Append(Csv(r.ActNum)).Append(',')
                .Append(r.Level.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(Money(r.Level1)).Append(',')
                .Append(Money(r.Level2)).Append(',')
                .Append(Money(r.Level3)).Append(',')
                .Append(Money(r.Level4)).Append(',')
                .Append(Money(r.Encumber)).Append(',')
                .Append(Money(r.Expended)).Append(',')
                .Append(Money(r.Unexpended)).AppendLine();
        }

        return sb.ToString();
    }

    static string Money(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);

    static string Csv(string v) =>
        v.Contains(',', StringComparison.Ordinal) || v.Contains('"', StringComparison.Ordinal)
            ? $"\"{v.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : v;

    static string? ValueOf(string[] args, string flag)
    {
        var i = Array.IndexOf(args, flag);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
