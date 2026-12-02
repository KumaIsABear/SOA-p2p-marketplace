using Marketplace.Contracts.V1;
using Wallet.API.Domain.Enums;

namespace Wallet.API.Application.DTOs;

public sealed record FundHoldDto(
    Guid HoldId,
    Guid? TradeId,
    Guid? ListingId,
    Guid? BidId,
    FundHoldPurpose Purpose,
    Guid BuyerId,
    long Amount,
    FundHoldStatus Status,
    DateTimeOffset UpdatedAt
);

public sealed record WalletTradeTraceResponse(
    Guid TradeId,
    FundHoldDto? Hold,
    SettlementStatus SettlementStatus,
    SettlementReceipt? SettlementReceipt,
    IReadOnlyList<WalletTransactionDto> Entries
);