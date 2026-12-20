using KiotLite.Web.Domain.Common;

namespace KiotLite.Tests.Unit;

public sealed class MoneyMathTests
{
    [Theory]
    [InlineData(0.5, 1)]
    [InlineData(1.5, 2)]
    [InlineData(2.5, 3)]
    [InlineData(2.49, 2)]
    [InlineData(-0.5, -1)]
    public void RoundVnd_UsesHalfAwayFromZero(double rawInput, double expected)
    {
        var result = MoneyMath.RoundVnd((decimal)rawInput);
        Assert.Equal((decimal)expected, result);
    }

    [Theory]
    [InlineData(10.125, 10.13)]
    [InlineData(10.115, 10.12)]
    [InlineData(10.124, 10.12)]
    public void RoundUnitCost_RoundsToTwoDecimalsHalfAwayFromZero(double rawInput, double expected)
    {
        var result = MoneyMath.RoundUnitCost((decimal)rawInput);
        Assert.Equal((decimal)expected, result);
    }

    [Fact]
    public void AllocateProportional_AssignsRoundingRemainderToLastPositiveWeightRow()
    {
        // 1000 VND across weights [1, 1, 1] -> [333, 333, 334]
        var shares = MoneyMath.AllocateProportional(1000m, [1m, 1m, 1m]);
        Assert.Equal([333m, 333m, 334m], shares);
        Assert.Equal(1000m, shares.Sum());
    }

    [Fact]
    public void AllocateProportional_SkipsTrailingZeroWeightRowForRemainder()
    {
        // Zero-weight trailing row must receive 0, remainder goes to index 1
        var shares = MoneyMath.AllocateProportional(100m, [1m, 2m, 0m]);
        Assert.Equal([33m, 67m, 0m], shares);
        Assert.Equal(100m, shares.Sum());
    }

    [Fact]
    public void AllocateProportional_ThrowsOnNegativeWeight()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MoneyMath.AllocateProportional(100m, [10m, -1m]));
    }

    [Fact]
    public void AllocateProportional_ExtremeSkewedWeights_NeverProducesNegativeLastShare()
    {
        var shares = MoneyMath.AllocateProportional(100_001m, [100_000m, 100_000m, 100_000m, 1m]);
        Assert.Equal(4, shares.Length);
        Assert.All(shares, s => Assert.True(s >= 0m, $"Expected non-negative share, got {s}"));
        Assert.Equal(100_001m, shares.Sum());
    }

    [Fact]
    public void AllocateProportional_EqualSmallWeights_DistributesRemainderWithoutNegatives()
    {
        var shares = MoneyMath.AllocateProportional(3m, [1m, 1m, 1m, 1m, 1m, 1m]);
        Assert.Equal(6, shares.Length);
        Assert.All(shares, s => Assert.True(s >= 0m, $"Expected non-negative share, got {s}"));
        Assert.Equal(3m, shares.Sum());
    }

    [Theory]
    [InlineData(0, "0đ")]
    [InlineData(500, "500đ")]
    [InlineData(850000, "850k")]
    [InlineData(999999, "1tr")]
    [InlineData(4200000, "4,2tr")]
    [InlineData(10000000, "10tr")]
    [InlineData(-1500000, "-1,5tr")]
    [InlineData(1250000000, "1,3tỷ")]
    public void VndCompact_FormatsCompactVietnameseCurrencyUsingDecimal(decimal rawInput, string expected)
    {
        Assert.Equal(expected, FormatHelpers.VndCompact(rawInput));
    }
}
