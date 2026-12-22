namespace ReportJobs.Api.Storage;

public class ReportExportOptions
{
    public const string SectionName = "ReportExport";

    /// <summary>Local-disk folder exports are written to when no Blob Storage connection string is configured.</summary>
    public string LocalDirectory { get; set; } = "App_Data/report-exports";

    /// <summary>Blob container exports are written to once a connection string is configured.</summary>
    public string BlobContainerName { get; set; } = "report-exports";

    /// <summary>How long a generated signed (SAS) download URL stays valid for.</summary>
    public TimeSpan SignedUrlLifetime { get; set; } = TimeSpan.FromMinutes(15);
}
