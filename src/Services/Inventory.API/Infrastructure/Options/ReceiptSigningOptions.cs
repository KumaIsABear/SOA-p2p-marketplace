namespace Inventory.API.Infrastructure.Options;

public sealed class ReceiptSigningOptions
{
    public const string SectionName = "ReceiptSigning";

    public string Secret { get; set; } = string.Empty;
}