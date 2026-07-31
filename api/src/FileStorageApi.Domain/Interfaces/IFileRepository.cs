using FileStorageApi.Domain.Entities;

namespace FileStorageApi.Domain.Interfaces;

public interface IFileRepository
{
    Task<FileItem?> GetByIdAsync(Guid id);
    Task<FileItem?> GetByPathAndNameAsync(Guid containerId, string path, string displayName);
    Task<FileItem?> GetByBlobNameAsync(Guid containerId, string blobName);
    Task<List<FileItem>> GetByConflictGroupIdAsync(Guid containerId, Guid conflictGroupId);
    Task<List<FileItem>> GetChildFilesAsync(Guid containerId, Guid parentDirectoryId);
    Task<List<FileItem>> GetByPathsWithLockAsync(Guid containerId, List<(string ParentPath, string DisplayName)> targets);
    Task<FileItem?> GetWithLockAsync(Guid containerId, string path, string displayName);
    Task<List<FileItem>> GetDescendantFilesWithLockAsync(Guid containerId, string pathPrefix);
    Task<FileItem> CreateAsync(FileItem file);
    Task<FileItem> UpsertByBlobNameAsync(FileItem file);
    Task UpdateAsync(FileItem file);
    Task DeleteAsync(FileItem file);
    Task DeleteRangeAsync(IEnumerable<FileItem> files);
}
