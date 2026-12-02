using Marketplace.API.Domain.Entities;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.API.Infrastructure.Persistence;

public class MarketplaceDbContext : DbContext
{
    public MarketplaceDbContext(DbContextOptions<MarketplaceDbContext> options) : base(options) { }

    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<Bid> Bids => Set<Bid>();
    public DbSet<TradeHistory> TradeHistories => Set<TradeHistory>();
    public DbSet<TradeSagaState> SagaStates => Set<TradeSagaState>();
    public DbSet<SagaStep> SagaSteps => Set<SagaStep>();
    public DbSet<HttpIdempotencyRecord> HttpIdempotencyRecords => Set<HttpIdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Listing>(entity =>
        {
            entity.ToTable("Listings");
            entity.HasKey(x => x.ListingId);

            entity.Property(x => x.GameId).IsRequired();
            entity.Property(x => x.GameCode).HasMaxLength(64).IsRequired();
            entity.Property(x => x.GameName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ExternalItemCode).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ItemName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ItemMetadataJson).HasDefaultValue("[]").IsRequired();
            entity.Property(x => x.ListingType).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Version).IsConcurrencyToken();

            entity.HasIndex(x => new { x.SellerId, x.Status, x.CreatedAt });
            entity.HasIndex(x => new { x.Status, x.UpdatedAt });
            entity.HasIndex(x => new { x.GameId, x.Status });
            entity.HasIndex(x => new { x.ListingType, x.Status, x.EndsAt });
            entity.HasIndex(x => x.ItemId);
        });

        modelBuilder.Entity<Bid>(entity =>
        {
            entity.ToTable("Bids");
            entity.HasKey(x => x.BidId);

            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();

            entity.HasOne<Listing>()
                .WithMany()
                .HasForeignKey(x => x.ListingId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new { x.ListingId, x.CreatedAt });
            entity.HasIndex(x => new { x.BidderId, x.Status });
        });

        modelBuilder.Entity<TradeHistory>(entity =>
        {
            entity.ToTable("Trade_Histories");
            entity.HasKey(x => x.TradeId);

            entity.Property(x => x.GameId).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.FailureCode).HasMaxLength(64);
            entity.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
            entity.Property(x => x.DisputeReason).HasMaxLength(500);

            entity.HasOne<Listing>()
                .WithMany()
                .HasForeignKey(x => x.ListingId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new { x.BuyerId, x.Status, x.CreatedAt });
            entity.HasIndex(x => new { x.SellerId, x.Status, x.CreatedAt });
            entity.HasIndex(x => new { x.Status, x.ConfirmDeadlineAt });
            entity.HasIndex(x => new { x.BuyerId, x.IdempotencyKey }).IsUnique();
            entity.HasIndex(x => x.ListingId)
                .IsUnique()
                .HasFilter("[Status] = 'Completed'");
        });

        modelBuilder.Entity<TradeSagaState>(entity =>
        {
            entity.ToTable("Saga_States");
            entity.HasKey(x => x.CorrelationId);

            entity.Property(x => x.GameId).IsRequired();
            entity.Property(x => x.CurrentState).HasMaxLength(64).IsRequired();
            entity.Property(x => x.FailureReason).HasMaxLength(128);
            entity.Property(x => x.DisputeReason).HasMaxLength(500);

            entity.HasOne<TradeHistory>()
                .WithOne()
                .HasForeignKey<TradeSagaState>(x => x.TradeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => x.TradeId).IsUnique();
            entity.HasIndex(x => new { x.CurrentState, x.UpdatedAt });
        });

        modelBuilder.Entity<SagaStep>(entity =>
        {
            entity.ToTable("Saga_Steps");
            entity.HasKey(x => x.StepId);

            entity.Property(x => x.Step).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Outcome).HasMaxLength(32).IsRequired();
            entity.Property(x => x.ErrorCode).HasMaxLength(64);

            entity.HasOne<TradeHistory>()
                .WithMany()
                .HasForeignKey(x => x.TradeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new { x.TradeId, x.At });
        });

        modelBuilder.Entity<HttpIdempotencyRecord>(entity =>
        {
            entity.ToTable("HttpIdempotencyRecords");
            entity.HasKey(x => x.RecordId);

            entity.Property(x => x.Operation).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ResourceScope).HasMaxLength(128).IsRequired();
            entity.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
            entity.Property(x => x.RequestFingerprint).HasMaxLength(128).IsRequired();
            entity.Property(x => x.ErrorCode).HasMaxLength(64);
            entity.Property(x => x.ErrorDetail).HasMaxLength(500);

            entity.HasIndex(x => new { x.ActorId, x.Operation, x.ResourceScope, x.IdempotencyKey })
                .IsUnique();
        });

        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
    }
}