using FileStorageApi.Application.DTOs.File;
using FileStorageApi.Application.Interfaces;
using FileStorageApi.Domain.Entities;
using FileStorageApi.Domain.Exceptions;
using FileStorageApi.Domain.Interfaces;

namespace FileStorageApi.Application.Services;

public class FileService
{
    private readonly IContainerRepository _containerRepository;
    private readonly IDirectoryRepository _directoryRepository;
    private readonly IFileRepository _fileRepository;
    private readonly IBlobStorageService _blobStorageService;
    private readonly ISasTokenService _sasTokenService;
    private readonly IExtensionService _extensionService;
    private readonly ICacheService _cacheService;
    private readonly IUnitOfWork _unitOfWork;

    public FileService(
        IContainerRepository containerRepository,
        IDirectoryRepository directoryRepository,
        IFileRepository fileRepository,
        IBlobStorageService blobStorageService,
        ISasTokenService sasTokenService,
        IExtensionService extensionService,
        ICacheService cacheService,
        IUnitOfWork unitOfWork)
    {
        _containerRepository = containerRepository;
        _directoryRepository = directoryRepository;
        _fileRepository = fileRepository;
        _blobStorageService = blobStorageService;
        _sasTokenService = sasTokenService;
        _extensionService = extensionService;
        _cacheService = cacheService;
        _unitOfWork = unitOfWork;
    }

    public async Task<UploadResponse> GetUploadUrlAsync(Guid userId, UploadRequest request)
    {
        var container = await GetUserContainerAsync(userId);
        var parentDir = await ResolveDirectoryByPathAsync(container.Id, request.Path);

        // Ensure extension part before upload
        var fullFileName = _extensionService.EnsureExtension(request.FileName, request.ContentType);
        var ext = _extensionService.GetExtension(fullFileName) ?? ".bin";

        // Duplicate check in same directory
        var existing = await _fileRepository.GetByPathAndNameAsync(container.Id, parentDir.Path, fullFileName);
        if (existing != null)
        {
            throw new ConflictException($"A file named '{fullFileName}' already exists in path '{parentDir.Path}'.");
        }

        var blobId = Guid.CreateVersion7().ToString();
        var blobName = string.IsNullOrEmpty(parentDir.BlobPrefix)
            ? $"{blobId}{ext}"
            : $"{parentDir.BlobPrefix}/{blobId}{ext}";

        // Generate blob-level SAS for client upload (URL includes /container/blobname)
        var uploadUrl = _sasTokenService.GenerateBlobSas(
            container.ContainerName,
            blobName,
            BlobSasPermissionFlags.Write | BlobSasPermissionFlags.Read
        );

        return new UploadResponse(uploadUrl, blobName);
    }

    public async Task<DownloadResponse> GetDownloadUrlAsync(Guid userId, string path, string displayName)
    {
        var container = await GetUserContainerAsync(userId);
        var file = await _fileRepository.GetByPathAndNameAsync(container.Id, path, displayName);
        if (file == null)
        {
            throw new NotFoundException($"File '{displayName}' at path '{path}' not found.");
        }

        var downloadUrl = _sasTokenService.GenerateBlobSas(
            container.ContainerName,
            file.BlobName,
            BlobSasPermissionFlags.Read,
            file.DisplayName
        );

        return new DownloadResponse(downloadUrl);
    }

