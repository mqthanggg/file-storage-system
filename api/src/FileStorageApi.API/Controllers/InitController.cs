using FileStorageApi.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace FileStorageApi.API.Controllers;

[ApiController]
[Route("v1/api/init")]
public class InitController : ControllerBase
{
    private readonly ContainerService _containerService;

    public InitController(ContainerService containerService)
    {
        _containerService = containerService;
    }

    [HttpPost]
    public async Task<IActionResult> Init()
    {
        var userId = GetUserId();
        await _containerService.InitAsync(userId);
        return StatusCode(201);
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
