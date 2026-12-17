namespace KiotLite.Web.Domain.Common;

/// <summary>
/// Centralized monetary and proportional allocation helpers using decimal Half-Away-From-Zero rounding.
/// </summary>
public static class MoneyMath
{
    /// <summary>
    /// Rounds a VND monetary amount to integer dong using MidpointRounding.AwayFromZero.
    /// </summary>
    public static decimal RoundVnd(decimal value) =>
        Math.Round(value, 0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Rounds unit cost / moving average cost to 2 decimal places using MidpointRounding.AwayFromZero.
    /// </summary>
    public static decimal RoundUnitCost(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Rounds quantities / UOM factors to 4 decimal places using MidpointRounding.AwayFromZero.
    /// </summary>
    public static decimal RoundQty(decimal value) =>
        Math.Round(value, 4, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Allocates <paramref name="totalAmount"/> proportionally by non-negative <paramref name="weights"/>,
    /// rounding each row to VND and assigning the remainder to the last positive-weight row.
    /// </summary>
    public static decimal[] AllocateProportional(decimal totalAmount, IReadOnlyList<decimal> weights)
    {
        if (weights.Count == 0)
            return [];

        decimal totalWeight = 0m;
        var lastPositiveIdx = -1;
        for (var i = 0; i < weights.Count; i++)
        {
            if (weights[i] < 0m)
                throw new ArgumentOutOfRangeException(nameof(weights), "Allocation weights must be non-negative.");

            if (weights[i] > 0m)
            {
                totalWeight += weights[i];
                lastPositiveIdx = i;
            }
        }

        var result = new decimal[weights.Count];
        if (totalAmount == 0m || lastPositiveIdx < 0 || totalWeight <= 0m)
            return result;

        decimal allocated = 0m;
        for (var i = 0; i < weights.Count; i++)
        {
            if (weights[i] <= 0m || i == lastPositiveIdx)
                continue;

            var remaining = totalAmount - allocated;
            var rawShare = RoundVnd(totalAmount * weights[i] / totalWeight);
            var share = totalAmount > 0m
                ? Math.Clamp(rawShare, 0m, remaining)
                : Math.Clamp(rawShare, remaining, 0m);
            result[i] = share;
            allocated += share;
        }

        result[lastPositiveIdx] = totalAmount - allocated;
        return result;
    }
}
