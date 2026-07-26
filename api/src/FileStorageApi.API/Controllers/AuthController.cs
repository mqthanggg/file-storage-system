using FileStorageApi.Application.DTOs.Auth;
using FileStorageApi.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace FileStorageApi.API.Controllers;

[ApiController]
[Route("v1/api/auth")]
public class AuthController : ControllerBase
{
    private readonly AuthService _authService;

    public AuthController(AuthService authService)
    {
        _authService = authService;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var response = await _authService.LoginAsync(request);
        return Ok(response);
    }
}
