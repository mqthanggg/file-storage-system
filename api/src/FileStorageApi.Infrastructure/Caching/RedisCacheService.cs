using FileStorageApi.Application.Interfaces;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace FileStorageApi.Infrastructure.Caching;

public class RedisCacheService : ICacheService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<RedisCacheService> _logger;

    public RedisCacheService(IConnectionMultiplexer redis, ILogger<RedisCacheService> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    public async Task<string?> GetDirectoryListingAsync(Guid containerId, Guid directoryId)
    {
        try
        {
            var db = _redis.GetDatabase();
            var key = GetKey(containerId, directoryId);
            var value = await db.StringGetAsync(key);
            return value.HasValue ? value.ToString() : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis GET failed for container {ContainerId}, directory {DirectoryId}. Falling back to DB.", containerId, directoryId);
            return null;
        }
    }

    public async Task SetDirectoryListingAsync(Guid containerId, Guid directoryId, string serializedData)
    {
        try
        {
            var db = _redis.GetDatabase();
            var key = GetKey(containerId, directoryId);
            await db.StringSetAsync(key, serializedData, TimeSpan.FromMinutes(5));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis SET failed for container {ContainerId}, directory {DirectoryId}.", containerId, directoryId);
        }
    }

    public async Task InvalidateDirectoryAsync(Guid containerId, Guid directoryId)
    {
        try
        {
            var db = _redis.GetDatabase();
            var key = GetKey(containerId, directoryId);
            await db.KeyDeleteAsync(key, CommandFlags.FireAndForget);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis UNLINK failed for container {ContainerId}, directory {DirectoryId}.", containerId, directoryId);
        }
    }

    public async Task InvalidateDirectoryTreeAsync(Guid containerId, Guid directoryId)
    {
        try
        {
            var server = GetServer();
            if (server == null)
            {
                await InvalidateDirectoryAsync(containerId, directoryId);
                return;
            }

            var db = _redis.GetDatabase();
            var pattern = $"dir:{containerId}:*";

            var keys = new List<RedisKey>();
            await foreach (var key in server.KeysAsync(pattern: pattern))
            {
                keys.Add(key);
            }

            if (keys.Count > 0)
            {
                await db.KeyDeleteAsync(keys.ToArray(), CommandFlags.FireAndForget);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis SCAN/UNLINK failed for container {ContainerId}.", containerId);
        }
    }

    private static string GetKey(Guid containerId, Guid directoryId)
    {
        return $"dir:{containerId}:{directoryId}";
    }

    private IServer? GetServer()
    {
        try
        {
            var endpoints = _redis.GetEndPoints();
            if (endpoints.Length > 0)
            {
                return _redis.GetServer(endpoints[0]);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to get Redis server endpoint.");
        }
        return null;
    }
}
