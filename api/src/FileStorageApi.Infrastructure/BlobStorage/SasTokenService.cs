using System.Text;
using Azure.Storage.Blobs;
using Azure.Storage.Sas;
using FileStorageApi.Application.Interfaces;

namespace FileStorageApi.Infrastructure.BlobStorage;

public class SasTokenService : ISasTokenService
{
    private readonly BlobServiceClient _blobServiceClient;
    private readonly int _expiryMinutes;
    private readonly string? _publicHost;

    public SasTokenService(BlobServiceClient blobServiceClient)
    {
        _blobServiceClient = blobServiceClient;
        var envExpiry = Environment.GetEnvironmentVariable("SAS_EXPIRY_MINUTES");
        _expiryMinutes = int.TryParse(envExpiry, out var parsed) ? parsed : 15;
        _publicHost = Environment.GetEnvironmentVariable("AZURE_STORAGE_PUBLIC_HOST");
    }

    public string GenerateContainerSas(string containerName, string blobPrefix, BlobSasPermissionFlags permissions)
    {
        var containerClient = _blobServiceClient.GetBlobContainerClient(containerName);

        var sasBuilder = new BlobSasBuilder
        {
            BlobContainerName = containerName,
            Resource = "c",
            StartsOn = DateTimeOffset.UtcNow.AddMinutes(-5),
            ExpiresOn = DateTimeOffset.UtcNow.AddMinutes(_expiryMinutes)
        };

        SetContainerPermissions(sasBuilder, permissions);

        var sasUri = containerClient.GenerateSasUri(sasBuilder);
        return FormatSasUrl(sasUri.ToString());
    }

    public string GenerateBlobSas(string containerName, string blobName, BlobSasPermissionFlags permissions, string? contentDispositionFileName = null)
    {
        var containerClient = _blobServiceClient.GetBlobContainerClient(containerName);
        var blobClient = containerClient.GetBlobClient(blobName);

        var sasBuilder = new BlobSasBuilder
        {
            BlobContainerName = containerName,
            BlobName = blobName,
            Resource = "b",
            StartsOn = DateTimeOffset.UtcNow.AddMinutes(-5),
            ExpiresOn = DateTimeOffset.UtcNow.AddMinutes(_expiryMinutes)
        };

        if (!string.IsNullOrWhiteSpace(contentDispositionFileName))
        {
            var asciiName = SanitizeAsciiFilename(contentDispositionFileName);
            var encodedFileName = Uri.EscapeDataString(contentDispositionFileName);
            sasBuilder.ContentDisposition = $"attachment; filename=\"{asciiName}\"; filename*=UTF-8''{encodedFileName}";
        }

        SetBlobPermissions(sasBuilder, permissions);

        var sasUri = blobClient.GenerateSasUri(sasBuilder);
        return FormatSasUrl(sasUri.ToString());
    }

    private string FormatSasUrl(string rawUrl)
    {
        if (rawUrl.Contains("://azurite:10000/"))
        {
            var targetHost = !string.IsNullOrEmpty(_publicHost) ? _publicHost : "127.0.0.1:10000";
            return rawUrl.Replace("://azurite:10000/", $"://{targetHost}/");
        }
        return rawUrl;
    }

    private static void SetContainerPermissions(BlobSasBuilder builder, BlobSasPermissionFlags flags)
    {
        var containerPermissions = (BlobContainerSasPermissions)0;

        if (flags.HasFlag(BlobSasPermissionFlags.Read))
            containerPermissions |= BlobContainerSasPermissions.Read;
        if (flags.HasFlag(BlobSasPermissionFlags.Write))
            containerPermissions |= BlobContainerSasPermissions.Write;
        if (flags.HasFlag(BlobSasPermissionFlags.Delete))
            containerPermissions |= BlobContainerSasPermissions.Delete;
        if (flags.HasFlag(BlobSasPermissionFlags.List))
            containerPermissions |= BlobContainerSasPermissions.List;

        builder.SetPermissions(containerPermissions);
    }

    private static void SetBlobPermissions(BlobSasBuilder builder, BlobSasPermissionFlags flags)
    {
        var blobPermissions = (BlobSasPermissions)0;

        if (flags.HasFlag(BlobSasPermissionFlags.Read))
            blobPermissions |= BlobSasPermissions.Read;
        if (flags.HasFlag(BlobSasPermissionFlags.Write))
            blobPermissions |= BlobSasPermissions.Write;
        if (flags.HasFlag(BlobSasPermissionFlags.Delete))
            blobPermissions |= BlobSasPermissions.Delete;

        builder.SetPermissions(blobPermissions);
    }

    private static string SanitizeAsciiFilename(string fileName)
    {
        var ascii = new StringBuilder();
        foreach (char c in fileName)
        {
            if (c <= 127 && c >= 32 && c != '"' && c != '\\')
            {
                ascii.Append(c);
            }
            else
            {
                ascii.Append('_');
            }
        }
        return ascii.ToString();
    }
}