    public async Task RenameAsync(Guid userId, RenameFileRequest request)
    {
        var container = await GetUserContainerAsync(userId);

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Lock parent directory first (Scenario C deadlock prevention)
            var parentDirs = await _directoryRepository.GetDescendantDirectoriesWithLockAsync(container.Id, request.Path);
            var parentDir = parentDirs.FirstOrDefault(d => d.Path == request.Path);

            var oldDisplayName = GetFileNameFromPath(request.Path);
            var parentPath = GetParentPath(request.Path);

            if (parentDir == null)
            {
                parentDir = await ResolveDirectoryByPathAsync(container.Id, parentPath);
            }

            var file = await _fileRepository.GetWithLockAsync(container.Id, parentPath, oldDisplayName);
            if (file == null)
            {
                throw new NotFoundException($"File '{oldDisplayName}' at path '{parentPath}' not found.");
            }

            // Version check for Optimistic Concurrency Control
            if (file.Version != request.Version)
            {
                throw new ConflictException($"File '{oldDisplayName}' was modified by another request. Expected version {request.Version}, actual {file.Version}.");
            }

            var duplicate = await _fileRepository.GetByPathAndNameAsync(container.Id, parentPath, request.Name);
            if (duplicate != null && duplicate.Id != file.Id)
            {
                throw new ConflictException($"A file named '{request.Name}' already exists in path '{parentPath}'.");
            }

            file.DisplayName = request.Name;
            file.Version += 1;
            file.UpdatedAt = DateTime.UtcNow;

            await _fileRepository.UpdateAsync(file);
            await _unitOfWork.CommitAsync();

            // Invalidate parent directory cache after commit
            await _cacheService.InvalidateDirectoryAsync(container.Id, parentDir.Id);
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<RewriteFileResponse> GetRewriteUrlAsync(Guid userId, RewriteFileRequest request)
    {
        var container = await GetUserContainerAsync(userId);
        var parentPath = GetParentPath(request.Path);
        var displayName = GetFileNameFromPath(request.Path);

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Lock parent directory first
            var parentDirs = await _directoryRepository.GetDescendantDirectoriesWithLockAsync(container.Id, parentPath);
            var parentDir = parentDirs.FirstOrDefault(d => d.Path == parentPath)

                ?? await ResolveDirectoryByPathAsync(container.Id, parentPath);

            var file = await _fileRepository.GetWithLockAsync(container.Id, parentPath, displayName);
            if (file == null)
            {
                throw new NotFoundException($"File '{displayName}' at path '{parentPath}' not found.");
            }

            if (file.Version != request.Version)
            {
                throw new ConflictException($"File '{displayName}' was modified by another request. Expected version {request.Version}, actual {file.Version}.");
            }

            var uploadUrl = _sasTokenService.GenerateBlobSas(
                container.ContainerName,
                file.BlobName,
                BlobSasPermissionFlags.Write | BlobSasPermissionFlags.Read
            );

            await _unitOfWork.CommitAsync();

            await _cacheService.InvalidateDirectoryAsync(container.Id, parentDir.Id);

            return new RewriteFileResponse(uploadUrl, file.BlobName);
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task DeleteAsync(Guid userId, DeleteFilesRequest request)
    {
        if (request.Paths == null || request.Paths.Count == 0)
        {
            return;
        }

        var container = await GetUserContainerAsync(userId);

        var fileTargets = request.Paths.Select(fullPath =>
        {
            var cleanPath = fullPath.Replace("//", "/");
            var parentPath = GetParentPath(cleanPath);
            var displayName = GetFileNameFromPath(cleanPath);
            return (ParentPath: parentPath, DisplayName: displayName);
        }).ToList();

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // Lock target files in database using (ParentPath, DisplayName)
            var targetFiles = await _fileRepository.GetByPathsWithLockAsync(container.Id, fileTargets);
            if (targetFiles.Count == 0)
            {
                return;
            }

            var blobNames = targetFiles.Select(f => f.BlobName).Where(b => !string.IsNullOrEmpty(b)).ToList();
            if (blobNames.Count > 0)
            {
                await _blobStorageService.DeleteBlobsAsync(container.ContainerName, blobNames);
            }

            var parentDirIds = targetFiles.Select(f => f.ParentDirectoryId).Distinct().ToList();

            await _fileRepository.DeleteRangeAsync(targetFiles);
            await _unitOfWork.CommitAsync();

            // Invalidate parent directory caches after commit
            foreach (var dirId in parentDirIds)
            {
                await _cacheService.InvalidateDirectoryAsync(container.Id, dirId);
            }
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

    private static string GetFileNameFromPath(string path)
    {
        var normalized = path.TrimEnd('/');
        var lastSlash = normalized.LastIndexOf('/');
        return lastSlash < 0 ? normalized : normalized.Substring(lastSlash + 1);
    }
}
