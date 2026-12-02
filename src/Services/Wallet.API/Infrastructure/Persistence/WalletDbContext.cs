using MassTransit;
using Microsoft.EntityFrameworkCore;
using Wallet.API.Domain.Entities;

namespace Wallet.API.Infrastructure.Persistence;

public sealed class WalletDbContext : DbContext
{
    public WalletDbContext(DbContextOptions<WalletDbContext> options)
        : base(options)
    {
    }

    public DbSet<Domain.Entities.Wallet> Wallets => Set<Domain.Entities.Wallet>();
    public DbSet<FundHold> FundHolds => Set<FundHold>();
    public DbSet<WalletTransaction> WalletTransactions => Set<WalletTransaction>();
    public DbSet<SettlementReceiptRecord> SettlementReceipts => Set<SettlementReceiptRecord>();
    public DbSet<TopUpOrder> TopUpOrders => Set<TopUpOrder>();
    public DbSet<HttpIdempotencyRecord> HttpIdempotencyRecords => Set<HttpIdempotencyRecord>();
    public DbSet<WalletOperationRejection> WalletOperationRejections => Set<WalletOperationRejection>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(WalletDbContext).Assembly);
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
    }
}