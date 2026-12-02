using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Wallet.API.Domain.Entities;

namespace Wallet.API.Infrastructure.Persistence.Configurations;

public sealed class SettlementReceiptRecordConfiguration : IEntityTypeConfiguration<SettlementReceiptRecord>
{
    public void Configure(EntityTypeBuilder<SettlementReceiptRecord> builder)
    {
        builder.ToTable("SettlementReceipts", table =>
        {
            table.HasCheckConstraint("CK_SettlementReceipts_GrossGem_Positive", "[GrossGem] > 0");
            table.HasCheckConstraint("CK_SettlementReceipts_FeeGem_NonNegative", "[FeeGem] >= 0");
            table.HasCheckConstraint("CK_SettlementReceipts_SellerNetGem_NonNegative", "[SellerNetGem] >= 0");
        });

        builder.HasKey(r => r.TradeId);
        builder.Property(r => r.TradeId).ValueGeneratedNever();

        builder.Property(r => r.BuyerId).IsRequired();
        builder.Property(r => r.SellerId).IsRequired();
        builder.Property(r => r.GrossGem).IsRequired();
        builder.Property(r => r.FeeGem).IsRequired();
        builder.Property(r => r.SellerNetGem).IsRequired();
        builder.Property(r => r.LedgerEntryIdsJson).IsRequired().HasMaxLength(512);
        builder.Property(r => r.SettledAt).IsRequired();
        builder.Property(r => r.Signature).IsRequired().HasMaxLength(128);
    }
}