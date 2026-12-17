namespace KiotLite.Web.Validators;

/// <summary>
/// Centralized upper/lower validation limits aligned with PostgreSQL NUMERIC(18,0)/(18,4) and DATE bounds.
/// </summary>
public static class ValidationLimits
{
    public const decimal MaxVnd = 999_999_999_999_999m;
    public const decimal MaxQty = 999_999_999m;
    public const int MaxPaymentDays = 3650;
    public static readonly DateOnly MinValidDate = new(2000, 1, 1);
    public static readonly DateOnly MaxValidDate = new(2100, 12, 31);

    public static bool IsValidBusinessDate(DateOnly date) =>
        date >= MinValidDate && date <= MaxValidDate;

    public static bool IsValidOptionalDate(DateOnly? date) =>
        !date.HasValue || IsValidBusinessDate(date.Value);

    public static (DateOnly From, DateOnly To) ClampFilterRange(DateOnly from, DateOnly to)
    {
        var minFilter = new DateOnly(1900, 1, 1);
        var maxFilter = MaxValidDate;
        var f = from < minFilter ? minFilter : (from > maxFilter ? maxFilter : from);
        var t = to < minFilter ? minFilter : (to > maxFilter ? maxFilter : to);
        return f > t ? (t, f) : (f, t);
    }
}
