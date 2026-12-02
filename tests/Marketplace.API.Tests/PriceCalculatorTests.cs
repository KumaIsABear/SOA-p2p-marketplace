using Marketplace.API.Domain.Services;

namespace Marketplace.API.Tests;

public sealed class PriceCalculatorTests
{
    [Theory]
    [InlineData(1000, 1, 500, 1000, 50, 950)]
    [InlineData(19, 1, 500, 19, 0, 19)]
    [InlineData(333, 3, 500, 999, 49, 950)]
    public void ComputeTradeAmounts_FloorsFeeAndPreservesInvariant(
        long unitPrice, int quantity, int feeBps, long gross, long fee, long net)
    {
        var amounts = PriceCalculator.ComputeTradeAmounts(unitPrice, quantity, feeBps);
        Assert.Equal(gross, amounts.GrossGem);
        Assert.Equal(fee, amounts.FeeGem);
        Assert.Equal(net, amounts.SellerNetGem);
        Assert.Equal(amounts.GrossGem, amounts.FeeGem + amounts.SellerNetGem);
    }

    [Theory]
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