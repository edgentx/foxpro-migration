using FoxPro.Domain.Qr86_26;
using FoxPro.Ports;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FoxPro.Api.Tests;

/// <summary>A caller that goes away stops the reads made for it.</summary>
public sealed class CancellationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("GET", "/api/modules/QR86_26/run")]
    [InlineData("POST", "/api/qr86_26/run")]
    [InlineData("GET", "/api/qr86_26/table-a")]
    [InlineData("GET", "/api/qr86_26/table-b")]
    [InlineData("GET", "/api/qr86_26/cap-movement")]
    public async Task A_report_stops_reading_either_table_when_its_caller_goes_away(string method, string path)
    {
        await AssertStopsAsync(method, path, (services, slow) => services.AddSingleton<IJournalLineSource>(slow));
        await AssertStopsAsync(method, path, (services, slow) => services.AddSingleton<ICapitalProgramSource>(slow));
    }

    [Fact]
    public async Task Health_stops_reading_when_its_caller_goes_away() =>
        await AssertStopsAsync("GET", "/api/health", (services, slow) => services.AddSingleton<IJournalLineSource>(slow));

    [Fact]
    public async Task A_program_search_stops_when_its_caller_goes_away() =>
        await AssertStopsAsync("GET", "/api/qrcap1/programs", (services, slow) => services.AddSingleton<IProgramCatalog>(slow));

    async Task AssertStopsAsync(string method, string path, Action<IServiceCollection, SlowSource> register)
    {
        var slow = new SlowSource();
        using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => register(s, slow)));
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        using var caller = new CancellationTokenSource();

        var response = host.CreateClient().SendAsync(request, caller.Token);
        await slow.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => response);
        Assert.True(await slow.Stopped.Task, $"{method} {path}: the read went on after the caller had gone");
    }

    /// <summary>A database that takes five seconds, and says whether it was told to stop.</summary>
    sealed class SlowSource : IJournalLineSource, ICapitalProgramSource, IProgramCatalog
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<bool> Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IReadOnlyList<JournalLine>> JournalLinesAsync(CancellationToken cancellationToken) =>
            ReadAsync<JournalLine>(cancellationToken);

        public Task<IReadOnlyList<CapitalProgramLine>> ProgramLinesAsync(CancellationToken cancellationToken) =>
            ReadAsync<CapitalProgramLine>(cancellationToken);

        public Task<IReadOnlyList<ProgramSummary>> SearchAsync(string? q, int limit, CancellationToken cancellationToken) =>
            ReadAsync<ProgramSummary>(cancellationToken);

        async Task<IReadOnlyList<T>> ReadAsync<T>(CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
                Stopped.TrySetResult(false);
                return [];
            }
            catch (OperationCanceledException)
            {
                Stopped.TrySetResult(true);
                throw;
            }
        }
    }
}
