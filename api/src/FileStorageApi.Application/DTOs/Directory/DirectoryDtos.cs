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
    string Type,        // "file" or "directory"
    Guid Id,
    string Name,
    string Path,        // Full path for navigation (e.g. "/photos/vacation")
    long? SizeBytes,    // null for directories
    string? ContentType,// null for directories
    int Version,
    DateTime UpdatedAt
);
