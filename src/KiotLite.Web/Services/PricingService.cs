using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Services;

public sealed record PriceCandidate(string RuleType, string Label, decimal Price);

public sealed record ResolvedPriceResult(
    decimal UnitPrice,
    string PriceRuleType,
    string RuleLabel,
    IReadOnlyList<PriceCandidate> Candidates);

public sealed record TierPriceRuleInput(
    long? TargetGroupId,
    decimal MinQty,
    string? TierName,
    string DiscountType,
    decimal DiscountValue);

public sealed record PriceEvaluationInput(
    decimal RetailPrice,
    decimal? GroupFixedPrice,
    decimal? CustomerCustomPrice,
    decimal CustomerFixedDiscountPct,
    long CustomerGroupId,
    bool IsRetailGroup,
    decimal Qty,
    IReadOnlyList<TierPriceRuleInput> Tiers);

public sealed class PricingService(IDbContextFactory<AppDbContext> dbFactory)
{
    /// <summary>
    /// Pure deterministic MIN pricing engine (FSD 2.2): picks the single lowest valid candidate without double-stacking.
    /// </summary>
    public static ResolvedPriceResult EvaluateBestPrice(PriceEvaluationInput input)
    {
        var retailPrice = MoneyMath.RoundVnd(Math.Max(0m, input.RetailPrice));
        var candidates = new List<PriceCandidate>(5);
        if (retailPrice > 0m)
        {
            candidates.Add(new PriceCandidate(PriceRuleTypes.RetailBase, "Niêm yết", retailPrice));
        }

        decimal? groupPrice = null;
        if (!input.IsRetailGroup && input.GroupFixedPrice is > 0m)
        {
            groupPrice = MoneyMath.RoundVnd(input.GroupFixedPrice.Value);
            candidates.Add(new PriceCandidate(PriceRuleTypes.GroupFixed, "Giá nhóm", groupPrice.Value));
        }

        if (input.Tiers.Count > 0 && input.Qty > 0m)
        {
            decimal? bestTierPrice = null;
            string? bestTierName = null;

            foreach (var t in input.Tiers)
            {
                if (input.Qty < t.MinQty)
                    continue;

                if (t.TargetGroupId.HasValue && t.TargetGroupId.Value != input.CustomerGroupId)
                    continue;

                if (t.DiscountType == TierDiscountTypes.PercentOff && retailPrice <= 0m)
                    continue;

                var tierPrice = t.DiscountType == TierDiscountTypes.PercentOff
                    ? MoneyMath.RoundVnd(retailPrice * (1m - t.DiscountValue / 100m))
                    : MoneyMath.RoundVnd(t.DiscountValue);

                tierPrice = Math.Max(0m, tierPrice);
                if (!bestTierPrice.HasValue || tierPrice < bestTierPrice.Value)
                {
                    bestTierPrice = tierPrice;
                    bestTierName = string.IsNullOrWhiteSpace(t.TierName) ? "Mua nhiều" : t.TierName!;
                }
            }

            if (bestTierPrice.HasValue)
            {
                candidates.Add(new PriceCandidate(PriceRuleTypes.TieredQty, bestTierName!, bestTierPrice.Value));
            }
        }

        if (input.CustomerCustomPrice is >= 0m)
        {
            var customPrice = MoneyMath.RoundVnd(input.CustomerCustomPrice.Value);
            candidates.Add(new PriceCandidate(PriceRuleTypes.CustomerCustom, "Giá riêng", customPrice));
        }

        if (input.CustomerFixedDiscountPct > 0m)
        {
            var baseForPct = groupPrice ?? retailPrice;
            if (baseForPct > 0m)
            {
                var pctPrice = Math.Max(0m, MoneyMath.RoundVnd(baseForPct * (1m - input.CustomerFixedDiscountPct / 100m)));
                candidates.Add(new PriceCandidate(PriceRuleTypes.CustomerFixedPct, $"Giảm -{input.CustomerFixedDiscountPct:0.##}%", pctPrice));
            }
        }

        if (candidates.Count == 0)
        {
            candidates.Add(new PriceCandidate(PriceRuleTypes.RetailBase, "Niêm yết", 0m));
        }

        // Priority tie-break when two valid prices are equal
        var priorityOrder = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [PriceRuleTypes.CustomerCustom] = 0,
            [PriceRuleTypes.TieredQty] = 1,
            [PriceRuleTypes.GroupFixed] = 2,
            [PriceRuleTypes.CustomerFixedPct] = 3,
            [PriceRuleTypes.RetailBase] = 4
        };

        var winner = candidates
            .OrderBy(c => c.Price)
            .ThenBy(c => priorityOrder.GetValueOrDefault(c.RuleType, 99))
            .First();

        return new ResolvedPriceResult(winner.Price, winner.RuleType, winner.Label, candidates);
    }

    public async Task<ResolvedPriceResult> ResolvePriceAsync(
        long customerId,
        long productId,
        long uomId,
        decimal qty,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var customer = customerId > 0
            ? await db.Customers
                .AsNoTracking()
                .Include(c => c.Group)
                .FirstOrDefaultAsync(c => c.Id == customerId, ct)
            : null;

        var groupId = customer?.GroupId ?? 0L;
        var isRetailGroup = customer?.Group?.Code is null or "RETAIL";
        var fixedDiscountPct = customer?.FixedDiscountPct ?? 0m;

        var groupPrices = await db.ProductGroupPrices
            .AsNoTracking()
            .Include(p => p.CustomerGroup)
            .Where(p => p.ProductId == productId && p.UomId == uomId)
            .ToListAsync(ct);

        var retailPrice = groupPrices
            .FirstOrDefault(p => p.CustomerGroup.Code == "RETAIL")?.Price ?? 0m;

        var groupFixedPrice = isRetailGroup
            ? null
            : groupPrices.FirstOrDefault(p => p.CustomerGroupId == groupId && p.CustomerGroup.Code != "RETAIL")?.Price;

        var customPrice = customer is null
            ? null
            : await db.CustomerCustomPrices
                .AsNoTracking()
                .Where(c => c.CustomerId == customerId && c.ProductId == productId && c.UomId == uomId)
                .Select(c => (decimal?)c.CustomPrice)
                .FirstOrDefaultAsync(ct);

        var tiers = await db.ProductTieredPrices
            .AsNoTracking()
            .Where(t => t.ProductId == productId && t.UomId == uomId)
            .Select(t => new TierPriceRuleInput(t.TargetGroupId, t.MinQty, t.TierName, t.DiscountType, t.DiscountValue))
            .ToListAsync(ct);

        return EvaluateBestPrice(new PriceEvaluationInput(
            RetailPrice: retailPrice,
            GroupFixedPrice: groupFixedPrice,
            CustomerCustomPrice: customPrice,
            CustomerFixedDiscountPct: fixedDiscountPct,
            CustomerGroupId: groupId,
            IsRetailGroup: isRetailGroup,
            Qty: qty,
            Tiers: tiers));
    }
}
