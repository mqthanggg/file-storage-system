using FileStorageApi.Domain.Entities;
using FileStorageApi.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FileStorageApi.Infrastructure.Data.Repositories;

public class FileRepository : IFileRepository
{
    private readonly AppDbContext _context;

    public FileRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<FileItem?> GetByIdAsync(Guid id)
    {
        return await _context.Files.FirstOrDefaultAsync(f => f.Id == id);
    }

    public async Task<FileItem?> GetByPathAndNameAsync(Guid containerId, string path, string displayName)
    {
        return await _context.Files
            .FirstOrDefaultAsync(f => f.ContainerId == containerId && f.Path == path && f.DisplayName == displayName);
    }

    public async Task<FileItem?> GetByBlobNameAsync(Guid containerId, string blobName)
    {
        return await _context.Files
            .FirstOrDefaultAsync(f => f.ContainerId == containerId && f.BlobName == blobName);
    }

    public async Task<List<FileItem>> GetByConflictGroupIdAsync(Guid containerId, Guid conflictGroupId)
    {
        var sql = @"
            SELECT * FROM files
            WHERE container_id = {0}
              AND conflict_group_id = {1}
            ORDER BY conflict_type ASC, id ASC
            FOR UPDATE";

        return await _context.Files
            .FromSqlRaw(sql, containerId, conflictGroupId)
            .ToListAsync();
    }

    public async Task<List<FileItem>> GetChildFilesAsync(Guid containerId, Guid parentDirectoryId)
    {
        return await _context.Files
            .Where(f => f.ContainerId == containerId && f.ParentDirectoryId == parentDirectoryId)
            .OrderBy(f => f.DisplayName)
            .ToListAsync();
    }

    public async Task<List<FileItem>> GetByPathsWithLockAsync(Guid containerId, List<(string ParentPath, string DisplayName)> targets)
    {
        var sortedTargets = targets
            .OrderBy(t => t.ParentPath)
            .ThenBy(t => t.DisplayName)
            .ToList();

        var result = new List<FileItem>();

        foreach (var target in sortedTargets)
        {
            var sql = @"
                SELECT * FROM files
                WHERE container_id = {0}
                  AND path = {1}
                  AND display_name = {2}
                FOR UPDATE";

            var item = await _context.Files
                .FromSqlRaw(sql, containerId, target.ParentPath, target.DisplayName)
                .FirstOrDefaultAsync();

            if (item != null)
            {
                result.Add(item);
            }
        }

        return result;
    }

    public async Task<FileItem?> GetWithLockAsync(Guid containerId, string path, string displayName)
    {
        var sql = @"
            SELECT * FROM files
            WHERE container_id = {0}
              AND path = {1}
              AND display_name = {2}
            FOR UPDATE";

        return await _context.Files
            .FromSqlRaw(sql, containerId, path, displayName)
            .FirstOrDefaultAsync();
    }

    public async Task<List<FileItem>> GetDescendantFilesWithLockAsync(Guid containerId, string pathPrefix)
    {
        var sql = @"
            SELECT * FROM files
            WHERE container_id = {0}
              AND (path = {1} OR path LIKE {2})
            ORDER BY path ASC
            FOR UPDATE";

        var likePattern = pathPrefix.EndsWith('/') ? pathPrefix + "%" : pathPrefix + "/%";

        return await _context.Files
            .FromSqlRaw(sql, containerId, pathPrefix, likePattern)
            .ToListAsync();
    }

    public async Task<FileItem> CreateAsync(FileItem file)
    {
        await _context.Files.AddAsync(file);
        return file;
    }

    public async Task<FileItem> UpsertByBlobNameAsync(FileItem file)
    {
        var existing = await _context.Files
            .FirstOrDefaultAsync(f => f.ContainerId == file.ContainerId && f.BlobName == file.BlobName);

        if (existing != null)
        {
            existing.SizeBytes = file.SizeBytes;
            existing.ContentType = file.ContentType;
            existing.UpdatedAt = DateTime.UtcNow;
            existing.Version += 1;
            _context.Files.Update(existing);
            return existing;
        }
        else
        {
            await _context.Files.AddAsync(file);
            return file;
        }
    }

    public Task UpdateAsync(FileItem file)
    {
        _context.Files.Update(file);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(FileItem file)
    {
        _context.Files.Remove(file);
        return Task.CompletedTask;
    }

    public Task DeleteRangeAsync(IEnumerable<FileItem> files)
    {
        _context.Files.RemoveRange(files);
        return Task.CompletedTask;
    }
}
