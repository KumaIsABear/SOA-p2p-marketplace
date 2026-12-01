namespace Marketplace.Contracts.V1;

public sealed record ListingSnapshot(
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
