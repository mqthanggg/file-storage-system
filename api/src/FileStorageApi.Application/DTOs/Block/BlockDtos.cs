namespace FileStorageApi.Application.DTOs.Block;

public record CheckBlocksRequest(List<string> Hashes);

public record CheckBlocksResponse(
    List<string> MissingHashes,
    Dictionary<string, string> ExistingBlockIds
);

public record RegisterFileBlocksRequest(
    string BlobName,
    List<BlockSequenceItem> Blocks,
    string? Path = null,
    string? FileName = null
);

public record BlockSequenceItem(string Hash, long SizeBytes, string BlobBlockId, int SequenceNumber);
