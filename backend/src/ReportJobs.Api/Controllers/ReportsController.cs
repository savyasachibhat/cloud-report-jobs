using System.Text;
using Hangfire;
using ReportJobs.Api.Data;
using ReportJobs.Api.Jobs;
using ReportJobs.Api.Models.Dtos;
using ReportJobs.Api.Models.Entities;
using ReportJobs.Api.Storage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ReportJobs.Api.Controllers;

[ApiController]
[Route("api/reports")]
public class ReportsController(AppDbContext db, IBackgroundJobClient jobClient, IReportExportStorage exportStorage, IServiceProvider serviceProvider)
    : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ReportResponse>> Create(CreateReportRequest request)
    {
        var report = new ReportRequest
        {
            ReportType = request.ReportType,
            SimulateFailuresBeforeSuccess = Math.Clamp(request.SimulateFailuresBeforeSuccess, 0, ReportProcessor.MaxAttempts),
        };
        db.ReportRequests.Add(report);
        await db.SaveChangesAsync();

        report.HangfireJobId = jobClient.Enqueue<ReportProcessor>(p => p.ProcessAsync(report.Id));
        await db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = report.Id }, ToResponse(report));
    }

    [HttpPost("schedule")]
    public async Task<ActionResult<ReportResponse>> Schedule(ScheduleReportRequest request)
    {
        var report = new ReportRequest
        {
            ReportType = request.ReportType,
            SimulateFailuresBeforeSuccess = Math.Clamp(request.SimulateFailuresBeforeSuccess, 0, ReportProcessor.MaxAttempts),
        };
        db.ReportRequests.Add(report);
        await db.SaveChangesAsync();

        var delay = request.RunAtUtc - DateTime.UtcNow;
        if (delay < TimeSpan.Zero)
        {
            delay = TimeSpan.Zero;
        }

        report.HangfireJobId = jobClient.Schedule<ReportProcessor>(p => p.ProcessAsync(report.Id), delay);
        await db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = report.Id }, ToResponse(report));
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ReportResponse>>> GetAll()
    {
        var reports = await db.ReportRequests.OrderByDescending(r => r.RequestedAtUtc).Take(50).ToListAsync();
        return reports.Select(ToResponse).ToList();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ReportResponse>> GetById(int id)
    {
        var report = await db.ReportRequests.FindAsync(id);
        return report is null ? NotFound() : ToResponse(report);
    }

    // Cloud portfolio Milestone 2: exports the sales rows behind a completed report as a CSV
    // file in Blob Storage (or a local folder in dev - see IReportExportStorage), and returns a
    // short-lived signed URL to download it. The file itself is only generated once per report
    // (ExportBlobName is cached on the entity) - repeat calls just mint a fresh download link.
    [HttpGet("{id:int}/export")]
    public async Task<ActionResult<ReportExportResponse>> Export(int id, CancellationToken cancellationToken)
    {
        var report = await db.ReportRequests.FindAsync(id);
        if (report is null)
        {
            return NotFound();
        }

        if (report.Status != ReportStatus.Completed)
        {
            return BadRequest(new { error = $"Report {id} is {report.Status}, not Completed - nothing to export yet." });
        }

        if (report.ExportBlobName is null)
        {
            var since = ReportProcessor.GetWindowStart(report.ReportType);
            var sales = await db.Sales.Where(s => s.SoldAtUtc >= since).OrderBy(s => s.SoldAtUtc).ToListAsync(cancellationToken);
            var csv = BuildCsv(sales);

            var blobName = $"report-{report.Id}-{report.ReportType}.csv";
            report.ExportBlobName = await exportStorage.SaveCsvAsync(blobName, csv, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }

        return new ReportExportResponse(exportStorage.GetDownloadUrl(report.ExportBlobName));
    }

    // Only meaningful when LocalDiskReportExportStorage is the registered implementation (local
    // dev, no Blob Storage connection string configured) - in Azure, the signed URL from
    // Export() above points straight at Blob Storage, nobody ever calls this endpoint.
    [HttpGet("exports/{blobName}")]
    public IActionResult DownloadLocalExport(string blobName)
    {
        var localStorage = serviceProvider.GetService<LocalDiskReportExportStorage>();
        if (localStorage is null)
        {
            return NotFound(new { error = "Local export downloads are only available when Blob Storage isn't configured." });
        }

        var path = localStorage.GetLocalFilePath(blobName);
        return System.IO.File.Exists(path) ? PhysicalFile(path, "text/csv", blobName) : NotFound();
    }

    private static string BuildCsv(IReadOnlyList<Sale> sales)
    {
        var sb = new StringBuilder();
        sb.AppendLine("ProductName,Amount,SoldAtUtc");
        foreach (var sale in sales)
        {
            var productName = sale.ProductName.Contains(',') ? $"\"{sale.ProductName}\"" : sale.ProductName;
            sb.AppendLine($"{productName},{sale.Amount},{sale.SoldAtUtc:O}");
        }

        return sb.ToString();
    }

    private static ReportResponse ToResponse(ReportRequest r) => new(
        r.Id, r.ReportType.ToString(), r.Status.ToString(), r.RequestedAtUtc, r.StartedAtUtc, r.CompletedAtUtc,
        r.AttemptCount, r.SimulateFailuresBeforeSuccess, r.ResultSummary, r.ErrorMessage, r.TriggeredByRecurringJob);
}
