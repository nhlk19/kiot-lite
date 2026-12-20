using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;

namespace KiotLite.Tests.Unit;

public sealed class PricingServiceTests
{
    [Fact]
    public void EvaluateBestPrice_PicksLowestWithoutDoubleStacking()
    {
        // Retail: 120,000; Group (Gara): 105,000; Customer fixed CK: 10% (105,000 * 0.9 = 94,500)
        // Custom SKU: 92,000; Tier >= 24 (all groups): 94,000
        // Lowest must be 92,000 (CUSTOMER_CUSTOM) — must NOT apply 10% on top of 92,000 or 94,000!
        var res = PricingService.EvaluateBestPrice(new PriceEvaluationInput(
            RetailPrice: 120000m,
            GroupFixedPrice: 105000m,
            CustomerCustomPrice: 92000m,
            CustomerFixedDiscountPct: 10m,
            CustomerGroupId: 2,
            IsRetailGroup: false,
            Qty: 24m,
            Tiers:
            [
                new TierPriceRuleInput(null, 24m, "Từ 24 chai", TierDiscountTypes.FixedPrice, 94000m)
            ]));

        Assert.Equal(92000m, res.UnitPrice);
        Assert.Equal(PriceRuleTypes.CustomerCustom, res.PriceRuleType);
    }

    [Fact]
    public void EvaluateBestPrice_RetailCustomerGetsTieredPercentOffWhenThresholdMet()
    {
        // Retail 2,680,000 / Thung; Tier >= 5 Thung: 23% off -> ROUND(2,680,000 * 0.77, 0) = 2,063,600
        var res = PricingService.EvaluateBestPrice(new PriceEvaluationInput(
            RetailPrice: 2680000m,
            GroupFixedPrice: 2400000m,
            CustomerCustomPrice: null,
            CustomerFixedDiscountPct: 0m,
            CustomerGroupId: 2,
            IsRetailGroup: false,
            Qty: 5m,
            Tiers:
            [
                new TierPriceRuleInput(null, 3m, "Ôm 3 thùng", TierDiscountTypes.FixedPrice, 2100000m),
                new TierPriceRuleInput(null, 5m, "Ôm 5 thùng -23%", TierDiscountTypes.PercentOff, 23m)
            ]));

        Assert.Equal(2063600m, res.UnitPrice);
        Assert.Equal(PriceRuleTypes.TieredQty, res.PriceRuleType);
    }

    [Fact]
    public void EvaluateBestPrice_IgnoresTierRestrictedToDifferentGroup()
    {
        var res = PricingService.EvaluateBestPrice(new PriceEvaluationInput(
            RetailPrice: 100000m,
            GroupFixedPrice: null,
            CustomerCustomPrice: null,
            CustomerFixedDiscountPct: 5m, // 95,000
            CustomerGroupId: 1,
            IsRetailGroup: true,
            Qty: 20m,
            Tiers:
            [
                new TierPriceRuleInput(TargetGroupId: 3, MinQty: 10m, "Riêng Đại lý", TierDiscountTypes.FixedPrice, 70000m)
            ]));

        Assert.Equal(95000m, res.UnitPrice);
        Assert.Equal(PriceRuleTypes.CustomerFixedPct, res.PriceRuleType);
    }

    [Fact]
    public void EvaluateBestPrice_AppliesCustomerFixedDiscountOnGroupPriceNotRetail()
    {
        // Retail: 100,000; Group: 80,000; Customer fixed CK: 10% -> 80,000 * 0.9 = 72,000
        var res = PricingService.EvaluateBestPrice(new PriceEvaluationInput(
            RetailPrice: 100000m,
            GroupFixedPrice: 80000m,
            CustomerCustomPrice: null,
            CustomerFixedDiscountPct: 10m,
            CustomerGroupId: 2,
            IsRetailGroup: false,
            Qty: 1m,
            Tiers: []));

        Assert.Equal(72000m, res.UnitPrice);
        Assert.Equal(PriceRuleTypes.CustomerFixedPct, res.PriceRuleType);
    }

    [Fact]
    public void EvaluateBestPrice_IgnoresZeroRetailPriceWhenValidNonZeroCandidateExists()
    {
        // If RETAIL group price is missing/0m while wholesale/custom price is valid > 0, 0m must NOT beat valid prices
        var res = PricingService.EvaluateBestPrice(new PriceEvaluationInput(
            RetailPrice: 0m,
            GroupFixedPrice: 85_000m,
            CustomerCustomPrice: 80_000m,
            CustomerFixedDiscountPct: 0m,
            CustomerGroupId: 2,
            IsRetailGroup: false,
            Qty: 1m,
            Tiers: []));

        Assert.Equal(80_000m, res.UnitPrice);
        Assert.Equal(PriceRuleTypes.CustomerCustom, res.PriceRuleType);
    }

    [Fact]
    public void EvaluateBestPrice_IgnoresZeroPercentDiscountCandidatesWhenBasePriceIsZero()
    {
        var res = PricingService.EvaluateBestPrice(new PriceEvaluationInput(
            RetailPrice: 0m,
            GroupFixedPrice: null,
            CustomerCustomPrice: 150_000m,
            CustomerFixedDiscountPct: 10m,
            CustomerGroupId: 2,
            IsRetailGroup: false,
            Qty: 10m,
            Tiers:
            [
                new TierPriceRuleInput(TargetGroupId: null, MinQty: 5m, "Giảm 10%", TierDiscountTypes.PercentOff, 10m)
            ]));

        Assert.Equal(150_000m, res.UnitPrice);
        Assert.Equal(PriceRuleTypes.CustomerCustom, res.PriceRuleType);
    }
}
