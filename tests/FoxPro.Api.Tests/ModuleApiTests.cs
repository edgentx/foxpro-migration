using System.Globalization;
using System.Net;
using FoxPro.TestSupport;
using Xunit;

namespace FoxPro.Api.Tests;

/// <summary>The inventory, the per-module run links, and QR86_26 end to end.</summary>
public sealed class ModuleApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Health_reports_what_the_adapters_read()
    {
        var response = await _client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.JsonAsync();
        Assert.Equal("ok", body.GetProperty("status").GetString());
        Assert.Equal("sqlite", body.GetProperty("provider").GetString());
        Assert.Equal(1038, body.GetProperty("journal_lines").GetInt32());
    }

    [Fact]
    public async Task Inventory_reports_199_modules_1_migrated_198_awaiting_source()
    {
        var body = await (await _client.GetAsync("/api/modules")).JsonAsync();

        Assert.Equal(199, body.GetProperty("total").GetInt32());
        Assert.Equal(1, body.GetProperty("migrated").GetInt32());
        Assert.Equal(198, body.GetProperty("awaiting_source").GetInt32());
        Assert.Equal(199, body.GetProperty("modules").GetArrayLength());
    }

    [Fact]
    public async Task An_untranslated_module_answers_501_as_a_problem_document()
    {
        var problem = await (await _client.GetAsync("/api/modules/QRCAP2B/run")).AssertProblemAsync(HttpStatusCode.NotImplemented);

        Assert.Equal("QRCAP2B.PRG", problem.GetProperty("required_artifact").GetString());
        Assert.Equal("awaiting-source", problem.GetProperty("module_status").GetString());
        Assert.Equal("/api/modules/QRCAP2B/run", problem.GetProperty("instance").GetString());
    }

    [Fact]
    public async Task An_unknown_module_answers_404_as_a_problem_document() =>
        await (await _client.GetAsync("/api/modules/NOT_A_MODULE")).AssertProblemAsync(HttpStatusCode.NotFound);

    /// <summary>
    /// The inventory publishes one link per module. Follow every one of them the
    /// way a reader would, with GET: the migrated module runs, the rest say 501.
    /// </summary>
    [Fact]
    public async Task Every_run_link_in_the_inventory_answers_as_its_status_says()
    {
        var inventory = await (await _client.GetAsync("/api/modules")).JsonAsync();

        foreach (var module in inventory.GetProperty("modules").EnumerateArray())
        {
            var link = module.GetProperty("endpoint").GetString();
            var expected = module.GetProperty("status").GetString() == "migrated"
                ? HttpStatusCode.OK
                : HttpStatusCode.NotImplemented;

            var response = await _client.GetAsync(link);
            Assert.True(expected == response.StatusCode, $"GET {link}: expected {(int)expected}, got {(int)response.StatusCode}");
        }
    }

    [Theory]
    [InlineData("GET", "/api/modules/QR86_26/run")]
    [InlineData("POST", "/api/qr86_26/run")]
    public async Task Qr86_26_runs_and_returns_its_summary(string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.JsonAsync();
        Assert.Equal("QR86_26", body.GetProperty("module").GetString());
        Assert.Equal(1038, body.GetProperty("journal_lines_read").GetInt32());
        Assert.Equal(5655, body.GetProperty("budget_lines_read").GetInt32());
        Assert.Equal(GoldenFile.TableA.Count, body.GetProperty("qr86_26a_rows").GetInt32());
        Assert.Equal(GoldenFile.TableB.Count, body.GetProperty("qr86_26b_rows").GetInt32());
    }

    [Fact]
    public async Task Both_tables_over_http_match_the_golden_file()
    {
        var a = await (await _client.GetAsync("/api/qr86_26/table-a?limit=5000")).JsonAsync();
        var b = await (await _client.GetAsync("/api/qr86_26/table-b?limit=5000")).JsonAsync();

        Assert.Equal(GoldenFile.TableA, GoldenFile.Rows(a.GetProperty("rows"), GoldenFile.TableAColumns));
        Assert.Equal(GoldenFile.TableB, GoldenFile.Rows(b.GetProperty("rows"), GoldenFile.TableBColumns));
    }

    /// <summary>The batch entry point writes the same rows, in the PRG's column order.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("de-DE")]
    public async Task The_batch_run_writes_the_golden_rows_as_csv_whatever_the_culture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        var folder = Directory.CreateTempSubdirectory("qr86_26-");
        try
        {
            var exit = await BatchRunner.RunAsync(factory.Services, ["--run", "QR86_26", "--out", folder.FullName]);

            Assert.Equal(0, exit);
            AssertCsv(Path.Combine(folder.FullName, "qr86_26a.csv"), GoldenFile.TableAColumns, GoldenFile.TableA);
            AssertCsv(Path.Combine(folder.FullName, "qr86_26b.csv"), GoldenFile.TableBColumns, GoldenFile.TableB);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task The_batch_run_refuses_a_module_with_no_source() =>
        Assert.Equal(2, await BatchRunner.RunAsync(factory.Services, ["--run", "QRCAP2B"]));

    static void AssertCsv(string path, string[] columns, IReadOnlyList<string> golden)
    {
        var lines = File.ReadAllLines(path);
        Assert.Equal(string.Join(',', columns), lines[0]);

        // No key value in this extract holds a comma or a quote, so the golden
        // row with commas for bars is the exact line the writer must produce.
        Assert.Equal(golden.Select(r => r.Replace('|', ',')), lines.Skip(1));
    }
}
