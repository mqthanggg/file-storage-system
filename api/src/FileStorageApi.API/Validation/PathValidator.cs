using System.Text.RegularExpressions;
using FileStorageApi.Domain.Exceptions;

namespace FileStorageApi.API.Validation;

public static class PathValidator
{
    private static readonly Regex ValidSegmentRegex = new(@"^[a-zA-Z0-9._-]+$", RegexOptions.Compiled);

    public static void Validate(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            throw new ValidationException("Path cannot be empty.");
        }

        if (!path.StartsWith('/'))
        {
            throw new ValidationException("Path must start with '/'.");
        }

        if (path.Contains('\0'))
        {
            throw new ValidationException("Path cannot contain null bytes.");
        }

        if (path.Contains(".."))
        {
            throw new ValidationException("Path cannot contain parent directory traversal ('..').");
        }

        if (path.Contains("//"))
        {
            throw new ValidationException("Path cannot contain consecutive slashes ('//').");
        }

        if (path == "/")
        {
            return;
        }

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length > 20)
        {
            throw new ValidationException("Path depth exceeds maximum allowed limit of 20 levels.");
        }

        foreach (var segment in segments)
        {
            if (segment.Length >= 256)
            {
                throw new ValidationException($"Path segment '{segment}' must be less than 256 characters.");
            }

            if (segment.Contains('\\'))
            {
                throw new ValidationException($"Path segment '{segment}' contains invalid path characters ('\\').");
            }
        }
    }

    public static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ValidationException("Name cannot be empty or whitespace.");
        }

        if (name.Length >= 256)
        {
            throw new ValidationException("Name must be less than 256 characters.");
        }

        if (name.Contains('/') || name.Contains('\\') || name.Contains('\0'))
        {
            throw new ValidationException("Name contains invalid path characters ('/', '\\', or null bytes).");
        }
    }
}
