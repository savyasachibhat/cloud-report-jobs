namespace ReportJobs.Api.Models.Entities;

public class ReportRequest
{
    public int Id { get; set; }
    public ReportType ReportType { get; set; }
    public ReportStatus Status { get; set; } = ReportStatus.Pending;

    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }

    // How many times the failing-on-purpose demo should fail before it's allowed to succeed -
    // 0 means "just run normally". Lets a demo reliably show either "recovered after retries" or
    // "gave up after exhausting retries" instead of depending on random chance.
    public int SimulateFailuresBeforeSuccess { get; set; }
    public int AttemptCount { get; set; }

    public string? ResultSummary { get; set; }
    public string? ErrorMessage { get; set; }

    public bool TriggeredByRecurringJob { get; set; }
    public string? HangfireJobId { get; set; }

    // Set the first time someone exports this report as a CSV (see IReportExportStorage) - the
    // file itself lives in Blob Storage (or a local folder in dev), this just remembers its name
    // so a second export request can be served without re-generating the file.
    public string? ExportBlobName { get; set; }
}
