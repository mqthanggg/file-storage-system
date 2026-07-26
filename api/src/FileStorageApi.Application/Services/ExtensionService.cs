using FileStorageApi.Application.Interfaces;

namespace FileStorageApi.Application.Services;

public class ExtensionService : IExtensionService
{
    private static readonly Dictionary<string, string> MimeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["text/plain"] = ".txt",
        ["text/html"] = ".html",
        ["text/css"] = ".css",
        ["text/javascript"] = ".js",
        ["application/json"] = ".json",
        ["application/pdf"] = ".pdf",
        ["application/xml"] = ".xml",
        ["application/zip"] = ".zip",
        ["image/png"] = ".png",
        ["image/jpeg"] = ".jpg",
        ["image/gif"] = ".gif",
        ["image/svg+xml"] = ".svg",
        ["audio/mpeg"] = ".mp3",
        ["audio/wav"] = ".wav",
        ["video/mp4"] = ".mp4",
        ["video/x-msvideo"] = ".avi",
        ["video/quicktime"] = ".mov",
        ["application/msword"] = ".doc",
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"] = ".docx",
        ["application/vnd.ms-excel"] = ".xls",
        ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"] = ".xlsx",
        ["application/x-rar-compressed"] = ".rar",
        ["application/x-7z-compressed"] = ".7z",
        ["application/octet-stream"] = ".bin"
    };

    public string EnsureExtension(string fileName, string? contentType)
    {
        var existingExt = GetExtension(fileName);
        if (!string.IsNullOrEmpty(existingExt))
        {
            return fileName;
        }

        var appendedExt = ".bin";
        if (!string.IsNullOrWhiteSpace(contentType) && MimeMap.TryGetValue(contentType.Trim(), out var matchedExt))
        {
            appendedExt = matchedExt;
        }

        return $"{fileName}{appendedExt}";
    }

    public string? GetExtension(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var lastDot = fileName.LastIndexOf('.');
        if (lastDot > 0 && lastDot < fileName.Length - 1)
        {
            return fileName.Substring(lastDot);
        }

        return null;
    }
}
