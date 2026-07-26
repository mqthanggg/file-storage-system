using System.Text.Json;
using FileStorageApi.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace FileStorageApi.API.Controllers;

[ApiController]
[Route("v1/api/internal/callback")]
public class CallbackController : ControllerBase
{
    private readonly CallbackService _callbackService;
    private readonly ILogger<CallbackController> _logger;

    public CallbackController(CallbackService callbackService, ILogger<CallbackController> logger)
    {
        _callbackService = callbackService;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> HandleCallback([FromBody] JsonElement events)
    {
        if (events.ValueKind != JsonValueKind.Array)
        {
            if (events.ValueKind == JsonValueKind.Object)
            {
                var response = await ProcessEventAsync(events);
                if (response != null) return response;
            }
            return Ok();
        }

        foreach (var evt in events.EnumerateArray())
        {
            var response = await ProcessEventAsync(evt);
            if (response != null)
            {
                return response;
            }
        }

        return Ok();
    }

    private async Task<IActionResult?> ProcessEventAsync(JsonElement evt)
    {
        if (!evt.TryGetProperty("eventType", out var eventTypeProp))
        {
            return null;
        }

        var eventType = eventTypeProp.GetString();

        // 1. Subscription Validation Handshake
        if (eventType == "Microsoft.EventGrid.SubscriptionValidationEvent")
        {
            if (evt.TryGetProperty("data", out var data) && data.TryGetProperty("validationCode", out var codeProp))
            {
                var validationCode = codeProp.GetString();
                _logger.LogInformation("Event Grid validation handshake received code: {Code}", validationCode);
                return Ok(new { validationResponse = validationCode });
            }
        }

        // 2. Blob Created Event
        if (eventType == "Microsoft.Storage.BlobCreated")
        {
            if (evt.TryGetProperty("data", out var data))
            {
                var url = data.TryGetProperty("url", out var urlProp) ? urlProp.GetString() : string.Empty;
                var contentType = data.TryGetProperty("contentType", out var ctProp) ? ctProp.GetString() ?? string.Empty : string.Empty;
                long contentLength = data.TryGetProperty("contentLength", out var clProp) && clProp.TryGetInt64(out var cl) ? cl : 0;

                if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
                {
                    var segments = uri.AbsolutePath.TrimStart('/').Split('/');
                    string containerName = string.Empty;
                    string blobName = string.Empty;

                    if (segments.Length >= 3 && segments[0].Equals("devstoreaccount1", StringComparison.OrdinalIgnoreCase))
                    {
                        containerName = segments[1];
                        blobName = Uri.UnescapeDataString(string.Join('/', segments.Skip(2)));
                    }
                    else if (segments.Length >= 2)
                    {
                        containerName = segments[0];
                        blobName = Uri.UnescapeDataString(string.Join('/', segments.Skip(1)));
                    }

                    if (!string.IsNullOrEmpty(containerName) && !string.IsNullOrEmpty(blobName))
                    {
                        await _callbackService.ProcessBlobCreatedAsync(containerName, blobName, contentLength, contentType);
                    }
                }
            }
        }

        return null;
    }
}
