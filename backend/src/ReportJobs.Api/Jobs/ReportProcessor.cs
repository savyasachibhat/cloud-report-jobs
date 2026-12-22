using ReportJobs.Api.Data;
using ReportJobs.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace ReportJobs.Api.Jobs;

// The one place that actually runs a report. Hangfire creates a fresh instance (and DI scope)
// per job execution, so constructor injection here works the same as in a controller.
public class ReportProcessor(AppDbContext db)
{
    // Ours, not Hangfire's - how many times OUR code lets a report fail on purpose before giving
    // up for good. AutomaticRetry's own Attempts is set well above this on purpose: Hangfire's
    // retry is just the mechanism that re-runs this method after a delay; deciding when a report
    // is permanently failed (and recording that) is this class's job, not Hangfire's.
    public const int MaxAttempts = 3;

    public async Task ProcessAsync(int reportId)
    {
        var report = await db.ReportRequests.FindAsync(reportId)
            ?? throw new InvalidOperationException($"Report {reportId} not found.");

        await RunAsync(report);
    }

    // The recurring job's entry point - creates its own ReportRequest row every time it fires,
    // rather than operating on one a caller already created. Worth knowing: if this ever needed
    // a retry (it doesn't simulate failure, so in practice it won't), a naive retry would create
    // a second row for the same run - recurring jobs that write data need to be designed for
    // that, which is a real background-jobs discussion this demo doesn't solve, just surfaces.
    public async Task RunDailySummaryAsync()
    {
        var report = new ReportRequest { ReportType = ReportType.DailySummary, TriggeredByRecurringJob = true };
        db.ReportRequests.Add(report);
        await db.SaveChangesAsync();

        await RunAsync(report);
    }

    private async Task RunAsync(ReportRequest report)
    {
        report.AttemptCount++;
        report.Status = ReportStatus.Processing;
        report.StartedAtUtc ??= DateTime.UtcNow;
        await db.SaveChangesAsync();

        if (report.AttemptCount <= report.SimulateFailuresBeforeSuccess)
        {
            if (report.AttemptCount >= MaxAttempts)
            {
                report.Status = ReportStatus.Failed;
                report.ErrorMessage = $"Gave up after {MaxAttempts} attempts (simulated transient failure).";
                report.CompletedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync();

                // No exception here on purpose - we've already recorded the permanent failure
                // ourselves. Throwing again would just make Hangfire retry a report we've already
                // given up on.
                return;
            }

            report.ErrorMessage = $"Attempt {report.AttemptCount} failed on purpose (simulated transient failure) - retrying.";
            await db.SaveChangesAsync();
            throw new TransientReportException(report.ErrorMessage);
        }

        report.ResultSummary = await BuildSummaryAsync(report.ReportType);
        report.Status = ReportStatus.Completed;
        report.CompletedAtUtc = DateTime.UtcNow;
        report.ErrorMessage = null;
        await db.SaveChangesAsync();
    }

    // Shared with ReportsController's CSV export endpoint, so an export covers exactly the same
    // window the summary text describes.
    public static DateTime GetWindowStart(ReportType type) =>
        type == ReportType.DailySummary ? DateTime.UtcNow.AddDays(-1) : DateTime.UtcNow.AddDays(-7);

    private async Task<string> BuildSummaryAsync(ReportType type)
    {
        var since = GetWindowStart(type);
        var sales = await db.Sales.Where(s => s.SoldAtUtc >= since).ToListAsync();

        var total = sales.Sum(s => s.Amount);
        var topProduct = sales
            .GroupBy(s => s.ProductName)
            .Select(g => new { Name = g.Key, Total = g.Sum(s => s.Amount) })
            .OrderByDescending(g => g.Total)
            .FirstOrDefault();

        return $"{sales.Count} sales totaling {total:C} since {since:yyyy-MM-dd}. " +
            (topProduct is null ? "No top product." : $"Top product: {topProduct.Name} ({topProduct.Total:C}).");
    }
}
