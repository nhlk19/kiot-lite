using System.Globalization;

namespace KiotLite.Web.Domain.Common;

public static class FormatHelpers
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    public static string Vnd(decimal amount) =>
        $"{MoneyMath.RoundVnd(amount).ToString("#,##0", ViCulture)}đ";

    public static string VndCompact(decimal amount)
    {
        var rounded = MoneyMath.RoundVnd(amount);
        if (rounded == 0m)
            return "0đ";

        var sign = rounded < 0m ? "-" : string.Empty;
        var abs = Math.Abs(rounded);

        if (abs >= 1_000_000_000m)
        {
            var billions = Math.Round(abs / 1_000_000_000m, 1, MidpointRounding.AwayFromZero);
            return $"{sign}{billions.ToString("0.#", ViCulture)}tỷ";
        }

        if (abs >= 1_000_000m)
        {
            var millions = Math.Round(abs / 1_000_000m, 1, MidpointRounding.AwayFromZero);
            if (millions >= 1_000m)
                return $"{sign}{Math.Round(abs / 1_000_000_000m, 1, MidpointRounding.AwayFromZero).ToString("0.#", ViCulture)}tỷ";
            return $"{sign}{millions.ToString("0.#", ViCulture)}tr";
        }

        if (abs >= 1_000m)
        {
            var thousands = Math.Round(abs / 1_000m, 0, MidpointRounding.AwayFromZero);
            if (thousands >= 1_000m)
                return $"{sign}1tr";
            return $"{sign}{thousands.ToString("#,##0", ViCulture)}k";
        }

        return $"{sign}{abs.ToString("0", ViCulture)}đ";
    }

    public static string VndNumber(decimal amount) =>
        MoneyMath.RoundVnd(amount).ToString("#,##0", ViCulture);

    public static string Qty(decimal qty) =>
        qty % 1m == 0m
            ? qty.ToString("0", ViCulture)
            : qty.ToString("0.####", ViCulture);

    public static string StockBreakdown(
        decimal onHandQty,
        string baseUomName,
        IEnumerable<(string UomName, decimal Factor, bool IsBase)> uoms)
    {
        if (onHandQty <= 0m)
            return $"0 {baseUomName}";

        var pack = uoms
            .Where(u => !u.IsBase && u.Factor > 1m)
            .OrderByDescending(u => u.Factor)
            .FirstOrDefault();

        if (string.IsNullOrEmpty(pack.UomName) || onHandQty < pack.Factor)
            return $"{Qty(onHandQty)} {baseUomName}";

        var wholePacks = (long)Math.Floor(onHandQty / pack.Factor);
        var rem = onHandQty - (wholePacks * pack.Factor);
        return rem > 0m
            ? $"{wholePacks} {pack.UomName} + {Qty(rem)} {baseUomName}"
            : $"{wholePacks} {pack.UomName}";
    }
}
