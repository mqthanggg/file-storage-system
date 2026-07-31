using System.Text.Json;
using FileStorageApi.Application.DTOs.Directory;
using FileStorageApi.Application.Interfaces;
using FileStorageApi.Domain.Interfaces;
using FileStorageApi.Domain.Entities;
using FileStorageApi.Domain.Exceptions;

namespace FileStorageApi.Application.Services;

public class DirectoryService
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IContainerRepository _containerRepository;
    private readonly IDirectoryRepository _directoryRepository;
    private readonly IFileRepository _fileRepository;
    private readonly IBlobStorageService _blobStorageService;
    private readonly ICacheService _cacheService;
    private readonly IUnitOfWork _unitOfWork;

    public DirectoryService(
        IContainerRepository containerRepository,
        IDirectoryRepository directoryRepository,
        IFileRepository fileRepository,
        IBlobStorageService blobStorageService,
        ICacheService cacheService,
        IUnitOfWork unitOfWork)
    {
        _containerRepository = containerRepository;
        _directoryRepository = directoryRepository;
        _fileRepository = fileRepository;
        _blobStorageService = blobStorageService;
        _cacheService = cacheService;
        _unitOfWork = unitOfWork;
    }

    public async Task CreateAsync(Guid userId, CreateDirectoryRequest request)
    {
        var container = await GetUserContainerAsync(userId);
        var parentDir = await ResolveDirectoryByPathAsync(container.Id, request.Path);

        var existing = await _directoryRepository.GetByPathAsync(container.Id, request.Path, request.Name);
        if (existing != null)
        {
            throw new ConflictException($"Directory '{request.Name}' already exists at '{request.Path}'.");
        }

        var dirId = Guid.CreateVersion7();
        var dirUuid = dirId.ToString();
        var blobPrefix = string.IsNullOrEmpty(parentDir.BlobPrefix)
            ? dirUuid
            : $"{parentDir.BlobPrefix}/{dirUuid}";

        var newDir = new DirectoryItem
        {
            Id = dirId,
            ContainerId = container.Id,
            OwnerId = userId,
            ParentDirectoryId = parentDir.Id,
            Path = request.Path == "/" ? $"/{request.Name}" : $"{request.Path}/{request.Name}",
            Name = request.Name,
            BlobPrefix = blobPrefix,
            Version = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        await _directoryRepository.CreateAsync(newDir);
        await _unitOfWork.SaveChangesAsync();

        // Invalidate parent directory cache
        await _cacheService.InvalidateDirectoryAsync(container.Id, parentDir.Id);
    }

    public async Task<DirectoryListingResponse> ListAsync(Guid userId, string path)
    {
        var container = await GetUserContainerAsync(userId);
        var dir = await ResolveDirectoryByPathAsync(container.Id, path);

        // 1. Check Redis Cache first
        var cachedJson = await _cacheService.GetDirectoryListingAsync(container.Id, dir.Id);
        if (!string.IsNullOrEmpty(cachedJson))
        {
            try
            {
                var cachedResponse = JsonSerializer.Deserialize<DirectoryListingResponse>(cachedJson, _jsonOptions);
                if (cachedResponse != null)
                {
                    return cachedResponse;
                }
            }
            catch
            {
                // Ignore deserialization error, fall through to DB
            }
        }

        // 2. Query DB on cache miss
        var subDirs = await _directoryRepository.GetChildDirectoriesAsync(container.Id, dir.Id);
        var files = await _fileRepository.GetChildFilesAsync(container.Id, dir.Id);

        var children = new List<DirectoryListingItem>();

        foreach (var sub in subDirs)
        {
            children.Add(new DirectoryListingItem(
                Type: "directory",
                Id: sub.Id,
                Name: sub.Name,
                Path: sub.Path,
                SizeBytes: null,
                ContentType: null,
                Version: sub.Version,
                UpdatedAt: sub.UpdatedAt
            ));
        }

        var normalFiles = files.Where(f => !f.IsConflict || f.ConflictGroupId == null);
        foreach (var f in normalFiles)
        {
            children.Add(new DirectoryListingItem(
                Type: "file",
                Id: f.Id,
                Name: f.DisplayName,
                Path: dir.Path,
                SizeBytes: f.SizeBytes,
                ContentType: f.ContentType,
                Version: f.Version,
                UpdatedAt: f.UpdatedAt,
                IsConflict: false
            ));
        }

        var conflictGroups = files
            .Where(f => f.IsConflict && f.ConflictGroupId != null)
            .GroupBy(f => f.ConflictGroupId!.Value);

        foreach (var group in conflictGroups)
        {
            var first = group.First();
            var originalName = first.OriginalFileName ?? ExtractOriginalName(first.DisplayName);
            var local = group.FirstOrDefault(f => string.Equals(f.ConflictType, "LOCAL", StringComparison.OrdinalIgnoreCase));
            var cloud = group.FirstOrDefault(f => string.Equals(f.ConflictType, "CLOUD", StringComparison.OrdinalIgnoreCase));

            children.Add(new DirectoryListingItem(
                Type: "conflict_pair",
                Id: null,
                Name: originalName,
                Path: dir.Path,
                SizeBytes: null,
                ContentType: null,
                Version: null,
                UpdatedAt: group.Max(f => f.UpdatedAt),
                IsConflict: true,
                ConflictGroupId: group.Key,
                OriginalFileName: originalName,
                LocalVersion: local == null ? null : new ConflictVersionItem(local.Id, local.DisplayName, local.SizeBytes, local.ContentType, local.Version, local.UpdatedAt),
                CloudVersion: cloud == null ? null : new ConflictVersionItem(cloud.Id, cloud.DisplayName, cloud.SizeBytes, cloud.ContentType, cloud.Version, cloud.UpdatedAt)
            ));
        }

        var response = new DirectoryListingResponse(
            DirectoryId: dir.Id,
            Path: dir.Path,
            Name: dir.Name,
            Children: children
        );

        // 3. Store in Redis Cache
        var jsonToCache = JsonSerializer.Serialize(response, _jsonOptions);
        await _cacheService.SetDirectoryListingAsync(container.Id, dir.Id, jsonToCache);

        return response;
    }

    public async Task RenameAsync(Guid userId, RenameDirectoryRequest request)
    {
        var container = await GetUserContainerAsync(userId);

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Rule: Lock directories before files, sorted by path ASC
            var lockedDirs = await _directoryRepository.GetDescendantDirectoriesWithLockAsync(container.Id, request.Path);
            if (lockedDirs.Count == 0)
            {
                throw new NotFoundException($"Directory at path '{request.Path}' not found.");
            }

            var lockedFiles = await _fileRepository.GetDescendantFilesWithLockAsync(container.Id, request.Path);

            var targetDir = lockedDirs.First(d => d.Path == request.Path);
            var parentPath = GetParentPath(request.Path);
            var parentDir = await ResolveDirectoryByPathAsync(container.Id, parentPath);

            var newPath = parentPath == "/" ? $"/{request.Name}" : $"{parentPath}/{request.Name}";
            var oldPathPrefix = request.Path;

            // Cascade path update across all locked directories
            foreach (var d in lockedDirs)
            {
                if (d.Path == oldPathPrefix)
                {
                    d.Path = newPath;
                    d.Name = request.Name;
                }
                else if (d.Path.StartsWith(oldPathPrefix + "/"))
                {
                    d.Path = newPath + d.Path.Substring(oldPathPrefix.Length);
                }
                d.Version += 1;
                d.UpdatedAt = DateTime.UtcNow;
                await _directoryRepository.UpdateAsync(d);
            }

            // Cascade path update across all locked files
            foreach (var f in lockedFiles)
            {
                if (f.Path.StartsWith(oldPathPrefix + "/"))
                {
                    f.Path = newPath + f.Path.Substring(oldPathPrefix.Length);
                }
                else if (f.Path == oldPathPrefix)
                {
                    f.Path = newPath;
                }
                f.Version += 1;
                f.UpdatedAt = DateTime.UtcNow;
                await _fileRepository.UpdateAsync(f);
            }

            await _unitOfWork.CommitAsync();

            // Invalidate cache after DB commit
            await _cacheService.InvalidateDirectoryAsync(container.Id, targetDir.Id);
            await _cacheService.InvalidateDirectoryAsync(container.Id, parentDir.Id);
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task DeleteAsync(Guid userId, string path)
    {
        if (path == "/")
        {
            throw new ValidationException("Cannot delete root directory.");
        }

        var container = await GetUserContainerAsync(userId);

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Rule 1 & 2: Lock directories before files, ORDER BY path ASC
            var lockedDirs = await _directoryRepository.GetDescendantDirectoriesWithLockAsync(container.Id, path);
            if (lockedDirs.Count == 0)
            {
                throw new NotFoundException($"Directory at path '{path}' not found.");
            }

            var lockedFiles = await _fileRepository.GetDescendantFilesWithLockAsync(container.Id, path);

            var parentPath = GetParentPath(path);
            var parentDir = await ResolveDirectoryByPathAsync(container.Id, parentPath);

            // Collect Azure blob names for deletion
            var blobNames = lockedFiles.Select(f => f.BlobName).Where(b => !string.IsNullOrEmpty(b)).ToList();

            if (blobNames.Count > 0)
            {
                await _blobStorageService.DeleteBlobsAsync(container.ContainerName, blobNames);
            }

            await _fileRepository.DeleteRangeAsync(lockedFiles);
            await _directoryRepository.DeleteRangeAsync(lockedDirs);

            await _unitOfWork.CommitAsync();

            // Invalidate cache tree after DB commit
            await _cacheService.InvalidateDirectoryTreeAsync(container.Id, container.Id);
            await _cacheService.InvalidateDirectoryAsync(container.Id, parentDir.Id);
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    private async Task<Container> GetUserContainerAsync(Guid userId)
    {
        var container = await _containerRepository.GetByUserIdAsync(userId);
        if (container == null)
        {
            throw new NotFoundException("User storage container is not initialized. Please call /v1/api/init first.");
        }
        return container;
    }

    private async Task<DirectoryItem> ResolveDirectoryByPathAsync(Guid containerId, string path)
    {
        if (path == "/" || string.IsNullOrEmpty(path))
        {
            var root = await _directoryRepository.GetRootAsync(containerId);
            if (root == null)
            {
                throw new NotFoundException("Root directory not found for container.");
            }
            return root;
        }

        var normalizedPath = path.TrimEnd('/');
        var lastSlash = normalizedPath.LastIndexOf('/');
        var parentPath = lastSlash <= 0 ? "/" : normalizedPath.Substring(0, lastSlash);
        var dirName = normalizedPath.Substring(lastSlash + 1);

        var dir = await _directoryRepository.GetByPathAsync(containerId, parentPath, dirName);
        if (dir == null)
        {
            var allDescendants = await _directoryRepository.GetDescendantDirectoriesWithLockAsync(containerId, normalizedPath);
            dir = allDescendants.FirstOrDefault(d => d.Path == normalizedPath);
        }

        if (dir == null)
        {
            throw new NotFoundException($"Directory at path '{path}' not found.");
        }

        return dir;
    }

    private static string GetParentPath(string path)
    {
        var normalized = path.TrimEnd('/');
        var lastSlash = normalized.LastIndexOf('/');
        if (lastSlash <= 0) return "/";
        return normalized.Substring(0, lastSlash);
    }

    private static string ExtractOriginalName(string displayName)
    {
        var extension = Path.GetExtension(displayName);
        var stem = Path.GetFileNameWithoutExtension(displayName);
        var markerIndex = stem.IndexOf(" (Conflict ", StringComparison.OrdinalIgnoreCase);

        return markerIndex > 0
            ? stem[..markerIndex] + extension
            : displayName;
    }
}
