namespace FileStorageApi.Domain.Entities;

public class FileItem
{
    public Guid Id { get; set; }
    public Guid ContainerId { get; set; }
    public Guid OwnerId { get; set; }
    public Guid ParentDirectoryId { get; set; }
    public string Path { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string BlobName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
    public bool IsConflict { get; set; } = false;
    public Guid? ConflictGroupId { get; set; }
    public string? ConflictType { get; set; }
    public string? OriginalFileName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Container Container { get; set; } = null!;
    public User Owner { get; set; } = null!;
    public DirectoryItem ParentDirectory { get; set; } = null!;
    public ICollection<FileBlock> FileBlocks { get; set; } = new List<FileBlock>();
}
