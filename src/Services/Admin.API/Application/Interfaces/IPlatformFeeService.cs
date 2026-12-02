using Admin.API.Application.Common;
using Admin.API.Application.DTOs;
using Marketplace.Contracts.V1;

namespace Admin.API.Application.Interfaces;

public interface IPlatformFeeService {
    Task WarmCacheAsync(CancellationToken cancellationToken);
    Task<AdminResult<PlatformFeeSnapshot>> GetAndRefreshSnapshotAsync(CancellationToken cancellationToken);
    Task<AdminResult<PlatformFeeConfigDto>> GetConfigAsync(CancellationToken cancellationToken);
    Task<AdminResult<PlatformFeeConfigDto>> UpdateConfigAsync(
        Guid actorId,
        string? idempotencyKey,
        UpdatePlatformFeeRequest request,
        CancellationToken cancellationToken
    );
    Task<AdminResult<IReadOnlyList<PlatformFeeAuditDto>>> GetAuditsAsync(int limit, CancellationToken cancellationToken);
}