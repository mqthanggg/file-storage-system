namespace FileStorageApi.Application.Interfaces;

public interface ICacheService
{
    Task<string?> GetDirectoryListingAsync(Guid containerId, Guid directoryId);
    Task SetDirectoryListingAsync(Guid containerId, Guid directoryId, string serializedData);
    Task InvalidateDirectoryAsync(Guid containerId, Guid directoryId);
    Task InvalidateDirectoryTreeAsync(Guid containerId, Guid directoryId);
}
