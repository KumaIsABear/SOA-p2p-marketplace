using Marketplace.API.Application.DTOs;

namespace Marketplace.API.Application.Interfaces;

public interface IInternalMarketplaceService
{
    Task<MarketTradeTraceDto> GetTradeTraceAsync(Guid tradeId, CancellationToken ct);

    Task<TradePageDto> SearchTradesByUserAsync(
        Guid userId,
        string? status,
        int page,
        int pageSize,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken ct
    );

    Task<TradePageDto> GetDisputesAsync(int page, int pageSize, CancellationToken ct);
    Task<TradeDto> ResolveDisputeAsync(Guid tradeId, ResolveDisputeRequest request, CancellationToken ct);
    Task<MarketListingStatsDto> GetStatsAsync(CancellationToken ct);
}