using System.Collections.Concurrent;
using OtoparkApi.Data;

namespace OtoparkApi.Services;

public interface ITokenSessionService
{
    Task RevokeAsync(string jti, DateTime expiresAtUtc, CancellationToken ct = default);
    Task<bool> IsRevokedAsync(string jti, CancellationToken ct = default);
}

// JWT Session Yönetimi: Logout yapılan token'ları Redis + bellek üzerinde iptal listesinde tutar
public sealed class TokenSessionService : ITokenSessionService
{
    private readonly ICacheService _cache;
    private readonly ConcurrentDictionary<string, DateTime> _localRevoked = new();

    public TokenSessionService(ICacheService cache)
    {
        _cache = cache;
    }

    public async Task RevokeAsync(string jti, DateTime expiresAtUtc, CancellationToken ct = default)
    {
        var ttl = expiresAtUtc - DateTime.UtcNow;
        if (ttl <= TimeSpan.Zero)
            ttl = TimeSpan.FromMinutes(1);

        _localRevoked[jti] = DateTime.UtcNow.Add(ttl);
        CleanupExpired();

        await _cache.SetAsync($"{CacheKeys.RevokedTokenPrefix}{jti}", "1", ttl, ct);
    }

    public async Task<bool> IsRevokedAsync(string jti, CancellationToken ct = default)
    {
        if (_localRevoked.TryGetValue(jti, out var expiresAt))
        {
            if (expiresAt > DateTime.UtcNow)
                return true;

            _localRevoked.TryRemove(jti, out _);
        }

        var cached = await _cache.GetAsync<string>($"{CacheKeys.RevokedTokenPrefix}{jti}", ct);
        return cached is not null;
    }

    private void CleanupExpired()
    {
        var now = DateTime.UtcNow;
        foreach (var kv in _localRevoked)
        {
            if (kv.Value <= now)
                _localRevoked.TryRemove(kv.Key, out _);
        }
    }
}
