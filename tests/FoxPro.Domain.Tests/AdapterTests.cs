using FoxPro.Adapters.Sql;
using FoxPro.Domain.Modules;
using Xunit;

namespace FoxPro.Domain.Tests;

/// <summary>
/// Adapter tests against the migrated extract. The SQL Server path is tested in
/// FoxPro.SqlServer.Tests, which needs a server.
/// </summary>
public sealed class AdapterTests
{
    static string Conn => $"Data Source={TestData.DatabasePath}";

    [Fact]
    public async Task Journal_adapter_reads_every_line_and_normalizes_the_accept_date()
    {
        var lines = await new SqlJournalLineSource(Conn, SqlProvider.Sqlite).JournalLinesAsync(default);

        Assert.NotEmpty(lines);
        Assert.All(lines, l => Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", l.Accept));

        // A blank character field must read back as empty, never null: the
        // module tests these for emptiness to decide hierarchy depth.
        Assert.All(lines, l => Assert.NotNull(l.AppGrp));
        Assert.All(lines, l => Assert.NotNull(l.Mpc));
    }

    [Fact]
    public async Task Capital_program_adapter_reports_the_missing_mdnum_column_as_null()
    {
        // QRCAP1 as supplied has APPRGRP and MPC but no MDNUM. The adapter must
        // detect that rather than throwing or inventing a value.
        var lines = await new SqlCapitalProgramSource(Conn, SqlProvider.Sqlite).ProgramLinesAsync(default);

        Assert.NotEmpty(lines);
        Assert.All(lines, l => Assert.Null(l.MdNum));
    }

    [Fact]
    public async Task Program_catalog_bounds_the_result_set()
    {
        var catalog = new SqlProgramCatalog(Conn, SqlProvider.Sqlite);

        Assert.Equal(5, (await catalog.SearchAsync(null, 5, default)).Count);

        // Above the ceiling the adapter clamps rather than obeying.
        Assert.True((await catalog.SearchAsync(null, 100_000, default)).Count <= 200);
    }

    [Fact]
    public async Task Program_catalog_filters_and_derives_the_unexpended_balance()
    {
        var rows = await new SqlProgramCatalog(Conn, SqlProvider.Sqlite).SearchAsync("park", 5, default);

        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Equal(
            Math.Round((r.Budget ?? 0m) - (r.ExpTot ?? 0m) - (r.EncTot ?? 0m), 2, MidpointRounding.AwayFromZero),
            r.Unexpended));
    }

    [Fact]
    public void An_empty_connection_string_is_refused_at_construction()
    {
        Assert.Throws<ArgumentException>(() => new SqlJournalLineSource(" ", SqlProvider.Sqlite));
    }
}

/// <summary>The inventory adapter, which is what makes the 199-module claim checkable.</summary>
public sealed class ModuleInventoryTests
{
    static CsvModuleInventory Inventory() => CsvModuleInventory.FromEmbeddedResource();

    [Fact]
    public void The_inventory_carries_all_199_modules_from_the_rfq_spreadsheet()
    {
        Assert.Equal(199, Inventory().All().Count);
    }

    [Fact]
    public void Exactly_one_module_is_migrated_because_exactly_one_prg_was_supplied()
    {
        var modules = Inventory().All();
        var migrated = modules.Where(m => m.Status == ModuleStatus.Migrated).ToList();

        Assert.Single(migrated);
        Assert.Equal("QR86_26", migrated[0].PrgName);
        Assert.Equal(198, modules.Count(m => m.Status == ModuleStatus.AwaitingSource));
    }

    [Fact]
    public void Program_names_are_unique_so_every_module_gets_its_own_endpoint()
    {
        var names = Inventory().All().Select(m => m.PrgName).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Qrcap1_is_awaiting_source_even_though_its_output_table_was_migrated()
    {
        // The distinction the whole deliverable rests on: having a module's
        // OUTPUT is not having its LOGIC.
        var qrcap1 = Inventory().Find("QRCAP1");

        Assert.NotNull(qrcap1);
        Assert.Equal(ModuleStatus.AwaitingSource, qrcap1!.Status);
        Assert.Contains("not implemented", qrcap1.Notes!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Lookup_is_case_insensitive_and_returns_null_for_an_unknown_name()
    {
        Assert.NotNull(Inventory().Find("qr86_26"));
        Assert.Null(Inventory().Find("NOT_A_MODULE"));
    }
}
