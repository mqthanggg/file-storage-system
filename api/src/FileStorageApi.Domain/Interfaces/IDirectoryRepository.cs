using FileStorageApi.Domain.Entities;

namespace FileStorageApi.Domain.Interfaces;

public interface IDirectoryRepository
{
    Task<DirectoryItem?> GetByIdAsync(Guid id);
    Task<DirectoryItem?> GetByPathAsync(Guid containerId, string path, string name);
    Task<DirectoryItem?> GetRootAsync(Guid containerId);
    Task<List<DirectoryItem>> GetChildDirectoriesAsync(Guid containerId, Guid parentDirectoryId);
    Task<List<DirectoryItem>> GetDescendantDirectoriesWithLockAsync(Guid containerId, string pathPrefix);
    Task<DirectoryItem> CreateAsync(DirectoryItem directory);
    Task UpdateAsync(DirectoryItem directory);
    Task DeleteAsync(DirectoryItem directory);
    Task DeleteRangeAsync(IEnumerable<DirectoryItem> directories);
}
