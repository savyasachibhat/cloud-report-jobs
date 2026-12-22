using System.Text;
using Azure.Storage.Blobs;
using Azure.Storage.Sas;
using Microsoft.Extensions.Options;

namespace ReportJobs.Api.Storage;

/// <summary>
/// The real Blob Storage implementation - registered instead of <see cref="LocalDiskReportExportStorage"/>
/// once a connection string is configured (see Program.cs). Not reachable/testable until the
/// cloud portfolio's Milestone 2 Azure resources actually exist.
/// </summary>
public class AzureBlobReportExportStorage : IReportExportStorage
{
    private readonly BlobContainerClient _container;
    private readonly ReportExportOptions _options;

    public AzureBlobReportExportStorage(BlobServiceClient blobServiceClient, IOptions<ReportExportOptions> options)
    {
        _options = options.Value;
        _container = blobServiceClient.GetBlobContainerClient(_options.BlobContainerName);
    }

    public async Task<string> SaveCsvAsync(string blobName, string csvContent, CancellationToken cancellationToken = default)
    {
        await _container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        var blob = _container.GetBlobClient(blobName);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csvContent));
        await blob.UploadAsync(stream, overwrite: true, cancellationToken: cancellationToken);
        return blobName;
    }

    public string GetDownloadUrl(string blobName)
    {
        var blob = _container.GetBlobClient(blobName);

        if (!blob.CanGenerateSasUri)
        {
            // False when the BlobServiceClient was built from a URI + Managed Identity instead
            // of a connection string with an account key - that's the Milestone 5 upgrade (a
            // user-delegation SAS, no stored account key at all). Until then this needs a full
            // connection string.
            throw new InvalidOperationException(
                "Can't generate a SAS URL because the BlobServiceClient wasn't built with an account key. " +
                "See Program.cs - this implementation needs a full connection string until Milestone 5's " +
                "Managed Identity upgrade.");
        }

        var sasBuilder = new BlobSasBuilder
        {
            BlobContainerName = _container.Name,
            BlobName = blobName,
            Resource = "b",
            ExpiresOn = DateTimeOffset.UtcNow.Add(_options.SignedUrlLifetime),
        };
        sasBuilder.SetPermissions(BlobSasPermissions.Read);

        return blob.GenerateSasUri(sasBuilder).ToString();
    }
}
