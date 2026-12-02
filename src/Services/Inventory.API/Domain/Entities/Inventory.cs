namespace Inventory.API.Domain.Entities;

public sealed class Inventory
{
    public Guid UserId { get; set; }
    public Guid GameId { get; set; }
    public int Capacity { get; set; }
    public int ReservedSlots { get; set; }
    public long Version { get; set; }

    public Game Game { get; set; } = null!;
    public ICollection<InventoryItem> Items { get; set; } = new List<InventoryItem>();
}