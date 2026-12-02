using Admin.API.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Admin.API.Infrastructure.Persistence;

public sealed class AdminDbContext : DbContext {
    public AdminDbContext(DbContextOptions<AdminDbContext> options) : base(options) { }

    public DbSet<PlatformFeeConfig> PlatformFeeConfigs => Set<PlatformFeeConfig>();
    public DbSet<PlatformFeeConfigAudit> PlatformFeeConfigAudits => Set<PlatformFeeConfigAudit>();
    public DbSet<TradeFact> TradeFacts => Set<TradeFact>();
    public DbSet<MarketDailySummary> MarketDailySummaries => Set<MarketDailySummary>();
    public DbSet<ModerationAction> ModerationActions => Set<ModerationAction>();
    public DbSet<HttpIdempotencyRecord> HttpIdempotencyRecords => Set<HttpIdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) {
        modelBuilder.Entity<PlatformFeeConfig>(entity => {
            entity.ToTable("Platform_Fee_Configs", table => {
                table.HasCheckConstraint("CK_Platform_Fee_Configs_FeeBps_Range", "[FeeBasisPoints] >= 0 AND [FeeBasisPoints] <= 5000");
                table.HasCheckConstraint("CK_Platform_Fee_Configs_Version_Positive", "[Version] >= 1");
            });

            entity.HasKey(c => c.ConfigId);
            entity.Property(c => c.ConfigId).ValueGeneratedNever();
            entity.Property(c => c.FeeBasisPoints).IsRequired();
            entity.Property(c => c.Version).IsRequired().IsConcurrencyToken();
            entity.Property(c => c.UpdatedAt).IsRequired();
        });

        modelBuilder.Entity<PlatformFeeConfigAudit>(entity => {
            entity.ToTable("Platform_Fee_Config_Audits");

            entity.HasKey(a => a.AuditId);
            entity.Property(a => a.ConfigId).IsRequired();
            entity.Property(a => a.ActorId).IsRequired();
            entity.Property(a => a.FeeBasisPoints).IsRequired();
            entity.Property(a => a.Version).IsRequired();
            entity.Property(a => a.Reason).IsRequired().HasMaxLength(500);
            entity.Property(a => a.CreatedAt).IsRequired();

            entity.HasIndex(a => new { a.ConfigId, a.Version });

            entity.HasOne(a => a.Config)
                .WithMany(c => c.Audits)
                .HasForeignKey(a => a.ConfigId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TradeFact>(entity => {
            entity.ToTable("Trade_Facts", table => {
                table.HasCheckConstraint("CK_Trade_Facts_Quantity_Positive", "[Quantity] >= 1");
                table.HasCheckConstraint("CK_Trade_Facts_GrossGem_Positive", "[GrossGem] >= 1");
                table.HasCheckConstraint("CK_Trade_Facts_FeeGem_NonNegative", "[FeeGem] >= 0");
            });

            entity.HasKey(tf => tf.TradeId);
            entity.Property(tf => tf.GameId).IsRequired();
            entity.Property(tf => tf.TemplateId).IsRequired();
            entity.Property(tf => tf.GrossGem).IsRequired();
            entity.Property(tf => tf.FeeGem).IsRequired();
            entity.Property(tf => tf.Quantity).IsRequired();
            entity.Property(tf => tf.CompletedAt).IsRequired();

            entity.HasIndex(tf => new { tf.GameId, tf.TemplateId, tf.CompletedAt });
            entity.HasIndex(tf => new { tf.TemplateId, tf.CompletedAt });
            entity.HasIndex(tf => tf.CompletedAt);
        });

        modelBuilder.Entity<MarketDailySummary>(entity => {
            entity.ToTable("Market_Daily_Summaries", table => {
                table.HasCheckConstraint("CK_Market_Daily_Summaries_ReferencePrice_Positive", "[ReferencePrice] >= 1");
            });

            entity.HasKey(s => new { s.Day, s.GameId, s.TemplateId });
            entity.Property(s => s.Day).HasColumnType("date").IsRequired();
            entity.Property(s => s.GameId).IsRequired();
            entity.Property(s => s.TemplateId).IsRequired();
            entity.Property(s => s.TradeCount).IsRequired();
            entity.Property(s => s.TotalGrossGem).IsRequired();
            entity.Property(s => s.TotalFeeGem).IsRequired();
            entity.Property(s => s.Volume).IsRequired();
            entity.Property(s => s.ReferencePrice).IsRequired();
            entity.Property(s => s.UpdatedAt).IsRequired();

            entity.HasIndex(s => new { s.GameId, s.TemplateId, s.Day });
        });

        modelBuilder.Entity<ModerationAction>(entity => {
            entity.ToTable("Moderation_Actions");

            entity.HasKey(m => m.ActionId);
            entity.Property(m => m.OperationId).IsRequired();
            entity.Property(m => m.ActorId).IsRequired();
            entity.Property(m => m.TargetUserId).IsRequired();
            entity.Property(m => m.Action).IsRequired().HasMaxLength(64);
            entity.Property(m => m.Reason).IsRequired().HasMaxLength(500);
            entity.Property(m => m.Status).IsRequired().HasMaxLength(32);
            entity.Property(m => m.CreatedAt).IsRequired();
            entity.Property(m => m.UpdatedAt).IsRequired();

            entity.HasIndex(m => m.OperationId).IsUnique();
            entity.HasIndex(m => m.TargetUserId);
        });

        modelBuilder.Entity<HttpIdempotencyRecord>(entity => {
            entity.ToTable("HttpIdempotencyRecords");

            entity.HasKey(r => r.Id);
            entity.Property(r => r.ActorId).IsRequired().HasMaxLength(100);
            entity.Property(r => r.Operation).IsRequired().HasMaxLength(100);
            entity.Property(r => r.ResourceScope).IsRequired().HasMaxLength(200);
            entity.Property(r => r.IdempotencyKey).IsRequired().HasMaxLength(128);
            entity.Property(r => r.RequestFingerprint).IsRequired().HasMaxLength(128);
            entity.Property(r => r.StatusCode).IsRequired();
            entity.Property(r => r.ResponseBody).IsRequired();
            entity.Property(r => r.CreatedAt).IsRequired();

            entity.HasIndex(r => new { r.ActorId, r.Operation, r.ResourceScope, r.IdempotencyKey })
                .IsUnique()
                .HasDatabaseName("UX_HttpIdempotencyRecords_ScopeKey");
        });
    }
}