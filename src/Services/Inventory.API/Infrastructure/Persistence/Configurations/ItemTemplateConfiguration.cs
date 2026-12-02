using Inventory.API.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.API.Infrastructure.Persistence.Configurations;

public sealed class ItemTemplateConfiguration : IEntityTypeConfiguration<ItemTemplate>
{
    public void Configure(EntityTypeBuilder<ItemTemplate> builder)
    {
        builder.ToTable("ItemTemplates");
        builder.HasKey(x => x.TemplateId);
        builder.Property(x => x.GameId).IsRequired();
        builder.Property(x => x.ExternalItemCode).IsRequired().HasMaxLength(100);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Tradable).IsRequired();
        builder.HasOne(x => x.Game)
            .WithMany(x => x.Templates)
            .HasForeignKey(x => x.GameId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.GameId, x.ExternalItemCode })
            .IsUnique()
            .HasDatabaseName("UX_ItemTemplates_Game_ExternalCode");
    }
}