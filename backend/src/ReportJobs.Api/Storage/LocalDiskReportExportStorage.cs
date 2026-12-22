using Microsoft.Extensions.Options;

namespace ReportJobs.Api.Storage;

/// <summary>
/// The dev/local-only implementation - writes CSV exports to a folder on disk instead of Blob
/// Storage, so the app runs end-to-end without an Azure account. The download "URL" is a
/// relative path to ReportsController's own export-download endpoint, which just streams the
/// file back - not a real signed URL (there's no concept of expiry here), but it exercises the
/// same code paths (save, then generate a link) that the real Blob implementation does.
/// </summary>
public class LocalDiskReportExportStorage(IWebHostEnvironment environment, IOptions<ReportExportOptions> options)
    : IReportExportStorage
{
    private readonly ReportExportOptions _options = options.Value;

    private string ExportDirectory => Path.Combine(environment.ContentRootPath, _options.LocalDirectory);

    public async Task<string> SaveCsvAsync(string blobName, string csvContent, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(ExportDirectory);
        var path = Path.Combine(ExportDirectory, blobName);
        await File.WriteAllTextAsync(path, csvContent, cancellationToken);
        return blobName;
    }

    public string GetDownloadUrl(string blobName) => $"/api/reports/exports/{Uri.EscapeDataString(blobName)}";

    /// <summary>Used only by the local download endpoint itself - not part of the shared interface, since the Blob implementation doesn't need it (clients download straight from the signed URL).</summary>
    public string GetLocalFilePath(string blobName) => Path.Combine(ExportDirectory, blobName);
}
