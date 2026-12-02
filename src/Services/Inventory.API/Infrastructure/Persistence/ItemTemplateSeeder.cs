using Inventory.API.Domain.Entities;
using Inventory.API.Domain.Seed;
using Microsoft.EntityFrameworkCore;

namespace Inventory.API.Infrastructure.Persistence;

public static class ItemTemplateSeeder
{
    private static readonly IReadOnlyList<(Guid GameId, string GameCode, string Name)> DefaultGames =
    [
        (GameSeedIds.ChronoBlade, "CHRONO_BLADE", "Chrono Blade"),
        (GameSeedIds.AetherRealm, "AETHER_REALM", "Aether Realm")
    ];

    private static readonly IReadOnlyList<(Guid TemplateId, Guid GameId, string ExternalItemCode, string Name, bool Tradable)> DefaultTemplates =
    [
        (ItemTemplateSeedIds.ChronoLongsword, GameSeedIds.ChronoBlade, "CB_LONGSWORD_01", "Longsword", true),
        (ItemTemplateSeedIds.AegisKnightShield, GameSeedIds.ChronoBlade, "CB_SHIELD_01", "Aegis Knight Shield", true),
        (ItemTemplateSeedIds.GreaterHealingPotion, GameSeedIds.ChronoBlade, "CB_POTION_01", "Greater Healing Potion", true),
        (ItemTemplateSeedIds.StarlightOre, GameSeedIds.ChronoBlade, "CB_ORE_01", "Starlight Ore", true),
        (ItemTemplateSeedIds.SoulboundStarterBlade, GameSeedIds.ChronoBlade, "CB_SOULBOUND_01", "Soulbound Starter Blade", false),
        (ItemTemplateSeedIds.AetherLongsword, GameSeedIds.AetherRealm, "AR_LONGSWORD_01", "Longsword", true),
        (ItemTemplateSeedIds.FrostCrystalStaff, GameSeedIds.AetherRealm, "AR_STAFF_01", "Frost Crystal Staff", true)
    ];

    public static async Task SeedAsync(InventoryDbContext dbContext, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;

        var existingGameIds = await dbContext.Games.AsNoTracking().Select(x => x.GameId).ToHashSetAsync(cancellationToken);
        var missingGames = DefaultGames
            .Where(g => !existingGameIds.Contains(g.GameId))
            .Select(g => new Game
            {
                GameId = g.GameId,
                GameCode = g.GameCode,
                Name = g.Name,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            })
            .ToList();

        if (missingGames.Count > 0)
        {
            dbContext.Games.AddRange(missingGames);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var existingTemplateIds = await dbContext.ItemTemplates.AsNoTracking().Select(x => x.TemplateId).ToHashSetAsync(cancellationToken);
        var missingTemplates = DefaultTemplates
            .Where(t => !existingTemplateIds.Contains(t.TemplateId))
            .Select(t => new ItemTemplate
            {
                TemplateId = t.TemplateId,
                GameId = t.GameId,
                ExternalItemCode = t.ExternalItemCode,
                Name = t.Name,
                Tradable = t.Tradable
            })
            .ToList();

        if (missingTemplates.Count > 0)
        {
            dbContext.ItemTemplates.AddRange(missingTemplates);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}