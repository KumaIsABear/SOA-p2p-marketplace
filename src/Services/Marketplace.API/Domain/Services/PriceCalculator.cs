namespace Marketplace.API.Domain.Services;

public readonly record struct TradeAmounts(long GrossGem, long FeeGem, long SellerNetGem);

public static class PriceCalculator
{
    public const long MinimumListingPriceGem = 10;
    public const long MinimumFeeGem = 5;
    private const long BasisPointsScale = 10_000;

    public static TradeAmounts ComputeTradeAmounts(long unitPrice, int quantity, int feeBasisPoints)
    {
        if (unitPrice <= 0)
            throw new ArgumentOutOfRangeException(nameof(unitPrice));
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity));
        if (feeBasisPoints is < 0 or > 10_000)
            throw new ArgumentOutOfRangeException(nameof(feeBasisPoints));

        long grossGem = checked(unitPrice * quantity);
        return ComputeTradeAmountsFromGross(grossGem, feeBasisPoints);
    }

    public static TradeAmounts ComputeTradeAmountsFromGross(long grossGem, int feeBasisPoints)
    {
        if (grossGem <= 0)
            throw new ArgumentOutOfRangeException(nameof(grossGem));
        if (feeBasisPoints is < 0 or > 10_000)
            throw new ArgumentOutOfRangeException(nameof(feeBasisPoints));

        long rawFee = (long)((Int128)grossGem * feeBasisPoints / BasisPointsScale);
        // Apply 5 Gem minimum TaxBurn floor when platform fee is enabled
        long feeGem = feeBasisPoints > 0
            ? Math.Min(grossGem, Math.Max(MinimumFeeGem, rawFee))
            : 0;
        long sellerNetGem = checked(grossGem - feeGem);

        return new TradeAmounts(grossGem, feeGem, sellerNetGem);
    }
}