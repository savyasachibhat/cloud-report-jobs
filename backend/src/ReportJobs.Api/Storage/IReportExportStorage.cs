namespace ReportJobs.Api.Storage;

/// <summary>
/// Saves a report's CSV export somewhere durable and hands back a URL someone can download it
/// from. Two implementations: a local-disk one for dev (no Azure account needed to run this
/// app), and a Blob Storage one for when a connection string is actually configured - see
/// Program.cs for which one gets registered. Milestone 2 of the cloud portfolio.
/// </summary>
public interface IReportExportStorage
{
    /// <summary>Saves the CSV content, returning the blob/file name it was stored under.</summary>
    Task<string> SaveCsvAsync(string blobName, string csvContent, CancellationToken cancellationToken = default);

    /// <summary>
    /// A URL to download the given blob/file - short-lived (e.g. 15 minutes) for the Blob
    /// Storage implementation, since this is generated fresh on every request rather than
    /// stored, matching how a real signed URL is meant to be used.
    /// </summary>
    string GetDownloadUrl(string blobName);
}
