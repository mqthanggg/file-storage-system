namespace FileStorageApi.Application.Interfaces;

public interface IExtensionService
{
    string EnsureExtension(string fileName, string? contentType);
    string? GetExtension(string fileName);
}
