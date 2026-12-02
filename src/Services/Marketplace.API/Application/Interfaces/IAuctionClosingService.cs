namespace Marketplace.API.Application.Interfaces;

public interface IAuctionClosingService
{
    Task<int> CloseExpiredAuctionsAsync(CancellationToken ct);
}