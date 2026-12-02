namespace Inventory.API.Domain.Entities;

public sealed class ItemTemplate
{
    public Guid TemplateId { get; set; }
    public Guid GameId { get; set; }
    public string ExternalItemCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool Tradable { get; set; }

    public Game Game { get; set; } = null!;
    public ICollection<InventoryItem> Items { get; set; } = new List<InventoryItem>();
}