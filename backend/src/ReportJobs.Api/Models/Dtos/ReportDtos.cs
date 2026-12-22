using ReportJobs.Api.Models.Entities;

namespace ReportJobs.Api.Models.Dtos;

public record CreateReportRequest(ReportType ReportType, int SimulateFailuresBeforeSuccess = 0);

public record ScheduleReportRequest(ReportType ReportType, DateTime RunAtUtc, int SimulateFailuresBeforeSuccess = 0);

public record ReportResponse(
    int Id,
    string ReportType,
    string Status,
    DateTime RequestedAtUtc,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc,
    int AttemptCount,
    int SimulateFailuresBeforeSuccess,
    string? ResultSummary,
    string? ErrorMessage,
    bool TriggeredByRecurringJob);

public record ReportExportResponse(string DownloadUrl);
