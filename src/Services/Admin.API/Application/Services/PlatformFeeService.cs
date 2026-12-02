using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Admin.API.Application.Common;
using Admin.API.Application.DTOs;
using Admin.API.Application.Interfaces;
using Admin.API.Application.Options;
using Admin.API.Domain.Entities;
using Admin.API.Infrastructure.Persistence;
using Marketplace.Contracts.V1;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Admin.API.Application.Services;

public sealed class PlatformFeeService : IPlatformFeeService {
    public const int MinFeeBasisPoints = 0;
    public const int MaxFeeBasisPoints = 5000;
    private const int SingletonConfigId = 1;
    private const string UpdateFeeOperationName = "ADM-FEE:UpdatePlatformFee";
    private const string UpdateFeeResourceScope = "platform:fee-config";
    private const int MaxConcurrencyRetries = 3;

    private static readonly JsonSerializerOptions JsonOptions = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly AdminDbContext _db;
    private readonly IPlatformFeeCache _cache;
    private readonly EconomyOptions _economyOptions;
    private readonly ILogger<PlatformFeeService> _logger;

    public PlatformFeeService(
        AdminDbContext db,
        IPlatformFeeCache cache,
        IOptions<EconomyOptions> economyOptions,
        ILogger<PlatformFeeService> logger
    ) {
        _db = db;
        _cache = cache;
        _economyOptions = economyOptions.Value;
        _logger = logger;
    }

    public async Task WarmCacheAsync(CancellationToken cancellationToken) {
        var config = await EnsureConfigExistsAsync(cancellationToken);
        await TrySetCacheAsync(ToSnapshot(config), cancellationToken);
    }

    public async Task<AdminResult<PlatformFeeSnapshot>> GetAndRefreshSnapshotAsync(CancellationToken cancellationToken) {
        var config = await EnsureConfigExistsAsync(cancellationToken);
        var snapshot = ToSnapshot(config);
        await TrySetCacheAsync(snapshot, cancellationToken);
        return AdminResult<PlatformFeeSnapshot>.Success(snapshot);
    }

    public async Task<AdminResult<PlatformFeeConfigDto>> GetConfigAsync(CancellationToken cancellationToken) {
        var config = await EnsureConfigExistsAsync(cancellationToken);
        await TrySetCacheAsync(ToSnapshot(config), cancellationToken);
        return AdminResult<PlatformFeeConfigDto>.Success(ToDto(config));
    }

