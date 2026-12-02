using System.Text.Json;
using Marketplace.API.Application.Interfaces;
using Marketplace.API.Application.Options;
using Marketplace.Contracts.V1;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Marketplace.API.Infrastructure.Caching;

public sealed class RedisAndAdminPlatformFeeProvider : IPlatformFeeProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IConnectionMultiplexer _redis;
    private readonly HttpClient _http;
    private readonly EconomyOptions _economyOptions;
    private readonly ILogger<RedisAndAdminPlatformFeeProvider> _logger;

    public RedisAndAdminPlatformFeeProvider(
        IConnectionMultiplexer redis,
        HttpClient http,
        IOptions<EconomyOptions> economyOptions,
        ILogger<RedisAndAdminPlatformFeeProvider> logger)
    {
        _redis = redis;
        _http = http;
        _economyOptions = economyOptions.Value;
        _logger = logger;
    }

    public async Task<int> GetFeeBasisPointsAsync(CancellationToken ct)
    {
        try
        {
            var db = _redis.GetDatabase();
            var cached = await db.StringGetAsync(CacheKeys.PlatformFeeConfig);
            if (cached.HasValue)
            {
                var snapshot = JsonSerializer.Deserialize<PlatformFeeSnapshot>(cached.ToString(), JsonOptions);
                if (snapshot is not null && snapshot.FeeBasisPoints is >= 0 and <= 10_000)
                    return snapshot.FeeBasisPoints;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis read failed for platform fee config; falling back to Admin API.");
        }

        try
        {
            using var response = await _http.GetAsync("/internal/v1/admin/economy/fee", ct);
            if (response.IsSuccessStatusCode)
            {
                var snapshot = await response.Content.ReadFromJsonAsync<PlatformFeeSnapshot>(JsonOptions, ct);
                if (snapshot is not null && snapshot.FeeBasisPoints is >= 0 and <= 10_000)
                {
                    try
                    {
                        var db = _redis.GetDatabase();
                        await db.StringSetAsync(CacheKeys.PlatformFeeConfig, JsonSerializer.Serialize(snapshot, JsonOptions), TimeSpan.FromMinutes(10));
                    }
                    catch
                    {
                    }

                    return snapshot.FeeBasisPoints;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Admin API fee lookup failed; falling back to configured default.");
        }

        return _economyOptions.FeeBasisPoints;
    }
}