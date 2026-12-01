namespace Marketplace.Contracts.V1;

public sealed record TransferReceipt(
    Guid TransferId,
    Guid TradeId,
    Guid GameId,
    Guid ItemId,
    Guid SellerId,
    Guid BuyerId,
    int Quantity,
    DateTimeOffset DeliveredAt,
    string Signature
);

public sealed record SettlementReceipt(
    Guid TradeId,
    Guid BuyerId,
    Guid SellerId,
    long GrossGem,
    long FeeGem,
    long SellerNetGem,
    IReadOnlyList<Guid> LedgerEntryIds,
    DateTimeOffset SettledAt,
    string Signature
);
