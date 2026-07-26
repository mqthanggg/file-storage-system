namespace FileStorageApi.Domain.Entities;

public class DirectoryItem
{
    public Guid Id { get; set; }
    public Guid ContainerId { get; set; }
    public Guid OwnerId { get; set; }
    public Guid? ParentDirectoryId { get; set; }
    public string Path { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string BlobPrefix { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Container Container { get; set; } = null!;
    public User Owner { get; set; } = null!;
    public DirectoryItem? ParentDirectory { get; set; }
    public ICollection<DirectoryItem> SubDirectories { get; set; } = new List<DirectoryItem>();
    public ICollection<FileItem> Files { get; set; } = new List<FileItem>();
}
