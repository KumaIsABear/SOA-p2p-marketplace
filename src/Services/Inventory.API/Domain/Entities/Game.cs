namespace Inventory.API.Domain.Entities;

public sealed class Game
{
    public Guid GameId { get; set; }
    public string GameCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<ItemTemplate> Templates { get; set; } = new List<ItemTemplate>();
    public ICollection<Inventory> Inventories { get; set; } = new List<Inventory>();
}