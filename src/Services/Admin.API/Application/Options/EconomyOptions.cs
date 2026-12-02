namespace Admin.API.Application.Options;

public sealed class EconomyOptions {
    public const string SectionName = "Economy";

    public int DefaultFeeBasisPoints { get; init; } = 500;
}