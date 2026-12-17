using System.Globalization;

namespace KiotLite.Web.Domain.Common;

public static class FormatHelpers
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    public static string Vnd(decimal amount) =>
        $"{MoneyMath.RoundVnd(amount).ToString("#,##0", ViCulture)}đ";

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
