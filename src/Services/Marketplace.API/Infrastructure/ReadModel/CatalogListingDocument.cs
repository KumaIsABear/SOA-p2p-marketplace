using Marketplace.API.Application.DTOs;
using Marketplace.Contracts.V1;
using MongoDB.Bson.Serialization.Attributes;

namespace Marketplace.API.Infrastructure.ReadModel;

public sealed class CatalogListingDocument
{
    [BsonId]
    public string Id { get; set; } = string.Empty;

    [BsonElement("version")]
    public long Version { get; set; }

    [BsonElement("status")]
    public string Status { get; set; } = string.Empty;

    [BsonElement("sellerId")]
    public string SellerId { get; set; } = string.Empty;

    [BsonElement("gameId")]
    public string GameId { get; set; } = string.Empty;

    [BsonElement("gameCode")]
    public string GameCode { get; set; } = string.Empty;

    [BsonElement("gameName")]
    public string GameName { get; set; } = string.Empty;

    [BsonElement("itemId")]
    public string ItemId { get; set; } = string.Empty;

    [BsonElement("templateId")]
    public string TemplateId { get; set; } = string.Empty;

    [BsonElement("externalItemCode")]
    public string ExternalItemCode { get; set; } = string.Empty;

    [BsonElement("itemName")]
    public string ItemName { get; set; } = string.Empty;

    [BsonElement("itemMetadataJson")]
    public string ItemMetadataJson { get; set; } = "[]";

    [BsonElement("quantity")]
    public int Quantity { get; set; }

    [BsonElement("listingType")]
    public string ListingType { get; set; } = nameof(Marketplace.Contracts.V1.ListingType.FixedPrice);

    [BsonElement("unitPrice")]
    public long UnitPrice { get; set; }

    [BsonElement("grossGem")]
    public long GrossGem { get; set; }

    [BsonElement("startingPrice")]
    public long StartingPrice { get; set; }

    [BsonElement("minBidIncrement")]
    public long MinBidIncrement { get; set; }

    [BsonElement("currentHighestBid")]
    public long? CurrentHighestBid { get; set; }

    [BsonElement("highestBidderId")]
    public string? HighestBidderId { get; set; }

    [BsonElement("bidCount")]
    public int BidCount { get; set; }

    [BsonElement("effectivePrice")]
    public long EffectivePrice { get; set; }

    [BsonElement("endsAt")]
    public DateTime? EndsAt { get; set; }

    [BsonElement("createdAt")]
    public DateTime CreatedAt { get; set; }

    [BsonElement("updatedAt")]
    public DateTime UpdatedAt { get; set; }

    public ListingDto ToDto() => new(
        ListingId: Guid.Parse(Id),
        SellerId: Guid.Parse(SellerId),
        GameId: Guid.Parse(GameId),
        GameCode: GameCode,
        GameName: GameName,
        ItemId: Guid.Parse(ItemId),
        TemplateId: Guid.Parse(TemplateId),
        ExternalItemCode: ExternalItemCode,
        ItemName: ItemName,
        ItemMetadataJson: ItemMetadataJson,
        Quantity: Quantity,
        ListingType: Enum.Parse<ListingType>(ListingType),
        UnitPrice: UnitPrice,
        GrossGem: GrossGem,
        StartingPrice: StartingPrice,
        MinBidIncrement: MinBidIncrement,
        CurrentHighestBid: CurrentHighestBid,
        HighestBidderId: string.IsNullOrEmpty(HighestBidderId) ? null : Guid.Parse(HighestBidderId),
        BidCount: BidCount,
        EndsAt: EndsAt.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(EndsAt.Value, DateTimeKind.Utc)) : null,
        Status: Enum.Parse<ListingStatus>(Status),
        Version: Version,
        CreatedAt: new DateTimeOffset(DateTime.SpecifyKind(CreatedAt, DateTimeKind.Utc)),
        UpdatedAt: new DateTimeOffset(DateTime.SpecifyKind(UpdatedAt, DateTimeKind.Utc))
    );
}