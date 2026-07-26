using FileStorageApi.API.Validation;
using FileStorageApi.Application.DTOs.File;
using FileStorageApi.Application.Services;
using FileStorageApi.Domain.Exceptions;
using FileStorageApi.Domain.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace FileStorageApi.API.Controllers;

[ApiController]
public class FileController : ControllerBase
{
    private readonly FileService _fileService;

    public FileController(FileService fileService)
    {
        _fileService = fileService;
    }

    [HttpPost("v1/api/files")]
    public async Task<IActionResult> Upload([FromBody] UploadRequest request)
    {
        PathValidator.Validate(request.Path);
        PathValidator.ValidateName(request.FileName);

        var userId = GetUserId();
        var response = await _fileService.GetUploadUrlAsync(userId, request);
        return StatusCode(201, response);
    }

    [HttpGet("v1/api/file")]
    public async Task<IActionResult> Download([FromQuery] string path, [FromQuery] string name)
    {
        PathValidator.Validate(path);
        PathValidator.ValidateName(name);

        var userId = GetUserId();
        var response = await _fileService.GetDownloadUrlAsync(userId, path, name);
        return Ok(response);
    }

    public record PutFileRequest(string Path, string? Name, bool IsRewriting, int Version);

    [HttpPut("v1/api/file")]
    public async Task<IActionResult> PutFile([FromBody] PutFileRequest request)
    {
        var userId = GetUserId();

        if (request.IsRewriting)
        {
            PathValidator.Validate(request.Path);
            var rewriteResponse = await _fileService.GetRewriteUrlAsync(userId, new RewriteFileRequest(request.Path, request.Version));
            return Ok(rewriteResponse);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                throw new ValidationException("New file name must be provided when renaming.");
            }
            PathValidator.Validate(request.Path);
            PathValidator.ValidateName(request.Name);

            await _fileService.RenameAsync(userId, new RenameFileRequest(request.Path, request.Name, request.Version));
            return Ok(new { message = "File renamed successfully." });
        }
    }

    [HttpDelete("v1/api/files")]
    public async Task<IActionResult> Delete([FromBody] DeleteFilesRequest request)
    {
        if (request.Paths != null)
        {
            foreach (var path in request.Paths)
            {
                PathValidator.Validate(path);
            }
        }

        var userId = GetUserId();
        await _fileService.DeleteAsync(userId, request);
        return Ok(new { message = "Files deleted successfully." });
    }

    public record NotifyCreatedRequest(string BlobName, string? FileName, long SizeBytes, string? ContentType);

    [HttpPost("v1/api/files/notify-created")]
    public async Task<IActionResult> NotifyCreated([FromBody] NotifyCreatedRequest request, [FromServices] CallbackService callbackService, [FromServices] IContainerRepository containerRepository)
    {
        var userId = GetUserId();
        var container = await containerRepository.GetByUserIdAsync(userId);
        if (container == null)
        {
            throw new NotFoundException("User container is not initialized.");
        }

        await callbackService.ProcessBlobCreatedAsync(
            container.ContainerName,
            request.BlobName,
            request.SizeBytes,
            request.ContentType ?? "application/octet-stream",
            request.FileName
        );

        return Ok(new { message = "File registered successfully." });
    }

    private Guid GetUserId()
    {
        if (HttpContext.Items["UserId"] is Guid userId)
        {
            return userId;
        }
        throw new UnauthorizedAccessException("User authentication context is missing.");
    }
}
