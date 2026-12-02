using System.Text.Json;
using Admin.API.Application.Interfaces;
using Marketplace.Contracts.V1;
using StackExchange.Redis;

namespace Admin.API.Infrastructure.Caching;

public sealed class RedisPlatformFeeCache : IPlatformFeeCache {
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromDays(7);

    private static readonly JsonSerializerOptions JsonOptions = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly IConnectionMultiplexer _redis;

    public RedisPlatformFeeCache(IConnectionMultiplexer redis) {
        _redis = redis;
    }

    public async Task<PlatformFeeSnapshot?> GetAsync(CancellationToken cancellationToken) {
        var db = _redis.GetDatabase();
        var value = await db.StringGetAsync(CacheKeys.PlatformFeeConfig);
        if (value.IsNullOrEmpty) {
            return null;
        }

        return JsonSerializer.Deserialize<PlatformFeeSnapshot>(value.ToString(), JsonOptions);
    }

    public async Task SetAsync(PlatformFeeSnapshot snapshot, CancellationToken cancellationToken) {
        var db = _redis.GetDatabase();
        var payload = JsonSerializer.Serialize(snapshot, JsonOptions);
        await db.StringSetAsync(CacheKeys.PlatformFeeConfig, payload, DefaultTtl);
    }
}