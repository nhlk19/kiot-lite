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

        var activeProducts = await db.Products
            .AsNoTracking()
            .Where(p => p.IsActive)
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

        var stockAlerts = new List<StockAlertItemDto>();
        foreach (var p in activeProducts)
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

        var overdueOrders = await db.SalesOrders
            .AsNoTracking()
            .Include(o => o.Customer).ThenInclude(c => c.Group)
            .Where(o => o.Status == DocumentStatuses.Completed
                        && o.RemainingDebt > 0m
                        && o.DueDate != null
                        && o.DueDate < vnToday)
            .ToListAsync(ct);

        var overdueArAlerts = overdueOrders
            .GroupBy(o => o.CustomerId)
            .Select(g =>
            {
                var cust = g.First().Customer;
                var overdueAmt = g.Sum(x => x.RemainingDebt);
                var maxDays = g.Max(x => vnToday.DayNumber - x.DueDate!.Value.DayNumber);
                return new OverdueArAlertItemDto(
                    cust.Id,
                    cust.Name,
                    cust.Phone,
                    cust.Group.Name,
                    cust.CurrentDebt,
                    cust.CreditLimit,
                    overdueAmt,
                    maxDays);
            })
            .OrderByDescending(x => x.MaxOverdueDays)
            .ThenByDescending(x => x.OverdueDebt)
            .ToList();

        var duePos = await db.PurchaseOrders
            .AsNoTracking()
            .Include(p => p.Supplier)
            .Where(p => p.Status == DocumentStatuses.Completed
                        && p.RemainingDebt > 0m
                        && p.DueDate != null
                        && p.DueDate <= soonCutoff)
            .OrderBy(p => p.DueDate)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);

        var dueApAlerts = duePos.Select(p =>
        {
            var due = p.DueDate!.Value;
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
                p.Supplier.Name,
                due,
                p.RemainingDebt,
                isOverdue,
                delta,
                badge);
        }).ToList();

        return new StoreAlertsDto(stockAlerts, overdueArAlerts, dueApAlerts);
    }
}
