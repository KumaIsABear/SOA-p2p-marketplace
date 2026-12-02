using Admin.API.Application.Options;
using Admin.API.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Admin.API.Infrastructure.Persistence;

public sealed class AdminDbSeeder {
    private const int SingletonConfigId = 1;
    private static readonly Guid SystemSeedActorId = Guid.Parse("10000000-0000-4000-8000-000000000001");

    private readonly AdminDbContext _db;
    private readonly SeedOptions _seedOptions;
    private readonly EconomyOptions _economyOptions;
    private readonly ILogger<AdminDbSeeder> _logger;

    public AdminDbSeeder(
        AdminDbContext db,
        IOptions<SeedOptions> seedOptions,
        IOptions<EconomyOptions> economyOptions,
        ILogger<AdminDbSeeder> logger
    ) {
        _db = db;
        _seedOptions = seedOptions.Value;
        _economyOptions = economyOptions.Value;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken) {
        if (!_seedOptions.Enabled) {
            return;
        }

        var exists = await _db.PlatformFeeConfigs
            .AsNoTracking()
            .AnyAsync(c => c.ConfigId == SingletonConfigId, cancellationToken);

        if (exists) {
            return;
        }

        var now = DateTimeOffset.UtcNow;

        _db.PlatformFeeConfigs.Add(new PlatformFeeConfig {
            ConfigId = SingletonConfigId,
            FeeBasisPoints = _economyOptions.DefaultFeeBasisPoints,
            Version = 1,
            UpdatedAt = now
        });

        _db.PlatformFeeConfigAudits.Add(new PlatformFeeConfigAudit {
            AuditId = Guid.NewGuid(),
            ConfigId = SingletonConfigId,
            ActorId = SystemSeedActorId,
            FeeBasisPoints = _economyOptions.DefaultFeeBasisPoints,
            Version = 1,
            Reason = "Initial baseline platform TaxBurn fee seed",
            CreatedAt = now
        });

        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Seeded AdminAnalyticsDb baseline platform fee config ({FeeBps} bps).", _economyOptions.DefaultFeeBasisPoints);
    }
}