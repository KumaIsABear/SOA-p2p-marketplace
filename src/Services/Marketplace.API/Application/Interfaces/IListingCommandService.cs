using Marketplace.API.Application.DTOs;

namespace Marketplace.API.Application.Interfaces;

public interface IListingCommandService
{
    Task<CreateListingOutcome> CreateListingAsync(Guid sellerId, string idempotencyKey, CreateListingRequest request, CancellationToken ct);
    Task<CancelListingResultDto> CancelListingAsync(Guid sellerId, Guid listingId, CancellationToken ct);
    Task<ListingDto> GetListingAsync(Guid requesterId, Guid listingId, CancellationToken ct);
    Task<ListingPageDto> GetMyListingsAsync(Guid sellerId, string? status, int page, int pageSize, CancellationToken ct);
    Task<PlaceBidOutcome> PlaceBidAsync(Guid bidderId, Guid listingId, string idempotencyKey, PlaceBidRequest request, CancellationToken ct);
    Task<IReadOnlyList<BidDto>> GetBidsAsync(Guid requesterId, Guid listingId, CancellationToken ct);
}