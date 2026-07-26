using FileStorageApi.API.Validation;
using FileStorageApi.Application.DTOs.Directory;
using FileStorageApi.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace FileStorageApi.API.Controllers;

[ApiController]
[Route("v1/api/directory")]
public class DirectoryController : ControllerBase
{
    private readonly DirectoryService _directoryService;

    public DirectoryController(DirectoryService directoryService)
    {
        _directoryService = directoryService;
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateDirectoryRequest request)
    {
        PathValidator.Validate(request.Path);
        PathValidator.ValidateName(request.Name);

        var userId = GetUserId();
        await _directoryService.CreateAsync(userId, request);
        return Ok(new { message = "Directory created successfully." });
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string path = "/")
    {
        PathValidator.Validate(path);

        var userId = GetUserId();
        var response = await _directoryService.ListAsync(userId, path);
        return Ok(response);
    }

    [HttpPut]
    public async Task<IActionResult> Rename([FromBody] RenameDirectoryRequest request)
    {
        PathValidator.Validate(request.Path);
        PathValidator.ValidateName(request.Name);

        var userId = GetUserId();
        await _directoryService.RenameAsync(userId, request);
        return Ok(new { message = "Directory renamed successfully." });
    }

    [HttpDelete]
    public async Task<IActionResult> Delete([FromQuery] string path)
    {
        PathValidator.Validate(path);

        var userId = GetUserId();
        await _directoryService.DeleteAsync(userId, path);
        return Ok(new { message = "Directory deleted successfully." });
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
