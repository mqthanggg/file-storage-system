using System.Net;
using System.Text.Json;
using FileStorageApi.Application.Interfaces;

namespace FileStorageApi.API.Middleware;

public class JwtMiddleware
{
    private readonly RequestDelegate _next;

    public JwtMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IJwtService jwtService)
    {
        var path = context.Request.Path.Value?.ToLowerInvariant() ?? string.Empty;

        // Skip auth for non-API routes or explicitly excluded endpoints
        if (!path.StartsWith("/v1/api") ||
            path.Equals("/health") ||
            path.Equals("/v1/api/auth/login") ||
            path.Equals("/v1/api/internal/callback"))
        {
            await _next(context);
            return;
        }

        var authHeader = context.Request.Headers.Authorization.ToString();
        if (string.IsNullOrEmpty(authHeader) || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            await WriteUnauthorizedResponseAsync(context, "Authorization token is missing or malformed.");
            return;
        }

        var token = authHeader.Substring("Bearer ".Length).Trim();
        var userId = jwtService.ValidateToken(token);

        if (!userId.HasValue)
        {
            await WriteUnauthorizedResponseAsync(context, "Invalid or expired authorization token.");
            return;
        }

        context.Items["UserId"] = userId.Value;
        await _next(context);
    }

    private static async Task WriteUnauthorizedResponseAsync(HttpContext context, string message)
    {
        context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
        context.Response.ContentType = "application/json";

        var payload = new { error = "Unauthorized", message };
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
}
