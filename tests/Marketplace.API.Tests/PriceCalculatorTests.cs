using Marketplace.API.Domain.Services;

namespace Marketplace.API.Tests;

public sealed class PriceCalculatorTests
{
    [Theory]
    [InlineData(10, 1, 500, 10, 5, 5)]
    [InlineData(19, 1, 500, 19, 5, 14)]
    [InlineData(99, 1, 500, 99, 5, 94)]
    [InlineData(100, 1, 500, 100, 5, 95)]
    [InlineData(1000, 1, 500, 1000, 50, 950)]
    [InlineData(333, 3, 500, 999, 49, 950)]
    public void ComputeTradeAmounts_AppliesMinimumFeeFloorAndPreservesInvariant(
        long unitPrice, int quantity, int feeBps, long gross, long fee, long net)
    {
        var amounts = PriceCalculator.ComputeTradeAmounts(unitPrice, quantity, feeBps);
        Assert.Equal(gross, amounts.GrossGem);
        Assert.Equal(fee, amounts.FeeGem);
        Assert.Equal(net, amounts.SellerNetGem);
        Assert.Equal(amounts.GrossGem, amounts.FeeGem + amounts.SellerNetGem);
    }

    [Theory]
    [InlineData(50, 500, 50, 5, 45)]
    [InlineData(1500, 500, 1500, 75, 1425)]
    [InlineData(1500, 1000, 1500, 150, 1350)]
    [InlineData(100, 0, 100, 0, 100)]
    public void ComputeTradeAmountsFromGross_ComputesDynamicFee(
        long grossGem, int feeBps, long expectedGross, long expectedFee, long expectedNet)
    {
        var amounts = PriceCalculator.ComputeTradeAmountsFromGross(grossGem, feeBps);
        Assert.Equal(expectedGross, amounts.GrossGem);
        Assert.Equal(expectedFee, amounts.FeeGem);
        Assert.Equal(expectedNet, amounts.SellerNetGem);
        Assert.Equal(amounts.GrossGem, amounts.FeeGem + amounts.SellerNetGem);
    }

    [Theory]
    [InlineData(1000, 0)]
    [InlineData(1000, -1)]
    [InlineData(0, 1)]
    public void UT02_ComputeTradeAmounts_RejectsNonPositiveUnitPriceOrQuantity(long unitPrice, int quantity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PriceCalculator.ComputeTradeAmounts(unitPrice, quantity, 500));
    }

    [Fact]
    public void ComputeTradeAmounts_ThrowsOnOverflow()
    {
        Assert.Throws<OverflowException>(() => PriceCalculator.ComputeTradeAmounts(long.MaxValue, 2, 500));
    }
}