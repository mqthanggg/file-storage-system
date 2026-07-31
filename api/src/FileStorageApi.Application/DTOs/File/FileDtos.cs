namespace FileStorageApi.Application.DTOs.File;

public record UploadRequest(
    string Path,
    string FileName,
    string? ContentType,
    bool IsConflict = false,
    Guid? ConflictGroupId = null,
    string? ConflictType = null,
    string? OriginalFileName = null);

public record UploadResponse(string UploadUrl, string BlobName);

public record DownloadResponse(string DownloadUrl);

public record RenameFileRequest(string Path, string Name, int Version);

public record RewriteFileRequest(string Path, int Version);

public record RewriteFileResponse(string UploadUrl, string BlobName);

public record DeleteFilesRequest(List<string> Paths);

public record ResolveConflictRequest(Guid ConflictFileId, string Action);

public record ResolveConflictGroupRequest(Guid ConflictGroupId, string AcceptedVersion);
