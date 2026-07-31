using FileStorageApi.Domain.Entities;

namespace FileStorageApi.Domain.Interfaces;

public interface IBlockRepository
{
    Task<Dictionary<string, string>> GetExistingHashesAsync(List<string> hashes);
    Task<Dictionary<string, Block>> GetBlocksByHashesAsync(List<string> hashes);
    Task AddBlocksAsync(List<Block> blocks);
    Task AddFileBlocksAsync(List<FileBlock> fileBlocks);
    Task DeleteFileBlocksAsync(Guid fileId);
    Task<List<string>> GetFileBlockHashesAsync(Guid fileId);
}
