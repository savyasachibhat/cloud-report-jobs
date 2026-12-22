using System.Net;
using System.Net.Http.Json;
using ReportJobs.Api.Models.Dtos;
using ReportJobs.Api.Models.Entities;
using Xunit;

namespace ReportJobs.Tests.Integration;

// Cloud portfolio Milestone 2. The "Testing" environment never configures a Blob Storage
// connection string (see CustomWebApplicationFactory), so these tests exercise the real
// LocalDiskReportExportStorage implementation end-to-end - not a mock standing in for Blob
// Storage, an actual alternate implementation of the same interface.
public class ReportExportTests : IAsyncLifetime
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new CustomWebApplicationFactory();
        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    // 20s, not 10s: this integration test suite spins up a full Hangfire in-memory server per
    // test (here and in ReportsEndpointsTests), and xUnit runs different test classes'
    // collections in parallel by default - under full-suite load, a report that completes in
    // well under 100ms in isolation can take several seconds to get picked up. Confirmed by
    // running this class alone (no contention) vs. the full suite side by side.
    private async Task<ReportResponse> WaitForTerminalStateAsync(int reportId, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow.Add(timeout);
        while (DateTime.UtcNow < deadline)
        {
            var report = await _client.GetFromJsonAsync<ReportResponse>($"/api/reports/{reportId}");
            if (report!.Status is "Completed" or "Failed")
            {
                return report;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException($"Report {reportId} did not reach a terminal state within {timeout}.");
    }

    private async Task<ReportResponse> CreateCompletedReportAsync()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/reports", new CreateReportRequest(ReportType.DailySummary));
        var created = await createResponse.Content.ReadFromJsonAsync<ReportResponse>();
        return await WaitForTerminalStateAsync(created!.Id, TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task Export_NonCompletedReport_Returns400()
    {
        // Guaranteed to end up Failed (not Completed) - simulating more failures than
        // ReportProcessor.MaxAttempts allows, same pattern as
        // ReportsEndpointsTests.Create_FailsAtLeastMaxAttemptsTimes_EndsUpPermanentlyFailed.
        // Deliberately not asserting on the fleeting Pending/Processing window instead: for a
        // report with nothing simulating failure, completion can happen in under a millisecond,
        // so checking "status right after creation" is a race that depends on exactly how fast
        // Hangfire's worker thread picks the job up - it reliably lost that race in an earlier
        // version of this test. A terminal-but-not-Completed state tests the same branch in
        // Export() deterministically instead.
        var createResponse = await _client.PostAsJsonAsync("/api/reports",
            new CreateReportRequest(ReportType.DailySummary, SimulateFailuresBeforeSuccess: 3));
        var created = await createResponse.Content.ReadFromJsonAsync<ReportResponse>();
        var failed = await WaitForTerminalStateAsync(created!.Id, TimeSpan.FromSeconds(20));
        Assert.Equal("Failed", failed.Status);

        var exportResponse = await _client.GetAsync($"/api/reports/{failed.Id}/export");

        Assert.Equal(HttpStatusCode.BadRequest, exportResponse.StatusCode);
    }

    [Fact]
    public async Task Export_UnknownReport_Returns404()
    {
        var exportResponse = await _client.GetAsync("/api/reports/999999/export");

        Assert.Equal(HttpStatusCode.NotFound, exportResponse.StatusCode);
    }

    [Fact]
    public async Task Export_CompletedReport_ReturnsDownloadUrlThatServesACsv()
    {
        var completed = await CreateCompletedReportAsync();

        var exportResponse = await _client.GetAsync($"/api/reports/{completed.Id}/export");
        exportResponse.EnsureSuccessStatusCode();
        var export = await exportResponse.Content.ReadFromJsonAsync<ReportExportResponse>();

        Assert.False(string.IsNullOrEmpty(export!.DownloadUrl));

        var csvResponse = await _client.GetAsync(export.DownloadUrl);
        csvResponse.EnsureSuccessStatusCode();
        var csv = await csvResponse.Content.ReadAsStringAsync();

        Assert.StartsWith("ProductName,Amount,SoldAtUtc", csv);
    }

    [Fact]
    public async Task Export_CalledTwice_ReturnsTheSameUnderlyingFile()
    {
        var completed = await CreateCompletedReportAsync();

        var first = await (await _client.GetAsync($"/api/reports/{completed.Id}/export")).Content.ReadFromJsonAsync<ReportExportResponse>();
        var second = await (await _client.GetAsync($"/api/reports/{completed.Id}/export")).Content.ReadFromJsonAsync<ReportExportResponse>();

        Assert.Equal(first!.DownloadUrl, second!.DownloadUrl);
    }
}
