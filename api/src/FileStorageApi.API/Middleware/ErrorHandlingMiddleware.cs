using System.Net;
using System.Text.Json;
using FileStorageApi.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FileStorageApi.API.Middleware;

public class ErrorHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ErrorHandlingMiddleware> _logger;

    public ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception occurred during request processing.");
            await HandleExceptionAsync(context, ex);
        }
    }

    private static async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        context.Response.ContentType = "application/json";

        int statusCode;
        object payload;

        switch (exception)
        {
            case NotFoundException ex:
                statusCode = (int)HttpStatusCode.NotFound;
                payload = new { error = "Not found", message = ex.Message };
                break;

            case ConflictException ex:
                statusCode = (int)HttpStatusCode.Conflict;
                payload = new { error = "Conflict", message = ex.Message };
                break;

            case ValidationException ex:
                statusCode = (int)HttpStatusCode.BadRequest;
                payload = new { error = "Bad request", message = ex.Message };
                break;

            case UnauthorizedAccessException ex:
                statusCode = (int)HttpStatusCode.Unauthorized;
                payload = new { error = "Unauthorized", message = ex.Message };
                break;

            case DbUpdateException ex when IsPostgresDeadlock(ex):
                statusCode = (int)HttpStatusCode.Conflict;
                payload = new { error = "Conflict", message = "Resource was modified concurrently. Please retry." };
                break;

            case DbUpdateException:
                statusCode = (int)HttpStatusCode.Conflict;
                payload = new { error = "Conflict", message = "Resource already exists or constraint violated." };
                break;

            case PostgresException ex when ex.SqlState == "40P01":
                statusCode = (int)HttpStatusCode.Conflict;
                payload = new { error = "Conflict", message = "Resource was modified concurrently. Please retry." };
                break;

            default:
                statusCode = (int)HttpStatusCode.InternalServerError;
                payload = new { error = "Internal server error" };
                break;
        }

        context.Response.StatusCode = statusCode;
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }

    private static bool IsPostgresDeadlock(DbUpdateException ex)
    {
        return ex.InnerException is PostgresException pgEx && pgEx.SqlState == "40P01";
    }
}
