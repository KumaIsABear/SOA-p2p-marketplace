using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Wallet.API.Domain.Entities;

namespace Wallet.API.Infrastructure.Persistence.Configurations;

public sealed class FundHoldConfiguration : IEntityTypeConfiguration<FundHold>
{
    public void Configure(EntityTypeBuilder<FundHold> builder)
    {
        builder.ToTable("FundHolds", table =>
        {
            table.HasCheckConstraint("CK_FundHolds_Amount_Positive", "[Amount] > 0");
            table.HasCheckConstraint("CK_FundHolds_Status_Valid", "[Status] IN ('Held', 'Settled', 'Released')");
            table.HasCheckConstraint("CK_FundHolds_Purpose_Valid", "[Purpose] IN ('DirectTrade', 'AuctionBid')");
            table.HasCheckConstraint(
                "CK_FundHolds_Reference_Valid",
                "([Purpose] = 'DirectTrade' AND [TradeId] IS NOT NULL) OR ([Purpose] = 'AuctionBid' AND [BidId] IS NOT NULL AND [ListingId] IS NOT NULL)");
        });

        builder.HasKey(h => h.HoldId);
        builder.Property(h => h.HoldId).ValueGeneratedNever();

        builder.Property(h => h.TradeId);
        builder.Property(h => h.ListingId);
        builder.Property(h => h.BidId);

        builder.Property(h => h.Purpose)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(h => h.BuyerId).IsRequired();
        builder.Property(h => h.Amount).IsRequired();

        builder.Property(h => h.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(h => h.CreatedAt).IsRequired();
        builder.Property(h => h.UpdatedAt).IsRequired();

        builder.HasOne(h => h.BuyerWallet)
            .WithMany(w => w.FundHolds)
            .HasForeignKey(h => h.BuyerId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(h => h.TradeId)
            .IsUnique()
            .HasFilter("[TradeId] IS NOT NULL")
            .HasDatabaseName("UX_FundHolds_TradeId");

        builder.HasIndex(h => h.BidId)
            .IsUnique()
            .HasFilter("[BidId] IS NOT NULL")
            .HasDatabaseName("UX_FundHolds_BidId");

        builder.HasIndex(h => h.ListingId)
            .HasDatabaseName("IX_FundHolds_ListingId");

        builder.HasIndex(h => h.BuyerId)
            .HasDatabaseName("IX_FundHolds_BuyerId");
    }
}