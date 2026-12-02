using Marketplace.Contracts.V1;

namespace Marketplace.API.Application.DTOs;

public sealed record CreateListingRequest(
    Guid ItemId,
    int Quantity,
    ListingType ListingType = ListingType.FixedPrice,
    long UnitPrice = 0,
    long StartingPrice = 0,
    long MinBidIncrement = 10,
    int DurationSeconds = 60
);

public sealed record PlaceBidRequest(
    long Amount
);

public sealed record BidDto(
    Guid BidId,
    Guid ListingId,
    Guid BidderId,
    long Amount,
    string Status,
    DateTimeOffset CreatedAt
);

public sealed record ListingDto(
    Guid ListingId,
    Guid SellerId,
    Guid GameId,
    string GameCode,
    string GameName,
    Guid ItemId,
    Guid TemplateId,
    string ExternalItemCode,
    string ItemName,
    string ItemMetadataJson,
    int Quantity,
    ListingType ListingType,
    long UnitPrice,
    long GrossGem,
    long StartingPrice,
    long MinBidIncrement,
    long? CurrentHighestBid,
    Guid? HighestBidderId,
    int BidCount,
    DateTimeOffset? EndsAt,
    ListingStatus Status,
    long Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
);

public sealed record ListingPageDto(
    IReadOnlyList<ListingDto> Items,
    int Page,
    int PageSize,
    long TotalCount
);

public sealed record CancelListingResultDto(
    Guid ListingId,
    string Status,
    string InventoryUnlockStatus
);

public sealed record CreateListingOutcome(
    int StatusCode,
    ListingDto Listing
);

public sealed record PlaceBidOutcome(
    int StatusCode,
    BidDto Bid,
    ListingDto Listing
);

public sealed record ApiProblemDetails(
    string Type,
    string Title,
    int Status,
    string Detail,
    string Instance,
    string Code,
    string TraceId,
    string[]? Errors = null
);