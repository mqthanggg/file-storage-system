namespace FileStorageApi.Application.Interfaces;

[Flags]
public enum BlobSasPermissionFlags
{
    Read = 1,
    Write = 2,
    Delete = 4,
    List = 8
}

public interface ISasTokenService
{
    string GenerateContainerSas(string containerName, string blobPrefix, BlobSasPermissionFlags permissions);
    string GenerateBlobSas(string containerName, string blobName, BlobSasPermissionFlags permissions, string? contentDispositionFileName = null);
}
