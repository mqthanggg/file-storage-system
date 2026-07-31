namespace FileStorageApi.Application.Interfaces;

public interface IBlobStorageService
{
    Task CreateContainerAsync(string containerName);
    Task DeleteBlobAsync(string containerName, string blobName);
    Task DeleteBlobsAsync(string containerName, IEnumerable<string> blobNames);
    Task<List<string>> ListBlobsByPrefixAsync(string containerName, string prefix);
    Task<Stream?> OpenReadStreamAsync(string containerName, string blobName);
}
