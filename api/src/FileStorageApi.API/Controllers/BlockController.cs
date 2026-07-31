using FileStorageApi.Application.DTOs.Block;
using FileStorageApi.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace FileStorageApi.API.Controllers;

[ApiController]
[Route("v1/api/blocks")]
public class BlockController : ControllerBase
{
    private readonly FileService _fileService;
    private readonly ILogger<BlockController> _logger;

    public BlockController(FileService fileService, ILogger<BlockController> logger)
    {
        _fileService = fileService;
        _logger = logger;
    }

    [HttpPost("check")]
    public async Task<IActionResult> CheckBlocks([FromBody] CheckBlocksRequest request)
    {
        var userId = (Guid)HttpContext.Items["UserId"]!;
        _logger.LogInformation("[API Server] 🔍 Block Check requested | UserId: {UserId} | Total Request Hashes: {Count}", userId, request.Hashes.Count);

        var response = await _fileService.CheckBlocksAsync(userId, request);

        _logger.LogInformation("[API Server] 📊 Block Check result | Existing (Deduplicated): {ExistingCount} | Missing (To Upload): {MissingCount}",
            response.ExistingBlockIds.Count, response.MissingHashes.Count);

        return Ok(response);
    }

    [HttpPost("register")]
    public async Task<IActionResult> RegisterFileBlocks([FromBody] RegisterFileBlocksRequest request)
    {
        var userId = (Guid)HttpContext.Items["UserId"]!;
        _logger.LogInformation("[API Server] 📝 Registering file block sequence | UserId: {UserId} | BlobName: {BlobName} | Total Blocks: {Count}",
            userId, request.BlobName, request.Blocks.Count);

        await _fileService.RegisterFileBlocksAsync(userId, request);

        _logger.LogInformation("[API Server] ✅ File block sequence registered successfully for blob: {BlobName}", request.BlobName);
        return Ok();
    }

    [HttpGet("file")]
    public async Task<IActionResult> GetFileBlocks([FromQuery] string path)
    {
        var userId = (Guid)HttpContext.Items["UserId"]!;
        _logger.LogInformation("[API Server] 🔎 Fetching cloud block sequence | UserId: {UserId} | File Path: {Path}", userId, path);

        var hashes = await _fileService.GetFileBlockHashesAsync(userId, path);
        _logger.LogInformation("[API Server] 📦 Cloud block sequence retrieved | Path: {Path} | Total Blocks: {Count}", path, hashes.Count);

        return Ok(hashes);
    }
}