    public async Task<AdminResult<PlatformFeeConfigDto>> UpdateConfigAsync(
        Guid actorId,
        string? idempotencyKey,
        UpdatePlatformFeeRequest request,
        CancellationToken cancellationToken
    ) {
        var errors = new List<string>();
        var trimmedKey = (idempotencyKey ?? string.Empty).Trim();
        var trimmedReason = string.IsNullOrWhiteSpace(request.Reason)
            ? "Updated platform TaxBurn fee configuration"
            : request.Reason.Trim();

        if (actorId == Guid.Empty) {
            errors.Add("Authenticated actor subject must be a valid non-empty UUID.");
        }

        if (trimmedKey.Length > 128) {
            errors.Add("Idempotency-Key header must be at most 128 characters.");
        }

        if (request.FeeBasisPoints is null
            || request.FeeBasisPoints.Value < MinFeeBasisPoints
            || request.FeeBasisPoints.Value > MaxFeeBasisPoints) {
            errors.Add($"feeBasisPoints must be between {MinFeeBasisPoints} and {MaxFeeBasisPoints} (0% to 50%).");
        }

        if (trimmedReason.Length > 500) {
            errors.Add("reason must be at most 500 characters.");
        }

        if (request.ExpectedVersion.HasValue && request.ExpectedVersion.Value < 1) {
            errors.Add("expectedVersion must be greater than or equal to 1.");
        }

        if (errors.Count > 0) {
            return AdminResult<PlatformFeeConfigDto>.Failure(
                AdminErrors.ValidationError("One or more validation errors occurred.", errors.ToArray())
            );
        }

        var feeBps = request.FeeBasisPoints!.Value;
        var actorKey = actorId.ToString("D");
        var fingerprint = ComputeFingerprint(feeBps, trimmedReason, request.ExpectedVersion);

        var strategy = _db.Database.CreateExecutionStrategy();
        var result = await strategy.ExecuteAsync(async () => {
            for (var attempt = 1; attempt <= MaxConcurrencyRetries; attempt++) {
                _db.ChangeTracker.Clear();

                await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
                try {
                    if (trimmedKey.Length > 0) {
                        var existingRecord = await _db.HttpIdempotencyRecords
                            .AsNoTracking()
                            .FirstOrDefaultAsync(
                                r => r.ActorId == actorKey
                                    && r.Operation == UpdateFeeOperationName
                                    && r.ResourceScope == UpdateFeeResourceScope
                                    && r.IdempotencyKey == trimmedKey,
                                cancellationToken
                            );

                        if (existingRecord is not null) {
                            if (!string.Equals(existingRecord.RequestFingerprint, fingerprint, StringComparison.Ordinal)) {
                                await transaction.RollbackAsync(cancellationToken);
                                return AdminResult<PlatformFeeConfigDto>.Failure(AdminErrors.IdempotencyConflict());
                            }

                            var replayDto = JsonSerializer.Deserialize<PlatformFeeConfigDto>(existingRecord.ResponseBody, JsonOptions);
                            await transaction.CommitAsync(cancellationToken);
                            return replayDto is not null
                                ? AdminResult<PlatformFeeConfigDto>.Success(replayDto)
                                : AdminResult<PlatformFeeConfigDto>.Failure(AdminErrors.InternalError("Stored fee config response could not be read."));
                        }
                    }

                    var now = DateTimeOffset.UtcNow;
                    var config = await _db.PlatformFeeConfigs
                        .FirstOrDefaultAsync(c => c.ConfigId == SingletonConfigId, cancellationToken);

                    if (config is null) {
                        config = new PlatformFeeConfig {
                            ConfigId = SingletonConfigId,
                            FeeBasisPoints = _economyOptions.DefaultFeeBasisPoints,
                            Version = 1,
                            UpdatedAt = now
                        };
                        _db.PlatformFeeConfigs.Add(config);
                        await _db.SaveChangesAsync(cancellationToken);
                    }

                    if (request.ExpectedVersion.HasValue && config.Version != request.ExpectedVersion.Value) {
                        await transaction.RollbackAsync(cancellationToken);
                        return AdminResult<PlatformFeeConfigDto>.Failure(AdminErrors.VersionConflict(config.Version));
                    }

                    config.FeeBasisPoints = feeBps;
                    config.Version = checked(config.Version + 1);
                    config.UpdatedAt = now;

                    var audit = new PlatformFeeConfigAudit {
                        AuditId = Guid.NewGuid(),
                        ConfigId = SingletonConfigId,
                        ActorId = actorId,
                        FeeBasisPoints = feeBps,
                        Version = config.Version,
                        Reason = trimmedReason,
                        CreatedAt = now
                    };
                    _db.PlatformFeeConfigAudits.Add(audit);

                    var dto = ToDto(config);

                    if (trimmedKey.Length > 0) {
                        _db.HttpIdempotencyRecords.Add(new HttpIdempotencyRecord {
                            Id = Guid.NewGuid(),
                            ActorId = actorKey,
                            Operation = UpdateFeeOperationName,
                            ResourceScope = UpdateFeeResourceScope,
                            IdempotencyKey = trimmedKey,
                            RequestFingerprint = fingerprint,
                            StatusCode = StatusCodes.Status200OK,
                            ResponseBody = JsonSerializer.Serialize(dto, JsonOptions),
                            ResourceId = audit.AuditId,
                            CreatedAt = now
                        });
                    }

                    await _db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);

                    return AdminResult<PlatformFeeConfigDto>.Success(dto);
                } catch (DbUpdateConcurrencyException) when (attempt < MaxConcurrencyRetries) {
                    await transaction.RollbackAsync(cancellationToken);
                } catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex) && attempt < MaxConcurrencyRetries) {
                    await transaction.RollbackAsync(cancellationToken);
                }
            }

