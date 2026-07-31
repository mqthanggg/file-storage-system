namespace FileStorageApi.Domain.Entities;

public class Block
{
    public Guid Id { get; set; }
    public string Hash { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string BlobBlockId { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    public ICollection<FileBlock> FileBlocks { get; set; } = new List<FileBlock>();
}
