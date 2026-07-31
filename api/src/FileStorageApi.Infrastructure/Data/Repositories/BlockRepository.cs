using FileStorageApi.Domain.Entities;
using FileStorageApi.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FileStorageApi.Infrastructure.Data.Repositories;

public class BlockRepository : IBlockRepository
{
    private readonly AppDbContext _context;

    public BlockRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Dictionary<string, string>> GetExistingHashesAsync(List<string> hashes)
    {
        var existing = await _context.Blocks
            .Where(b => hashes.Contains(b.Hash))
            .Select(b => new { b.Hash, b.BlobBlockId })
            .ToListAsync();

        return existing.ToDictionary(x => x.Hash, x => x.BlobBlockId);
    }

    public async Task<Dictionary<string, Block>> GetBlocksByHashesAsync(List<string> hashes)
    {
        var existing = await _context.Blocks
            .Where(b => hashes.Contains(b.Hash))
            .ToListAsync();

        return existing.ToDictionary(b => b.Hash, b => b);
    }

    public async Task AddBlocksAsync(List<Block> blocks)
    {
        await _context.Blocks.AddRangeAsync(blocks);
    }

    public async Task AddFileBlocksAsync(List<FileBlock> fileBlocks)
    {
        await _context.FileBlocks.AddRangeAsync(fileBlocks);
    }

    public async Task DeleteFileBlocksAsync(Guid fileId)
    {
        var existingFileBlocks = await _context.FileBlocks
            .Where(fb => fb.FileId == fileId)
            .ToListAsync();

        if (existingFileBlocks.Count > 0)
        {
            _context.FileBlocks.RemoveRange(existingFileBlocks);
        }
    }

    public async Task<List<string>> GetFileBlockHashesAsync(Guid fileId)
    {
        return await _context.FileBlocks
            .Where(fb => fb.FileId == fileId)
            .OrderBy(fb => fb.SequenceNumber)
            .Select(fb => fb.Block.Hash)
            .ToListAsync();
    }
}
