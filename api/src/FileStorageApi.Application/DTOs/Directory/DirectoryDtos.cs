namespace FileStorageApi.Application.DTOs.Directory;

public record CreateDirectoryRequest(string Path, string Name);

public record RenameDirectoryRequest(string Path, string Name);

public record DirectoryListingResponse(
    Guid DirectoryId,
    string Path,
    string Name,
    List<DirectoryListingItem> Children
);

public record DirectoryListingItem(
    string Type,
    Guid? Id,
    string? Name,
    string? Path,
    long? SizeBytes,
    string? ContentType,
    int? Version,
    DateTime? UpdatedAt,
    bool IsConflict = false,
    Guid? ConflictGroupId = null,
    string? OriginalFileName = null,
    ConflictVersionItem? LocalVersion = null,
    ConflictVersionItem? CloudVersion = null
);

public record ConflictVersionItem(
    Guid Id,
    string Name,
    long SizeBytes,
    string ContentType,
    int Version,
    DateTime UpdatedAt
);
