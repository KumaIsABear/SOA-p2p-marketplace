namespace Wallet.API.Domain.Entities;

public sealed class SettlementReceiptRecord
{
    public Guid TradeId { get; set; }
    public Guid BuyerId { get; set; }
    public Guid SellerId { get; set; }
    public long GrossGem { get; set; }
    public long FeeGem { get; set; }
    public long SellerNetGem { get; set; }
    public string LedgerEntryIdsJson { get; set; } = "[]";
    public DateTimeOffset SettledAt { get; set; }
    public string Signature { get; set; } = string.Empty;
}