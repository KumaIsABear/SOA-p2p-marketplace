namespace Marketplace.Contracts.V1;

public static class CacheKeys
{
    public const string PlatformFeeConfig = "platform:fee-config";

    public static string ListingLock(Guid listingId) => $"lock:listing:{listingId}";
    public static string Analytics(DateOnly day, Guid gameId, Guid templateId) => $"analytics:{day:yyyy-MM-dd}:{gameId}:{templateId}";
}
