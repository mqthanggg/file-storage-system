using FileStorageApi.Application.DTOs.Block;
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
    private readonly IBlockRepository _blockRepository;
    private readonly IBlobStorageService _blobStorageService;
    private readonly ISasTokenService _sasTokenService;
    private readonly IExtensionService _extensionService;
    private readonly ICacheService _cacheService;
    private readonly IUnitOfWork _unitOfWork;

    public FileService(
        IContainerRepository containerRepository,
        IDirectoryRepository directoryRepository,
        IFileRepository fileRepository,
        IBlockRepository blockRepository,
        IBlobStorageService blobStorageService,
        ISasTokenService sasTokenService,
        IExtensionService extensionService,
        ICacheService cacheService,
        IUnitOfWork unitOfWork)
    {
        _containerRepository = containerRepository;
        _directoryRepository = directoryRepository;
        _fileRepository = fileRepository;
        _blockRepository = blockRepository;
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

    public async Task<CheckBlocksResponse> CheckBlocksAsync(Guid userId, CheckBlocksRequest request)
    {
        var existingMap = await _blockRepository.GetExistingHashesAsync(request.Hashes);

        var missingHashes = new List<string>();
        var existingBlockIds = new Dictionary<string, string>();

        foreach (var hash in request.Hashes)
        {
            if (existingMap.TryGetValue(hash, out var blockId))
            {
                existingBlockIds[hash] = blockId;
            }
            else
            {
                missingHashes.Add(hash);
            }
        }

        return new CheckBlocksResponse(missingHashes, existingBlockIds);
    }

    public async Task<List<string>> GetFileBlockHashesAsync(Guid userId, string path)
    {
        var container = await GetUserContainerAsync(userId);
        var cleanPath = path.StartsWith('/') ? path.Substring(1) : path;

        var lastSlash = cleanPath.LastIndexOf('/');
        string dirPath = lastSlash >= 0 ? "/" + cleanPath.Substring(0, lastSlash) : "/";
        string fileName = lastSlash >= 0 ? cleanPath.Substring(lastSlash + 1) : cleanPath;

        var file = await _fileRepository.GetByPathAndNameAsync(container.Id, dirPath, fileName);
        if (file == null)
        {
            return new List<string>();
        }

        var blockHashes = await _blockRepository.GetFileBlockHashesAsync(file.Id);
        if (blockHashes.Count == 0 && file.SizeBytes > 0)
        {
            blockHashes = await IndexLegacyFileBlocksAsync(container.ContainerName, file);
        }

        return blockHashes;
    }

    private async Task<List<string>> IndexLegacyFileBlocksAsync(string containerName, FileItem file)
    {
        try
        {
            using var stream = await _blobStorageService.OpenReadStreamAsync(containerName, file.BlobName);
            if (stream == null)
            {
                return new List<string>();
            }

            using var memoryStream = new MemoryStream();
            await stream.CopyToAsync(memoryStream);
            byte[] bytes = memoryStream.ToArray();

            var chunks = FileStorageApi.Application.Common.FastCdcEngine.ChunkBuffer(bytes);
            var blockHashes = new List<string>();
            var newBlocks = new List<Block>();
            var fileBlocks = new List<FileBlock>();

            for (int seq = 0; seq < chunks.Count; seq++)
            {
                var c = chunks[seq];
                string hashHex = c.HashHex;
                string base64BlockId = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(hashHex.Substring(0, 32)));
                blockHashes.Add(hashHex);

                var existingMap = await _blockRepository.GetBlocksByHashesAsync(new List<string> { hashHex });
                Block block;
                if (existingMap.TryGetValue(hashHex, out var existingBlock))
                {
                    block = existingBlock;
                }
                else
                {
                    block = new Block
                    {
                        Id = Guid.CreateVersion7(),
                        Hash = hashHex,
                        SizeBytes = c.Size,
                        BlobBlockId = base64BlockId,
                        CreatedAt = DateTime.UtcNow
                    };
                    newBlocks.Add(block);
                }

                fileBlocks.Add(new FileBlock
                {
                    FileId = file.Id,
                    BlockId = block.Id,
                    SequenceNumber = seq
                });
            }

            await _unitOfWork.BeginTransactionAsync();
            try
            {
                if (newBlocks.Count > 0)
                {
                    await _blockRepository.AddBlocksAsync(newBlocks);
                }
                await _blockRepository.AddFileBlocksAsync(fileBlocks);
                await _unitOfWork.CommitAsync();
            }
            catch
            {
                await _unitOfWork.RollbackAsync();
            }

            return blockHashes;
        }
        catch
        {
            return new List<string>();
        }
    }

    public async Task RegisterFileBlocksAsync(Guid userId, RegisterFileBlocksRequest request)
    {
        var container = await GetUserContainerAsync(userId);

        FileItem? file = null;
        if (!string.IsNullOrWhiteSpace(request.BlobName))
        {
            file = await _fileRepository.GetByBlobNameAsync(container.Id, request.BlobName);
        }

        // Older clients and uploads that were registered through the
        // display-path flow may not have a usable blob name yet. Resolve the
        // same file by path/name as a safe fallback within this user's
        // container.
        if (file == null && !string.IsNullOrWhiteSpace(request.Path) && !string.IsNullOrWhiteSpace(request.FileName))
        {
            var candidatePath = request.Path.Trim();
            var candidateName = request.FileName.Trim();
            var normalizedPath = candidatePath.TrimEnd('/');
            var lastSlash = normalizedPath.LastIndexOf('/');

            if (lastSlash >= 0 && string.Equals(normalizedPath[(lastSlash + 1)..], candidateName, StringComparison.Ordinal))
            {
                candidatePath = lastSlash == 0 ? "/" : normalizedPath[..lastSlash];
            }

            if (!candidatePath.StartsWith('/'))
            {
                candidatePath = "/" + candidatePath;
            }

            file = await _fileRepository.GetByPathAndNameAsync(container.Id, candidatePath, candidateName);
        }

        if (file == null)
        {
            throw new NotFoundException($"File with blob name '{request.BlobName}' or path/name '{request.Path}/{request.FileName}' not found.");
        }

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var existingBlocksMap = await _blockRepository.GetBlocksByHashesAsync(request.Blocks.Select(b => b.Hash).ToList());

            var newBlocks = new List<Block>();
            var fileBlocks = new List<FileBlock>();

            foreach (var item in request.Blocks)
            {
                Block block;
                if (existingBlocksMap.TryGetValue(item.Hash, out var existingBlock))
                {
                    block = existingBlock;
                }
                else
                {
                    block = new Block
                    {
                        Id = Guid.CreateVersion7(),
                        Hash = item.Hash,
                        SizeBytes = item.SizeBytes,
                        BlobBlockId = item.BlobBlockId,
                        CreatedAt = DateTime.UtcNow
                    };
                    newBlocks.Add(block);
                }

                fileBlocks.Add(new FileBlock
                {
                    FileId = file.Id,
                    BlockId = block.Id,
                    SequenceNumber = item.SequenceNumber
                });
            }

            if (newBlocks.Count > 0)
            {
                await _blockRepository.AddBlocksAsync(newBlocks);
            }

            await _blockRepository.DeleteFileBlocksAsync(file.Id);
            await _blockRepository.AddFileBlocksAsync(fileBlocks);
            await _unitOfWork.CommitAsync();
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

    public async Task ResolveConflictAsync(Guid userId, ResolveConflictRequest request)
    {
        var container = await GetUserContainerAsync(userId);
        var conflictFile = await _fileRepository.GetByIdAsync(request.ConflictFileId);
        if (conflictFile == null || conflictFile.ContainerId != container.Id)
        {
            throw new NotFoundException("Conflict file not found.");
        }

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            if (string.Equals(request.Action, "KeepConflict", StringComparison.OrdinalIgnoreCase))
            {
                int conflictIdx = conflictFile.DisplayName.IndexOf(" (Conflict ");
                string origName = conflictIdx > 0 ? conflictFile.DisplayName.Substring(0, conflictIdx) + Path.GetExtension(conflictFile.DisplayName) : conflictFile.DisplayName;

                var origFile = await _fileRepository.GetByPathAndNameAsync(container.Id, conflictFile.Path, origName);
                if (origFile != null)
                {
                    origFile.BlobName = conflictFile.BlobName;
                    origFile.SizeBytes = conflictFile.SizeBytes;
                    origFile.Version += 1;
                    origFile.UpdatedAt = DateTime.UtcNow;
                    await _fileRepository.UpdateAsync(origFile);
                }

                await _fileRepository.DeleteAsync(conflictFile);
            }
            else if (string.Equals(request.Action, "KeepPrimary", StringComparison.OrdinalIgnoreCase))
            {
                await _blobStorageService.DeleteBlobAsync(container.ContainerName, conflictFile.BlobName);
                await _fileRepository.DeleteAsync(conflictFile);
            }
            else if (string.Equals(request.Action, "KeepBoth", StringComparison.OrdinalIgnoreCase))
            {
                conflictFile.IsConflict = false;
                conflictFile.UpdatedAt = DateTime.UtcNow;
                await _fileRepository.UpdateAsync(conflictFile);
            }

            await _unitOfWork.CommitAsync();
            await _cacheService.InvalidateDirectoryAsync(container.Id, conflictFile.ParentDirectoryId);
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task ResolveConflictGroupAsync(Guid userId, ResolveConflictGroupRequest request)
    {
        if (!string.Equals(request.AcceptedVersion, "LOCAL", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(request.AcceptedVersion, "CLOUD", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(request.AcceptedVersion, "BOTH", StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException("AcceptedVersion must be LOCAL, CLOUD, or BOTH.");
        }

        var container = await GetUserContainerAsync(userId);
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var conflictFiles = await _fileRepository.GetByConflictGroupIdAsync(container.Id, request.ConflictGroupId);
            if (conflictFiles.Count == 0)
            {
                throw new NotFoundException("Conflict group not found.");
            }

            if (string.Equals(request.AcceptedVersion, "BOTH", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var file in conflictFiles)
                {
                    file.IsConflict = false;
                    file.ConflictGroupId = null;
                    file.ConflictType = null;
                    file.OriginalFileName = null;
                    file.UpdatedAt = DateTime.UtcNow;
                    await _fileRepository.UpdateAsync(file);
                }
            }
            else
            {
                // Prefer the explicit metadata, but retain compatibility with
                // conflict rows created before ConflictType was persisted.
                var accepted = conflictFiles.FirstOrDefault(f =>
                    string.Equals(f.ConflictType, request.AcceptedVersion, StringComparison.OrdinalIgnoreCase))
                    ?? conflictFiles.FirstOrDefault(f =>
                        f.DisplayName.Contains($"Conflict {request.AcceptedVersion}", StringComparison.OrdinalIgnoreCase))
                    ?? conflictFiles.First();

                var originalName = accepted.OriginalFileName ?? ExtractOriginalName(accepted.DisplayName);

                // The original cloud file remains in the database while the
                // two conflict copies are uploaded. It occupies the unique
                // (container, path, display_name) key, so it must be removed
                // before the accepted conflict copy can be promoted.
                var existingPrimary = await _fileRepository.GetWithLockAsync(container.Id, accepted.Path, originalName);
                var rejectedFiles = conflictFiles
                    .Where(f => f.Id != accepted.Id)
                    .ToList();

                if (existingPrimary != null
                    && existingPrimary.Id != accepted.Id
                    && rejectedFiles.All(f => f.Id != existingPrimary.Id))
                {
                    rejectedFiles.Add(existingPrimary);
                }

                foreach (var rejected in rejectedFiles)
                {
                    if (!string.IsNullOrWhiteSpace(rejected.BlobName))
                    {
                        await _blobStorageService.DeleteBlobAsync(container.ContainerName, rejected.BlobName);
                    }
                    await _fileRepository.DeleteAsync(rejected);
                }

                // Flush the deletes inside the active transaction before
                // changing the accepted row's unique display name. This
                // prevents PostgreSQL from reporting a transient 409 unique
                // constraint violation during the promotion.
                await _unitOfWork.SaveChangesAsync();

                accepted.DisplayName = originalName;
                accepted.IsConflict = false;
                accepted.ConflictGroupId = null;
                accepted.ConflictType = null;
                accepted.OriginalFileName = null;
                accepted.Version += 1;
                accepted.UpdatedAt = DateTime.UtcNow;
                await _fileRepository.UpdateAsync(accepted);
            }

            await _unitOfWork.CommitAsync();
            await _cacheService.InvalidateDirectoryAsync(container.Id, conflictFiles.First().ParentDirectoryId);
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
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
