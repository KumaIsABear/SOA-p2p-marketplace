using System.Text.Json.Serialization;

namespace Marketplace.Contracts.V1;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ListingType
{
    FixedPrice,
    Auction
}
