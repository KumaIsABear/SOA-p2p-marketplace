namespace Marketplace.API.Application.Interfaces;

public interface IPlatformFeeProvider
{
    Task<int> GetFeeBasisPointsAsync(CancellationToken ct);
}