using FileStorageApi.Domain.Entities;
using FileStorageApi.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FileStorageApi.Infrastructure.Data.Repositories;

public class DirectoryRepository : IDirectoryRepository
{
    private readonly AppDbContext _context;

    public DirectoryRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<DirectoryItem?> GetByIdAsync(Guid id)
    {
        return await _context.Directories.FirstOrDefaultAsync(d => d.Id == id);
    }

    public async Task<DirectoryItem?> GetByPathAsync(Guid containerId, string path, string name)
    {
        return await _context.Directories
            .FirstOrDefaultAsync(d => d.ContainerId == containerId && d.Path == path && d.Name == name);
    }

    public async Task<DirectoryItem?> GetRootAsync(Guid containerId)
    {
        return await _context.Directories
            .FirstOrDefaultAsync(d => d.ContainerId == containerId && d.ParentDirectoryId == null);
    }

    public async Task<List<DirectoryItem>> GetChildDirectoriesAsync(Guid containerId, Guid parentDirectoryId)
    {
        return await _context.Directories
            .Where(d => d.ContainerId == containerId && d.ParentDirectoryId == parentDirectoryId)
            .OrderBy(d => d.Name)
            .ToListAsync();
    }

    public async Task<List<DirectoryItem>> GetDescendantDirectoriesWithLockAsync(Guid containerId, string pathPrefix)
    {
        // Enforce hierarchical lock ordering: ORDER BY path ASC FOR UPDATE
        var sql = @"
            SELECT * FROM directories
            WHERE container_id = {0}
              AND (path = {1} OR path LIKE {2})
            ORDER BY path ASC
            FOR UPDATE";

        var likePattern = pathPrefix.EndsWith('/') ? pathPrefix + "%" : pathPrefix + "/%";

        return await _context.Directories
            .FromSqlRaw(sql, containerId, pathPrefix, likePattern)
            .ToListAsync();
    }

    public async Task<DirectoryItem> CreateAsync(DirectoryItem directory)
    {
        await _context.Directories.AddAsync(directory);
        return directory;
    }

    public Task UpdateAsync(DirectoryItem directory)
    {
        _context.Directories.Update(directory);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(DirectoryItem directory)
    {
        _context.Directories.Remove(directory);
        return Task.CompletedTask;
    }

    public Task DeleteRangeAsync(IEnumerable<DirectoryItem> directories)
    {
        _context.Directories.RemoveRange(directories);
        return Task.CompletedTask;
    }
}
