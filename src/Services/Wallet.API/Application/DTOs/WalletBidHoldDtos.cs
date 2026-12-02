using Wallet.API.Domain.Enums;

namespace Wallet.API.Application.DTOs;

public sealed record HoldBidFundsRequest(
    Guid ListingId,
    Guid BidId,
    Guid BidderId,
    long Amount
);

public sealed record AttachBidHoldToTradeRequest(
    Guid ListingId,
    Guid TradeId,
    Guid BuyerId,
    long Amount
);

public sealed record BidHoldResponse(
    Guid HoldId,
    Guid? TradeId,
    Guid ListingId,
    Guid BidId,
    Guid BidderId,
    long Amount,
    FundHoldStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
);

public sealed record SettlementReceiptVerificationResponse(
    bool Valid,
    string? Reason,
    Guid TradeId,
    SettlementStatus? CurrentStatus
);