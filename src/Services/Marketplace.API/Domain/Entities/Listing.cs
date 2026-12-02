using Marketplace.Contracts.V1;

namespace Marketplace.API.Domain.Entities;

public sealed class Listing
{
    public Guid ListingId { get; set; }
    public Guid SellerId { get; set; }
    public Guid GameId { get; set; }
    public string GameCode { get; set; } = string.Empty;
    public string GameName { get; set; } = string.Empty;
    public Guid ItemId { get; set; }
    public Guid TemplateId { get; set; }
    public string ExternalItemCode { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public string ItemMetadataJson { get; set; } = "[]";
    public int Quantity { get; set; }
    public ListingType ListingType { get; set; } = ListingType.FixedPrice;
    public long UnitPrice { get; set; }
    public long GrossGem { get; set; }
    public long FeeGem { get; set; }
    public long SellerNetGem { get; set; }
    public int FeeBasisPoints { get; set; }
    public long StartingPrice { get; set; }
    public long MinBidIncrement { get; set; }
    public long? CurrentHighestBid { get; set; }
    public Guid? HighestBidderId { get; set; }
    public Guid? WinningBidId { get; set; }
    public int BidCount { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public ListingStatus Status { get; set; }
    public long Version { get; set; }
    public DateTimeOffset? InventoryUnlockedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ListingSnapshot ToSnapshot() => new(
        ListingId,
        SellerId,
        GameId,
        GameCode,
        GameName,
        ItemId,
        TemplateId,
        ExternalItemCode,
        ItemName,
        ItemMetadataJson,
        Quantity,
        ListingType,
        UnitPrice,
        GrossGem,
        StartingPrice,
        MinBidIncrement,
        CurrentHighestBid,
        HighestBidderId,
        BidCount,
        EndsAt,
        Status,
        Version,
        CreatedAt,
        UpdatedAt
    );
}