using FileStorageApi.Application.Interfaces;
using FileStorageApi.Domain.Interfaces;
using FileStorageApi.Domain.Entities;

namespace FileStorageApi.Application.Services;

public class CallbackService
{
    private readonly IContainerRepository _containerRepository;
    private readonly IDirectoryRepository _directoryRepository;
    private readonly IFileRepository _fileRepository;
    private readonly ICacheService _cacheService;
    private readonly IUnitOfWork _unitOfWork;

    public CallbackService(
        IContainerRepository containerRepository,
        IDirectoryRepository directoryRepository,
        IFileRepository fileRepository,
        ICacheService cacheService,
        IUnitOfWork unitOfWork)
    {
        _containerRepository = containerRepository;
        _directoryRepository = directoryRepository;
        _fileRepository = fileRepository;
        _cacheService = cacheService;
        _unitOfWork = unitOfWork;
    }

    public async Task ProcessBlobCreatedAsync(string containerName, string blobName, long sizeBytes, string contentType, string? fileName = null)
    {
        // 1. Resolve container by name
        var container = await ResolveContainerByNameAsync(containerName);
        if (container == null)
        {
            return;
        }

        // 2. Parse parent directory prefix and file UUID/extension from blobName
        var lastSlash = blobName.LastIndexOf('/');
        string parentPrefix = lastSlash > 0 ? blobName.Substring(0, lastSlash) : string.Empty;
        string blobFileName = lastSlash > 0 ? blobName.Substring(lastSlash + 1) : blobName;
        string displayName = !string.IsNullOrWhiteSpace(fileName) ? fileName : blobFileName;

        // Resolve parent directory by BlobPrefix
        DirectoryItem? parentDir = null;
        if (string.IsNullOrEmpty(parentPrefix))
        {
            parentDir = await _directoryRepository.GetRootAsync(container.Id);
        }
        else
        {
            var dirs = await _directoryRepository.GetDescendantDirectoriesWithLockAsync(container.Id, "/");
            parentDir = dirs.FirstOrDefault(d => d.BlobPrefix == parentPrefix);
        }

        if (parentDir == null)
        {
            return;
        }

        // 3. Look up existing file by BlobName or (Path, DisplayName) to handle in-place updates vs inserts
        FileItem? existing = null;
        if (!string.IsNullOrWhiteSpace(blobName))
        {
            existing = await _fileRepository.GetByBlobNameAsync(container.Id, blobName);
        }

        if (existing == null && !string.IsNullOrWhiteSpace(displayName))
        {
            existing = await _fileRepository.GetByPathAndNameAsync(container.Id, parentDir.Path, displayName);
        }

        if (existing != null)
        {
            existing.SizeBytes = sizeBytes;
            if (!string.IsNullOrWhiteSpace(contentType))
            {
                existing.ContentType = contentType;
            }
            if (!string.IsNullOrWhiteSpace(blobName))
            {
                existing.BlobName = blobName;
            }
            existing.UpdatedAt = DateTime.UtcNow;
            existing.Version += 1;

            await _fileRepository.UpdateAsync(existing);
        }
        else
        {
            var fileItem = new FileItem
            {
                Id = Guid.CreateVersion7(),
                ContainerId = container.Id,
                OwnerId = container.UserId,
                ParentDirectoryId = parentDir.Id,
                Path = parentDir.Path,
                DisplayName = displayName,
                BlobName = blobName,
                SizeBytes = sizeBytes,
                ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            await _fileRepository.CreateAsync(fileItem);
        }

        await _unitOfWork.SaveChangesAsync();

        // 4. Invalidate parent directory cache
        await _cacheService.InvalidateDirectoryAsync(container.Id, parentDir.Id);
    }

    private async Task<Container?> ResolveContainerByNameAsync(string containerName)
    {
        var name = containerName.StartsWith("$root-")
            ? containerName.Substring(6)
            : (containerName.StartsWith("root-") ? containerName.Substring(5) : string.Empty);

        if (Guid.TryParse(name, out var userId))
        {
            return await _containerRepository.GetByUserIdAsync(userId);
        }
        return null;
    }
}
