using Marketplace.API.Domain.Enums;
using Marketplace.Contracts.V1;

namespace Marketplace.API.Application.DTOs;

public sealed record CatalogSearchQuery(
    string? Query,
    Guid? GameId,
    ListingType? ListingType,
    long? MinPrice,
    long? MaxPrice,
    string Sort,
    int Page,
    int PageSize
);

public sealed record TradeHistoryQuery(
    string Side,
    TradeStatus Status,
    int Page,
    int PageSize,
    DateTimeOffset? From,
    DateTimeOffset? To
);

public sealed record TradeDto(
    Guid TradeId,
    Guid ListingId,
    Guid GameId,
    Guid BuyerId,
    Guid SellerId,
    Guid ItemId,
    Guid TemplateId,
    Guid? WinningBidId,
    int Quantity,
    long UnitPrice,
    long GrossGem,
    long FeeGem,
    long SellerNetGem,
    TradeStatus Status,
    string? FailureCode,
    bool RequiresReview,
    DateTimeOffset? ConfirmDeadlineAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? DisputedAt,
    string? DisputeReason,
    bool HasTransferReceipt,
    bool HasSettlementReceipt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt
);

public sealed record TradePageDto(
    IReadOnlyList<TradeDto> Items,
    int Page,
    int PageSize,
    long TotalCount
);

public sealed record PurchaseAcceptedDto(
    Guid TradeId,
    Guid ListingId,
    TradeStatus Status,
    long GrossGem,
    long FeeGem,
    long SellerNetGem,
    string StatusUrl
);

public sealed record DisputeTradeRequest(
    string Reason
);

public sealed record ResolveDisputeRequest(
    string Decision,
    string Reason,
    Guid ActorId,
    Guid OperationId
);

public sealed record TradeReceiptDto(
    Guid TradeId,
    Guid ListingId,
    Guid GameId,
    TradeStatus Status,
    TransferReceipt? TransferReceipt,
    SettlementReceipt? SettlementReceipt
);

public sealed record ReceiptCheckResultDto(
    bool Present,
    bool Verified,
    string Message
);

public sealed record ReceiptVerificationDto(
    Guid TradeId,
    bool AllVerified,
    ReceiptCheckResultDto InventoryReceipt,
    ReceiptCheckResultDto WalletReceipt,
    DateTimeOffset VerifiedAt
);

public sealed record SagaStepDto(
    string Step,
    string Outcome,
    DateTimeOffset At,
    string? ErrorCode
);

public sealed record MarketTradeTraceDto(
    TradeDto Trade,
    Guid CorrelationId,
    TransferReceipt? TransferReceipt,
    SettlementReceipt? SettlementReceipt,
    IReadOnlyList<SagaStepDto> Steps
);

public sealed record MarketListingStatsDto(
    long ActiveListingCount,
    DateTimeOffset AsOf
);