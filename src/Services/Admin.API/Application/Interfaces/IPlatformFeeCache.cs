using Marketplace.Contracts.V1;

namespace Admin.API.Application.Interfaces;

public interface IPlatformFeeCache {
    Task<PlatformFeeSnapshot?> GetAsync(CancellationToken cancellationToken);
    Task SetAsync(PlatformFeeSnapshot snapshot, CancellationToken cancellationToken);
}