using System.Text.Json;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Services;

public sealed record StockAlertItemDto(
    long ProductId,
    string Sku,
    string Name,
    string StorageLocation,
    string BaseUomName,
    decimal OnHandQty,
    decimal ReservedQty,
    decimal AvailableQty,
    decimal MinStock,
    decimal? MaxStock,
    string AlertKind);

public sealed record OverdueArAlertItemDto(
    long CustomerId,
    string Name,
    string? Phone,
    string GroupName,
    decimal CurrentDebt,
    decimal CreditLimit,
    decimal OverdueDebt,
    int MaxOverdueDays);

public sealed record DueApAlertItemDto(
    long PurchaseOrderId,
    string Code,
    long SupplierId,
    string SupplierName,
    DateOnly DueDate,
    decimal RemainingDebt,
    bool IsOverdue,
    int DaysDelta,
    string DueBadge);

public sealed record StoreAlertsDto(
    IReadOnlyList<StockAlertItemDto> StockAlerts,
    IReadOnlyList<OverdueArAlertItemDto> OverdueArAlerts,
    IReadOnlyList<DueApAlertItemDto> DueApAlerts)
{
    public int TotalCount => StockAlerts.Count + OverdueArAlerts.Count + DueApAlerts.Count;
}

public sealed class AlertService(IDbContextFactory<AppDbContext> dbFactory)
{
    public async Task<StoreAlertsDto> GetAlertsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var dueSoonDays = await db.StoreSettings
            .AsNoTracking()
            .Where(s => s.Id == 1)
            .Select(s => (int)s.ApDueSoonDays)
            .FirstOrDefaultAsync(ct);
        if (dueSoonDays < 0) dueSoonDays = 2;

        var vnToday = VietnamClock.TodayDate();
        var soonCutoff = vnToday.AddDays(dueSoonDays);

        var alertedProducts = await db.Products
            .AsNoTracking()
            .Where(p => p.IsActive && (
                ((p.OnHandQty - p.ReservedQty) <= 0m && (p.ReservedQty > 0m || p.MinStock > 0m))
                || (p.MinStock > 0m && (p.OnHandQty - p.ReservedQty) <= p.MinStock)
                || (p.MaxStock != null && p.OnHandQty >= p.MaxStock.Value)))
            .Select(p => new
            {
                p.Id,
                p.Sku,
                p.Name,
                Location = p.StorageLocation ?? "—",
                p.BaseUomName,
                p.OnHandQty,
                p.ReservedQty,
                p.MinStock,
                p.MaxStock
            })
            .ToListAsync(ct);

        var stockAlerts = new List<StockAlertItemDto>(alertedProducts.Count);
        foreach (var p in alertedProducts)
        {
            var avail = p.OnHandQty - p.ReservedQty;
            string? kind = null;
            if (avail <= 0m && (p.ReservedQty > 0m || p.MinStock > 0m))
                kind = "ZERO";
            else if (p.MinStock > 0m && avail <= p.MinStock)
                kind = "LOW";
            else if (p.MaxStock.HasValue && p.OnHandQty >= p.MaxStock.Value)
                kind = "OVER";

            if (kind is not null)
            {
                stockAlerts.Add(new StockAlertItemDto(
                    p.Id,
                    p.Sku,
                    p.Name,
                    p.Location,
                    p.BaseUomName,
                    p.OnHandQty,
                    p.ReservedQty,
                    avail,
                    p.MinStock,
                    p.MaxStock,
                    kind));
            }
        }

        stockAlerts = stockAlerts
            .OrderBy(x => x.AlertKind == "ZERO" ? 0 : x.AlertKind == "LOW" ? 1 : 2)
            .ThenBy(x => x.AvailableQty)
            .ToList();

        var overdueGrouped = await db.SalesOrders
            .AsNoTracking()
            .Where(o => o.Status == DocumentStatuses.Completed
                        && o.RemainingDebt > 0m
                        && o.DueDate != null
                        && o.DueDate < vnToday)
            .GroupBy(o => new
            {
                o.CustomerId,
                o.Customer.Name,
                o.Customer.Phone,
                GroupName = o.Customer.Group.Name,
                o.Customer.CurrentDebt,
                o.Customer.CreditLimit
            })
            .Select(g => new
            {
                g.Key.CustomerId,
                g.Key.Name,
                g.Key.Phone,
                g.Key.GroupName,
                g.Key.CurrentDebt,
                g.Key.CreditLimit,
                OverdueDebt = g.Sum(x => x.RemainingDebt),
                MinDueDate = g.Min(x => x.DueDate!.Value)
            })
            .ToListAsync(ct);

