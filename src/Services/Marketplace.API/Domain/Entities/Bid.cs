using Marketplace.API.Domain.Enums;

namespace Marketplace.API.Domain.Entities;

public sealed class Bid
{
    public Guid BidId { get; set; }
    public Guid ListingId { get; set; }
    public Guid BidderId { get; set; }
    public long Amount { get; set; }
    public BidStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}