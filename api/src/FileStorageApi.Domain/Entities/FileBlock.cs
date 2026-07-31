namespace FileStorageApi.Domain.Entities;

public class FileBlock
{
    public Guid FileId { get; set; }
    public Guid BlockId { get; set; }
    public int SequenceNumber { get; set; }

    public FileItem File { get; set; } = null!;
    public Block Block { get; set; } = null!;
}
