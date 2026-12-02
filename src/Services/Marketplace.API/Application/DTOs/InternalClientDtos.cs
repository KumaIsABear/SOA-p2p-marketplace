using Marketplace.Contracts.V1;

namespace Marketplace.API.Application.DTOs;

public sealed record AuthAccessStatusDto(
    Guid UserId,
    string Role,
    string Status,
    bool CanTrade,
    long Version
);

public sealed record InventoryItemDto(
    Guid ItemId,
    Guid OwnerId,
    Guid GameId,
    string GameCode,
    string GameName,
    Guid TemplateId,
    string ExternalItemCode,
    string Name,
    string ItemMetadataJson,
    bool Tradable,
    int Quantity,
    string Status,
    Guid? ListingId,
    Guid? TradeId
);

public sealed record LockItemRequestDto(
    Guid ListingId,
    Guid ItemId,
    Guid SellerId,
    int Quantity,
    Guid TemplateId
);

public sealed record LockItemResultDto(
    Guid ListingId,
    InventoryItemDto Item,
    DateTimeOffset LockedAt
);

public sealed record UnlockItemRequestDto(
    Guid ItemId,
    Guid SellerId
);

public sealed record ItemLockStatusDto(
    Guid ListingId,
    Guid? ItemId,
    string Status
);

public enum LockCallOutcomeType
{
    Succeeded,
    BusinessRejected,
    UnknownFailure
}

public sealed record LockCallResult(
    LockCallOutcomeType Outcome,
    LockItemResultDto? Data = null,
    int? StatusCode = null,
    string? ErrorCode = null,
    string? ErrorDetail = null
);

public sealed record ItemTransferTraceDto(
    Guid TransferId,
    Guid TradeId,
    Guid GameId,
    Guid ItemId,
    Guid SellerId,
    Guid BuyerId,
    int Quantity,
    string Status,
    DateTimeOffset DeliveredAt,
    string ReceiptSignature,
    TransferReceipt Receipt,
    DateTimeOffset UpdatedAt
);

public sealed record InventoryReceiptVerificationResponseDto(
    bool Valid,
    string? Reason,
    Guid TransferId,
    Guid TradeId,
    string? CurrentStatus
);

public sealed record HoldBidFundsRequestDto(
    Guid ListingId,
    Guid BidId,
    Guid BidderId,
    long Amount
);

public sealed record AttachBidHoldToTradeRequestDto(
    Guid ListingId,
    Guid TradeId,
    Guid BuyerId,
    long Amount
);

public sealed record BidHoldResponseDto(
    Guid HoldId,
    Guid? TradeId,
    Guid ListingId,
    Guid BidId,
    Guid BidderId,
    long Amount,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
);

public enum WalletCallOutcomeType
{
    Succeeded,
    BusinessRejected,
    UnknownFailure
}

public sealed record WalletBidHoldCallResult(
    WalletCallOutcomeType Outcome,
    BidHoldResponseDto? Data = null,
    int? StatusCode = null,
    string? ErrorCode = null,
    string? ErrorDetail = null
);

public sealed record FundHoldDto(
    Guid HoldId,
    Guid? TradeId,
    Guid? ListingId,
    Guid? BidId,
    string Purpose,
    Guid BuyerId,
    long Amount,
    string Status,
    DateTimeOffset UpdatedAt
);

public sealed record WalletTransactionTraceDto(
    Guid EntryId,
    Guid UserId,
    Guid? TradeId,
    Guid? TopUpId,
    long TotalDelta,
    long HoldDelta,
    long? FeeGem,
    string Type,
    DateTimeOffset CreatedAt
);

public sealed record WalletTradeTraceDto(
    Guid TradeId,
    FundHoldDto? Hold,
    string SettlementStatus,
    SettlementReceipt? SettlementReceipt,
    IReadOnlyList<WalletTransactionTraceDto> Entries
);

public sealed record WalletReceiptVerificationResponseDto(
    bool Valid,
    string? Reason,
    Guid TradeId,
    string? CurrentStatus
);