        var overdueArAlerts = overdueGrouped
            .Select(g => new OverdueArAlertItemDto(
                g.CustomerId,
                g.Name,
                g.Phone,
                g.GroupName,
                g.CurrentDebt,
                g.CreditLimit,
                g.OverdueDebt,
                vnToday.DayNumber - g.MinDueDate.DayNumber))
            .OrderByDescending(x => x.MaxOverdueDays)
            .ThenByDescending(x => x.OverdueDebt)
            .ToList();

        var duePos = await db.PurchaseOrders
            .AsNoTracking()
            .Where(p => p.Status == DocumentStatuses.Completed
                        && p.RemainingDebt > 0m
                        && p.DueDate != null
                        && p.DueDate <= soonCutoff)
            .OrderBy(p => p.DueDate)
            .ThenBy(p => p.Id)
            .Select(p => new
            {
                p.Id,
                p.Code,
                p.SupplierId,
                SupplierName = p.Supplier.Name,
                DueDate = p.DueDate!.Value,
                p.RemainingDebt
            })
            .ToListAsync(ct);

        var dueApAlerts = duePos.Select(p =>
        {
            var due = p.DueDate;
            var isOverdue = due < vnToday;
            var delta = isOverdue ? vnToday.DayNumber - due.DayNumber : due.DayNumber - vnToday.DayNumber;
            var badge = isOverdue
                ? $"Quá hạn {delta} ngày"
                : delta == 0
                    ? "Đến hạn hôm nay"
                    : $"Sắp đến hạn ({delta} ngày)";
            return new DueApAlertItemDto(
                p.Id,
                p.Code,
                p.SupplierId,
                p.SupplierName,
                due,
                p.RemainingDebt,
                isOverdue,
                delta,
                badge);
        }).ToList();

        return new StoreAlertsDto(stockAlerts, overdueArAlerts, dueApAlerts);
    }

    public const string SeenAlertsStorageKey = "kiot_seen_alerts_v1";

    public static string GetKey(StockAlertItemDto s) =>
        $"S:{s.ProductId}:{s.AlertKind}:{FormatHelpers.Qty(s.AvailableQty)}:{FormatHelpers.Qty(s.OnHandQty)}";

    public static string GetKey(OverdueArAlertItemDto ar) =>
        $"AR:{ar.CustomerId}:{ar.MaxOverdueDays}:{Math.Round(ar.OverdueDebt, 0, MidpointRounding.AwayFromZero)}";

    public static string GetKey(DueApAlertItemDto ap) =>
        $"AP:{ap.PurchaseOrderId}:{(ap.IsOverdue ? 1 : 0)}:{Math.Round(ap.RemainingDebt, 0, MidpointRounding.AwayFromZero)}";

    public static string GetStockActionHref(StockAlertItemDto s) =>
        s.AlertKind == "OVER" ? $"/products/{s.ProductId}" : $"/purchases?productId={s.ProductId}";

    public static int CountUnread(StoreAlertsDto alerts, IReadOnlySet<string> seenKeys) =>
        alerts.StockAlerts.Count(s => !seenKeys.Contains(GetKey(s)))
        + alerts.OverdueArAlerts.Count(ar => !seenKeys.Contains(GetKey(ar)))
        + alerts.DueApAlerts.Count(ap => !seenKeys.Contains(GetKey(ap)));

    public static void AddAllKeys(StoreAlertsDto alerts, ISet<string> seenKeys)
    {
        foreach (var key in GetAllKeys(alerts))
            seenKeys.Add(key);
    }

    public static void PruneSeenKeys(StoreAlertsDto alerts, ISet<string> seenKeys)
    {
        if (seenKeys.Count == 0)
            return;

        seenKeys.IntersectWith(GetAllKeys(alerts));
    }

    public static HashSet<string> DeserializeSeenKeys(string? rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
            return new HashSet<string>(StringComparer.Ordinal);

        try
        {
            var arr = JsonSerializer.Deserialize<List<string?>>(rawJson);
            return arr is { Count: > 0 }
                ? new HashSet<string>(arr.Where(s => !string.IsNullOrWhiteSpace(s))!, StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }
    }

    public static string SerializeSeenKeys(StoreAlertsDto alerts, ISet<string> seenKeys, int maxCount = 200)
    {
        PruneSeenKeys(alerts, seenKeys);
        return JsonSerializer.Serialize(seenKeys.Take(maxCount));
    }

    private static HashSet<string> GetAllKeys(StoreAlertsDto alerts)
    {
        var keys = new HashSet<string>(alerts.TotalCount, StringComparer.Ordinal);
        foreach (var s in alerts.StockAlerts) keys.Add(GetKey(s));
        foreach (var ar in alerts.OverdueArAlerts) keys.Add(GetKey(ar));
        foreach (var ap in alerts.DueApAlerts) keys.Add(GetKey(ap));
        return keys;
    }
}