            return AdminResult<PlatformFeeConfigDto>.Failure(
                AdminErrors.DependencyUnavailable("Could not update platform fee configuration due to concurrent updates.")
            );
        });

        if (result.IsSuccess && result.Value is not null) {
            await TrySetCacheAsync(
                new PlatformFeeSnapshot(result.Value.FeeBasisPoints, result.Value.Version, result.Value.UpdatedAt),
                cancellationToken
            );
        }

        return result;
    }

    public async Task<AdminResult<IReadOnlyList<PlatformFeeAuditDto>>> GetAuditsAsync(
        int limit,
        CancellationToken cancellationToken
    ) {
        if (limit < 1 || limit > 100) {
            return AdminResult<IReadOnlyList<PlatformFeeAuditDto>>.Failure(
                AdminErrors.ValidationError("limit must be between 1 and 100.", ["limit must be between 1 and 100."])
            );
        }

        var rows = await _db.PlatformFeeConfigAudits
            .AsNoTracking()
            .Where(a => a.ConfigId == SingletonConfigId)
            .ToListAsync(cancellationToken);

        var ordered = rows
            .OrderByDescending(a => a.Version)
            .ThenByDescending(a => a.CreatedAt)
            .Take(limit)
            .Select(a => new PlatformFeeAuditDto(
                a.AuditId,
                a.ActorId,
                a.FeeBasisPoints,
                a.FeeBasisPoints / 100m,
                a.Version,
                a.Reason,
                a.CreatedAt.ToUniversalTime()
            ))
            .ToList();

        return AdminResult<IReadOnlyList<PlatformFeeAuditDto>>.Success(ordered);
    }

    private async Task<PlatformFeeConfig> EnsureConfigExistsAsync(CancellationToken cancellationToken) {
        var existing = await _db.PlatformFeeConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.ConfigId == SingletonConfigId, cancellationToken);

        if (existing is not null) {
            return existing;
        }

        var now = DateTimeOffset.UtcNow;
        var created = new PlatformFeeConfig {
            ConfigId = SingletonConfigId,
            FeeBasisPoints = _economyOptions.DefaultFeeBasisPoints,
            Version = 1,
            UpdatedAt = now
        };

        try {
            _db.PlatformFeeConfigs.Add(created);
            await _db.SaveChangesAsync(cancellationToken);
            return created;
        } catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex)) {
            _db.ChangeTracker.Clear();
            return await _db.PlatformFeeConfigs
                .AsNoTracking()
                .FirstAsync(c => c.ConfigId == SingletonConfigId, cancellationToken);
        }
    }

    private async Task TrySetCacheAsync(PlatformFeeSnapshot snapshot, CancellationToken cancellationToken) {
        try {
            await _cache.SetAsync(snapshot, cancellationToken);
        } catch (Exception ex) {
            _logger.LogWarning(ex, "Redis platform fee config write failed.");
        }
    }

    private static PlatformFeeSnapshot ToSnapshot(PlatformFeeConfig config) =>
        new(config.FeeBasisPoints, config.Version, config.UpdatedAt.ToUniversalTime());

    private static PlatformFeeConfigDto ToDto(PlatformFeeConfig config) =>
        new(config.FeeBasisPoints, config.FeeBasisPoints / 100m, config.Version, config.UpdatedAt.ToUniversalTime());

    private static string ComputeFingerprint(int feeBps, string reason, long? expectedVersion) {
        var canonical = $"{feeBps}|{reason}|{expectedVersion?.ToString() ?? ""}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexStringLower(hash);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) {
        return ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);
    }
}