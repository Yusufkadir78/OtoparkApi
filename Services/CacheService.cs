using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using OtoparkApi.Data;

namespace OtoparkApi.Services;

public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken ct = default);
    Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default);
    Task RemoveAsync(string key, CancellationToken ct = default);
    Task InvalidateParkingCachesAsync(CancellationToken ct = default);
}

public sealed class RedisCacheService : ICacheService
{
    private readonly IDistributedCache _cache;
    private readonly ILogger<RedisCacheService> _logger;

    public RedisCacheService(IDistributedCache cache, ILogger<RedisCacheService> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    public async Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
    {
        try
        {
            var raw = await _cache.GetStringAsync(key, ct);
            if (string.IsNullOrEmpty(raw))
                return default;

            return JsonSerializer.Deserialize<T>(raw);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Redis cache verisi çözümlenemedi ({Key}), önbellek temizleniyor.", key);
            await RemoveAsync(key, ct);
            return default;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Redis okuma hatası ({Key}), SQL Server'a düşülüyor.", key);
            return default;
        }
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default)
    {
        try
        {
            var json = JsonSerializer.Serialize(value);
            await _cache.SetStringAsync(
                key,
                json,
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl },
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Redis yazma hatası ({Key}), işlem önbelleksiz devam ediyor.", key);
        }
    }

    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        try
        {
            await _cache.RemoveAsync(key, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Redis silme hatası ({Key}).", key);
        }
    }

    public async Task InvalidateParkingCachesAsync(CancellationToken ct = default)
    {
        await RemoveAsync(CacheKeys.Zones, ct);
        await RemoveAsync(CacheKeys.AvailableSpots, ct);
        await RemoveAsync(CacheKeys.ActiveSessions, ct);
        await RemoveAsync(CacheKeys.ActiveSubscriptions, ct);
    }
}
