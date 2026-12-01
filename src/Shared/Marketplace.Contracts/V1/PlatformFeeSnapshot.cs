namespace Marketplace.Contracts.V1;

public sealed record PlatformFeeSnapshot(
    int FeeBasisPoints,
    long Version,
    DateTimeOffset UpdatedAt
);
