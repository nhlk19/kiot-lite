using System.Globalization;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Validators;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Services;

#region DTOs

public sealed record ChartBucketDto(
    string Label,
    decimal Revenue,
    decimal GrossProfit,
    decimal Expense);

public sealed record SegmentComparisonBarDto(
    string Label,
    decimal Retail,
    decimal Wholesale);

public sealed record DashboardWalletCardDto(
    long Id,
    string Code,
    string Name,
    string? BankName,
    string? AccountNo,
    decimal CurrentBalance);

public sealed record DashboardDto(
    decimal TodayNetRevenue,
    decimal TodayRetailRevenue,
    decimal TodayWholesaleRevenue,
    decimal RevenueChangePctVsYesterday,
    decimal TodayGrossProfit,
    decimal TodayCogs,
    decimal TodayGrossMarginPct,
    decimal TotalArDebt,
    decimal OverdueArDebt,
    int OverdueCustomerCount,
    decimal TotalApDebt,
    decimal DueSoonOrOverdueApDebt,
    int DueApOrderCount,
    decimal TotalCashBalance,
    IReadOnlyList<DashboardWalletCardDto> Wallets,
    IReadOnlyList<ChartBucketDto> BarBuckets,
    IReadOnlyList<SegmentComparisonBarDto> SegmentBars,
    StoreAlertsDto Alerts);

public sealed record PnlWholesaleSubgroupDto(
    string GroupCode,
    string GroupName,
    int OrderCount,
    decimal NetRevenue,
    decimal NetCogs,
    decimal GrossProfit,
    decimal GrossMarginPct);

public sealed record PnlReportDto(
    DateOnly FromDate,
    DateOnly ToDate,
    bool IncludeStockAdj,
    decimal GrossSalesTotal,
    decimal ReturnsTotal,
    decimal NetRevenueTotal,
    decimal CogsTotal,
    decimal GrossProfitTotal,
    decimal DirectRetailExpense,
    decimal DirectWholesaleExpense,
    decimal SharedExpenseTotal,
    decimal OtherPnlIncome,
    decimal StockTakeDiffTotal,
    decimal PurchaseReturnVarianceTotal,
    decimal RawStockAdjTotal,
    decimal EffectiveStockAdj,
    decimal RetailNetRevenue,
    decimal WholesaleNetRevenue,
    decimal RetailCogs,
    decimal WholesaleCogs,
    decimal RetailGrossProfit,
    decimal WholesaleGrossProfit,
    decimal SharedRetailAllocated,
    decimal SharedWholesaleAllocated,
    decimal StockAdjRetailAllocated,
    decimal StockAdjWholesaleAllocated,
    decimal RetailNetProfit,
    decimal WholesaleNetProfit,
    decimal NetProfitTotal,
    decimal RetailRevenueSharePct,
    decimal WholesaleRevenueSharePct,
    IReadOnlyList<PnlWholesaleSubgroupDto> WholesaleSubgroups);

public sealed record InventoryXntRowDto(
    long ProductId,
    string Sku,
    string Name,
    string CategoryName,
    string StorageLocation,
    string BaseUomName,
    decimal OpeningQty,
    decimal InQty,
    decimal OutQty,
    decimal AdjQty,
    decimal ClosingQty,
    decimal AvgCostPrice,
    decimal InventoryValue);

public sealed record InventoryReportDto(
    DateOnly FromDate,
    DateOnly ToDate,
    IReadOnlyList<InventoryXntRowDto> Rows,
    decimal TotalInventoryValue);

public sealed record DebtAgingRowDto(
    long PartyId,
    string PartyCode,
    string PartyName,
    string? Phone,
    decimal InTerm,
    decimal Overdue1To15,
    decimal Overdue16To30,
    decimal OverdueOver30,
    decimal TotalDebt);

public sealed record DebtAgingReportDto(
    string PartyType,
    DateOnly AsOfDate,
    IReadOnlyList<DebtAgingRowDto> Rows,
    decimal TotalInTerm,
    decimal TotalOverdue1To15,
    decimal TotalOverdue16To30,
    decimal TotalOverdueOver30,
    decimal GrandTotalDebt);

#endregion

public sealed class ReportService(
    IDbContextFactory<AppDbContext> dbFactory,
    AlertService alertService)
{
    public static (DateOnly FromDate, DateOnly ToDate) ResolvePeriodRange(
        string period,
        DateOnly? customFrom = null,
        DateOnly? customTo = null)
    {
        var today = VietnamClock.TodayDate();
        return period switch
        {
            "today" => (today, today),
            "7d" => (today.AddDays(-6), today),
            "month" => (new DateOnly(today.Year, today.Month, 1), today),
            "quarter" => (new DateOnly(today.Year, (((today.Month - 1) / 3) * 3) + 1, 1), today),
            "year" => (new DateOnly(today.Year, 1, 1), today),
            "custom" => NormalizeCustomRange(customFrom, customTo, today),
            _ => (new DateOnly(today.Year, today.Month, 1), today)
        };
    }

    private static (DateOnly FromDate, DateOnly ToDate) NormalizeCustomRange(
        DateOnly? from,
        DateOnly? to,
        DateOnly today)
    {
        var f = from ?? new DateOnly(today.Year, today.Month, 1);
        var t = to ?? today;
        return f <= t ? (f, t) : (t, f);
    }

    public async Task<DashboardDto> GetDashboardAsync(string period = "7d", CancellationToken ct = default)
    {
        var vnToday = VietnamClock.TodayDate();
        var yesterday = vnToday.AddDays(-1);
        var (periodFrom, periodTo) = ResolvePeriodRange(period is "month" or "quarter" ? period : "7d");

        var minDate = yesterday < periodFrom ? yesterday : periodFrom;
        var minUtc = VietnamClock.ToUtcDayStart(minDate);
        var maxUtcExclusive = VietnamClock.ToUtcDayStart(vnToday.AddDays(1));

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var wallets = await db.FundAccounts
            .AsNoTracking()
            .Where(a => a.IsActive)
            .OrderBy(a => a.Id)
            .Select(a => new DashboardWalletCardDto(a.Id, a.Code, a.Name, a.BankName, a.AccountNo, a.CurrentBalance))
            .ToListAsync(ct);

        var totalAr = await db.Customers
            .AsNoTracking()
            .Where(c => c.CurrentDebt > 0m)
            .SumAsync(c => c.CurrentDebt, ct);

        var totalAp = await db.Suppliers
            .AsNoTracking()
            .Where(s => s.CurrentDebt > 0m)
            .SumAsync(s => s.CurrentDebt, ct);

        var orders = await db.SalesOrders
            .AsNoTracking()
            .Include(o => o.CustomerGroupSnapshot)
            .Include(o => o.Items)
            .Where(o => o.Status == DocumentStatuses.Completed
                        && o.OrderDate >= minUtc
                        && o.OrderDate < maxUtcExclusive)
            .ToListAsync(ct);

        var returns = await db.SalesReturns
            .AsNoTracking()
            .Include(r => r.SalesOrder).ThenInclude(o => o.CustomerGroupSnapshot)
            .Include(r => r.Items)
            .Where(r => r.Status == DocumentStatuses.Completed
                        && r.ReturnDate >= minUtc
                        && r.ReturnDate < maxUtcExclusive)
            .ToListAsync(ct);

        var pnlCash = await db.CashTransactions
            .AsNoTracking()
            .Include(t => t.PairTx)
            .Where(t => t.IncludeInPnl
                        && t.TxDate >= minUtc
                        && t.TxDate < maxUtcExclusive)
            .ToListAsync(ct);

        // Today & Yesterday KPIs
        decimal todayRetailRev = 0m, todayWholesaleRev = 0m, todayCogs = 0m, yesterdayNetRev = 0m;
        foreach (var o in orders)
        {
            var d = VietnamClock.ToVietnamDateOnly(o.OrderDate);
            var isRetail = o.CustomerGroupSnapshot.Code == "RETAIL";
            var orderCogs = o.Items.Sum(i => MoneyMath.RoundVnd(i.BaseQty * i.CostPriceSnapshot));
            if (d == vnToday)
            {
                if (isRetail) todayRetailRev += o.OrderTotal;
                else todayWholesaleRev += o.OrderTotal;
                todayCogs += orderCogs;
            }
            else if (d == yesterday)
            {
                yesterdayNetRev += o.OrderTotal;
            }
        }

        foreach (var r in returns)
        {
            var d = VietnamClock.ToVietnamDateOnly(r.ReturnDate);
            var isRetail = r.SalesOrder.CustomerGroupSnapshot.Code == "RETAIL";
            var retCogs = r.Items.Sum(i => MoneyMath.RoundVnd(i.BaseQty * i.OrigCostSnapshot));
            if (d == vnToday)
            {
                if (isRetail) todayRetailRev -= r.TotalReturnAmount;
                else todayWholesaleRev -= r.TotalReturnAmount;
                todayCogs -= retCogs;
            }
            else if (d == yesterday)
            {
                yesterdayNetRev -= r.TotalReturnAmount;
            }
        }

        var todayNetRev = todayRetailRev + todayWholesaleRev;
        var todayGp = todayNetRev - todayCogs;
        var todayMargin = todayNetRev > 0m
            ? Math.Round((todayGp / todayNetRev) * 100m, 1, MidpointRounding.AwayFromZero)
            : 0m;
        var revChangePct = yesterdayNetRev > 0m
            ? Math.Round(((todayNetRev - yesterdayNetRev) / yesterdayNetRev) * 100m, 1, MidpointRounding.AwayFromZero)
            : (todayNetRev > 0m ? 100m : 0m);

        // Bar Chart & Segment Chart for requested period
        var buckets = BuildChartBuckets(period is "month" or "quarter" ? period : "7d", periodFrom, periodTo, orders, returns, pnlCash);

        decimal segRetailRev = 0m, segWholesaleRev = 0m, segRetailCogs = 0m, segWholesaleCogs = 0m;
        foreach (var o in orders)
        {
            var d = VietnamClock.ToVietnamDateOnly(o.OrderDate);
            if (d < periodFrom || d > periodTo) continue;
            var cogs = o.Items.Sum(i => MoneyMath.RoundVnd(i.BaseQty * i.CostPriceSnapshot));
            if (o.CustomerGroupSnapshot.Code == "RETAIL")
            {
                segRetailRev += o.OrderTotal;
                segRetailCogs += cogs;
            }
            else
            {
                segWholesaleRev += o.OrderTotal;
                segWholesaleCogs += cogs;
            }
        }

        foreach (var r in returns)
        {
            var d = VietnamClock.ToVietnamDateOnly(r.ReturnDate);
            if (d < periodFrom || d > periodTo) continue;
            var retCogs = r.Items.Sum(i => MoneyMath.RoundVnd(i.BaseQty * i.OrigCostSnapshot));
            if (r.SalesOrder.CustomerGroupSnapshot.Code == "RETAIL")
            {
                segRetailRev -= r.TotalReturnAmount;
                segRetailCogs -= retCogs;
            }
            else
            {
                segWholesaleRev -= r.TotalReturnAmount;
                segWholesaleCogs -= retCogs;
            }
        }

        var periodTitle = period switch
        {
            "month" => "Tháng này",
            "quarter" => "Quý này",
            _ => "7 ngày"
        };

        var segBars = new List<SegmentComparisonBarDto>
        {
            new($"Doanh thu thuần ({periodTitle})", segRetailRev, segWholesaleRev),
            new($"Lãi gộp ước tính ({periodTitle})", segRetailRev - segRetailCogs, segWholesaleRev - segWholesaleCogs)
        };

        var alerts = await alertService.GetAlertsAsync(ct);

        return new DashboardDto(
            todayNetRev,
            todayRetailRev,
            todayWholesaleRev,
            revChangePct,
            todayGp,
            todayCogs,
            todayMargin,
            totalAr,
            alerts.OverdueArAlerts.Sum(x => x.OverdueDebt),
            alerts.OverdueArAlerts.Count,
            totalAp,
            alerts.DueApAlerts.Sum(x => x.RemainingDebt),
            alerts.DueApAlerts.Count,
            wallets.Sum(w => w.CurrentBalance),
            wallets,
            buckets,
            segBars,
            alerts);
    }

    public async Task<PnlReportDto> GetPnlAsync(
        DateOnly fromDate,
        DateOnly toDate,
        bool includeStockAdj = true,
        CancellationToken ct = default)
    {
        (fromDate, toDate) = ValidationLimits.ClampFilterRange(fromDate, toDate);

        var fromUtc = VietnamClock.ToUtcDayStart(fromDate);
        var toUtcExclusive = VietnamClock.ToUtcDayStart(toDate.AddDays(1));

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var orders = await db.SalesOrders
            .AsNoTracking()
            .Include(o => o.CustomerGroupSnapshot)
            .Include(o => o.Items)
            .Where(o => o.Status == DocumentStatuses.Completed
                        && o.OrderDate >= fromUtc
                        && o.OrderDate < toUtcExclusive)
            .ToListAsync(ct);

        var returns = await db.SalesReturns
            .AsNoTracking()
            .Include(r => r.SalesOrder).ThenInclude(o => o.CustomerGroupSnapshot)
            .Include(r => r.Items)
            .Where(r => r.Status == DocumentStatuses.Completed
                        && r.ReturnDate >= fromUtc
                        && r.ReturnDate < toUtcExclusive)
            .ToListAsync(ct);

        var pnlCash = await db.CashTransactions
            .AsNoTracking()
            .Include(t => t.PairTx)
            .Where(t => t.IncludeInPnl
                        && t.TxDate >= fromUtc
                        && t.TxDate < toUtcExclusive)
            .ToListAsync(ct);

        var balancedTakes = await db.StockTakes
            .AsNoTracking()
            .Include(st => st.Items)
            .Where(st => st.Status == DocumentStatuses.Balanced
                         && st.TakeDate >= fromUtc
                         && st.TakeDate < toUtcExclusive)
            .ToListAsync(ct);

        var purchaseReturns = await db.PurchaseReturns
            .AsNoTracking()
            .Where(pr => pr.Status == DocumentStatuses.Completed
                         && pr.ReturnDate >= fromUtc
                         && pr.ReturnDate < toUtcExclusive)
            .ToListAsync(ct);

        var allGroups = await db.CustomerGroups
            .AsNoTracking()
            .Where(g => g.Code != "RETAIL")
            .OrderBy(g => g.SortOrder)
            .ThenBy(g => g.Id)
            .ToListAsync(ct);

        decimal grossSalesTotal = 0m, returnsTotal = 0m;
        decimal retailGrossSales = 0m, retailReturns = 0m, retailGrossCogs = 0m, retailReturnedCogs = 0m;
        decimal wholesaleGrossSales = 0m, wholesaleReturns = 0m, wholesaleGrossCogs = 0m, wholesaleReturnedCogs = 0m;

        var subgroupStats = allGroups.ToDictionary(
            g => g.Code,
            g => (GroupName: g.Name, OrderCount: 0, NetRev: 0m, NetCogs: 0m));

        foreach (var o in orders)
        {
            var gCode = o.CustomerGroupSnapshot.Code;
            var orderCogs = o.Items.Sum(i => MoneyMath.RoundVnd(i.BaseQty * i.CostPriceSnapshot));
            grossSalesTotal += o.OrderTotal;

            if (gCode == "RETAIL")
            {
                retailGrossSales += o.OrderTotal;
                retailGrossCogs += orderCogs;
            }
            else
            {
                wholesaleGrossSales += o.OrderTotal;
                wholesaleGrossCogs += orderCogs;
                if (subgroupStats.TryGetValue(gCode, out var cur))
                {
                    subgroupStats[gCode] = (cur.GroupName, cur.OrderCount + 1, cur.NetRev + o.OrderTotal, cur.NetCogs + orderCogs);
                }
            }
        }

        foreach (var r in returns)
        {
            var gCode = r.SalesOrder.CustomerGroupSnapshot.Code;
            var retCogs = r.Items.Sum(i => MoneyMath.RoundVnd(i.BaseQty * i.OrigCostSnapshot));
            returnsTotal += r.TotalReturnAmount;

            if (gCode == "RETAIL")
            {
                retailReturns += r.TotalReturnAmount;
                retailReturnedCogs += retCogs;
            }
            else
            {
                wholesaleReturns += r.TotalReturnAmount;
                wholesaleReturnedCogs += retCogs;
                if (subgroupStats.TryGetValue(gCode, out var cur))
                {
                    subgroupStats[gCode] = (cur.GroupName, cur.OrderCount, cur.NetRev - r.TotalReturnAmount, cur.NetCogs - retCogs);
                }
            }
        }

        var retailNetRev = retailGrossSales - retailReturns;
        var wholesaleNetRev = wholesaleGrossSales - wholesaleReturns;
        var netRevTotal = retailNetRev + wholesaleNetRev;

        var retailCogs = retailGrossCogs - retailReturnedCogs;
        var wholesaleCogs = wholesaleGrossCogs - wholesaleReturnedCogs;
        var cogsTotal = retailCogs + wholesaleCogs;

        var retailGp = retailNetRev - retailCogs;
        var wholesaleGp = wholesaleNetRev - wholesaleCogs;
        var gpTotal = netRevTotal - cogsTotal;

        decimal directRetail = 0m, directWholesale = 0m, sharedExp = 0m, otherPnlIncome = 0m;

        foreach (var tx in pnlCash)
        {
            var deltaExp = ComputePnlExpenseDelta(tx, out var deltaOtherIncome);
            otherPnlIncome += deltaOtherIncome;
            switch (tx.SegmentScope)
            {
                case SegmentScopes.Retail:
                    directRetail += deltaExp;
                    break;
                case SegmentScopes.Wholesale:
                    directWholesale += deltaExp;
                    break;
                default:
                    sharedExp += deltaExp;
                    break;
            }
        }

        var stockTakeDiffTotal = balancedTakes.Sum(st => st.Items.Sum(i => i.DiffValue));
        var purchaseReturnVarTotal = purchaseReturns.Sum(pr => pr.ReturnVariance);
        var rawStockAdj = stockTakeDiffTotal + purchaseReturnVarTotal;
        var effectiveStockAdj = includeStockAdj ? rawStockAdj : 0m;

        decimal sharedRetail, sharedWholesale, stockAdjRetail, stockAdjWholesale;
        decimal retailSharePct, wholesaleSharePct;

        if (netRevTotal > 0m)
        {
            var ratioRetail = Math.Clamp(retailNetRev / netRevTotal, 0m, 1m);
            sharedRetail = MoneyMath.RoundVnd(sharedExp * ratioRetail);
            sharedWholesale = sharedExp - sharedRetail;
            stockAdjRetail = MoneyMath.RoundVnd(effectiveStockAdj * ratioRetail);
            stockAdjWholesale = effectiveStockAdj - stockAdjRetail;
            retailSharePct = Math.Round(ratioRetail * 100m, 1, MidpointRounding.AwayFromZero);
            wholesaleSharePct = Math.Round(100m - retailSharePct, 1, MidpointRounding.AwayFromZero);
        }
        else
        {
            sharedRetail = 0m;
            sharedWholesale = sharedExp;
            stockAdjRetail = 0m;
            stockAdjWholesale = effectiveStockAdj;
            retailSharePct = 0m;
            wholesaleSharePct = 0m;
        }

        var retailNetProfit = retailGp - directRetail - sharedRetail + stockAdjRetail;
        var wholesaleNetProfit = wholesaleGp - directWholesale - sharedWholesale + stockAdjWholesale;
        var netProfitTotal = retailNetProfit + wholesaleNetProfit + otherPnlIncome;

        var subgroupList = allGroups.Select(g =>
        {
            var st = subgroupStats[g.Code];
            var gp = st.NetRev - st.NetCogs;
            var margin = st.NetRev > 0m
                ? Math.Round((gp / st.NetRev) * 100m, 1, MidpointRounding.AwayFromZero)
                : 0m;
            return new PnlWholesaleSubgroupDto(
                g.Code,
                st.GroupName,
                st.OrderCount,
                st.NetRev,
                st.NetCogs,
                gp,
                margin);
        }).ToList();

        return new PnlReportDto(
            fromDate,
            toDate,
            includeStockAdj,
            grossSalesTotal,
            returnsTotal,
            netRevTotal,
            cogsTotal,
            gpTotal,
            directRetail,
            directWholesale,
            sharedExp,
            otherPnlIncome,
            stockTakeDiffTotal,
            purchaseReturnVarTotal,
            rawStockAdj,
            effectiveStockAdj,
            retailNetRev,
            wholesaleNetRev,
            retailCogs,
            wholesaleCogs,
            retailGp,
            wholesaleGp,
            sharedRetail,
            sharedWholesale,
            stockAdjRetail,
            stockAdjWholesale,
            retailNetProfit,
            wholesaleNetProfit,
            netProfitTotal,
            retailSharePct,
            wholesaleSharePct,
            subgroupList);
    }

    public async Task<InventoryReportDto> GetInventoryReportAsync(
        DateOnly fromDate,
        DateOnly toDate,
        long? categoryId = null,
        string? location = null,
        CancellationToken ct = default)
    {
        (fromDate, toDate) = ValidationLimits.ClampFilterRange(fromDate, toDate);

        var fromUtc = VietnamClock.ToUtcDayStart(fromDate);
        var toUtcExclusive = VietnamClock.ToUtcDayStart(toDate.AddDays(1));

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        IQueryable<Domain.Entities.Product> prodQuery = db.Products
            .AsNoTracking()
            .Include(p => p.Category);

        if (categoryId.HasValue)
            prodQuery = prodQuery.Where(p => p.CategoryId == categoryId.Value);

        if (!string.IsNullOrWhiteSpace(location) && location != "ALL")
            prodQuery = prodQuery.Where(p => p.StorageLocation == location);

        var products = await prodQuery.OrderBy(p => p.Id).ToListAsync(ct);
        var productIds = products.Select(p => p.Id).ToArray();

        var ledgerEntries = productIds.Length == 0
            ? []
            : await db.InventoryLedger
                .AsNoTracking()
                .Where(l => productIds.Contains(l.ProductId) && l.CreatedAt < toUtcExclusive)
                .Select(l => new { l.ProductId, l.ChangeType, l.QtyDelta, l.CreatedAt })
                .ToListAsync(ct);

        var byProduct = ledgerEntries.GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.ToList());

        var rows = new List<InventoryXntRowDto>(products.Count);
        foreach (var p in products)
        {
            var hasLedger = byProduct.TryGetValue(p.Id, out var entries);
            if (!p.IsActive && !hasLedger && p.OnHandQty == 0m)
                continue;

            decimal opening = 0m, inQty = 0m, outQty = 0m, adjQty = 0m;
            if (hasLedger && entries is not null)
            {
                foreach (var e in entries)
                {
                    if (e.CreatedAt < fromUtc)
                    {
                        opening += e.QtyDelta;
                    }
                    else
                    {
                        switch (e.ChangeType)
                        {
                            case InventoryChangeTypes.PurchaseIn:
                            case InventoryChangeTypes.ReturnIn:
                                inQty += e.QtyDelta;
                                break;
                            case InventoryChangeTypes.SalesOut:
                            case InventoryChangeTypes.PurchaseReturnOut:
                                outQty += -e.QtyDelta;
                                break;
                            case InventoryChangeTypes.AdjustIn:
                            case InventoryChangeTypes.AdjustOut:
                                adjQty += e.QtyDelta;
                                break;
                        }
                    }
                }
            }

            var closing = opening + inQty - outQty + adjQty;
            var value = MoneyMath.RoundVnd(closing * p.AvgCostPrice);
            rows.Add(new InventoryXntRowDto(
                p.Id,
                p.Sku,
                p.Name,
                p.Category?.Name ?? "—",
                p.StorageLocation ?? "—",
                p.BaseUomName,
                opening,
                inQty,
                outQty,
                adjQty,
                closing,
                p.AvgCostPrice,
                value));
        }

        return new InventoryReportDto(fromDate, toDate, rows, rows.Sum(r => r.InventoryValue));
    }

    public async Task<DebtAgingReportDto> GetDebtAgingAsync(string partyType = "AR", CancellationToken ct = default)
    {
        var normalizedParty = string.Equals(partyType, "AP", StringComparison.OrdinalIgnoreCase) ? "AP" : "AR";
        var vnToday = VietnamClock.TodayDate();

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = new List<DebtAgingRowDto>();

        if (normalizedParty == "AR")
        {
            var openOrders = await db.SalesOrders
                .AsNoTracking()
                .Include(o => o.Customer)
                .Where(o => o.Status == DocumentStatuses.Completed && o.RemainingDebt > 0m)
                .ToListAsync(ct);

            foreach (var grp in openOrders.GroupBy(o => o.CustomerId))
            {
                var cust = grp.First().Customer;
                decimal inTerm = 0m, d15 = 0m, d30 = 0m, dOver = 0m;

                foreach (var o in grp)
                {
                    var overdueDays = o.DueDate.HasValue && o.DueDate.Value < vnToday
                        ? vnToday.DayNumber - o.DueDate.Value.DayNumber
                        : 0;

                    if (overdueDays <= 0) inTerm += o.RemainingDebt;
                    else if (overdueDays <= 15) d15 += o.RemainingDebt;
                    else if (overdueDays <= 30) d30 += o.RemainingDebt;
                    else dOver += o.RemainingDebt;
                }

                var tot = inTerm + d15 + d30 + dOver;
                if (tot > 0m)
                    rows.Add(new DebtAgingRowDto(cust.Id, cust.Code, cust.Name, cust.Phone, inTerm, d15, d30, dOver, tot));
            }
        }
        else
        {
            var openPos = await db.PurchaseOrders
                .AsNoTracking()
                .Include(p => p.Supplier)
                .Where(p => p.Status == DocumentStatuses.Completed && p.RemainingDebt > 0m)
                .ToListAsync(ct);

            foreach (var grp in openPos.GroupBy(p => p.SupplierId))
            {
                var sup = grp.First().Supplier;
                decimal inTerm = 0m, d15 = 0m, d30 = 0m, dOver = 0m;

                foreach (var p in grp)
                {
                    var overdueDays = p.DueDate.HasValue && p.DueDate.Value < vnToday
                        ? vnToday.DayNumber - p.DueDate.Value.DayNumber
                        : 0;

                    if (overdueDays <= 0) inTerm += p.RemainingDebt;
                    else if (overdueDays <= 15) d15 += p.RemainingDebt;
                    else if (overdueDays <= 30) d30 += p.RemainingDebt;
                    else dOver += p.RemainingDebt;
                }

                var tot = inTerm + d15 + d30 + dOver;
                if (tot > 0m)
                    rows.Add(new DebtAgingRowDto(sup.Id, sup.Code, sup.Name, sup.Phone, inTerm, d15, d30, dOver, tot));
            }
        }

        rows = rows.OrderByDescending(r => r.TotalDebt).ToList();

        return new DebtAgingReportDto(
            normalizedParty,
            vnToday,
            rows,
            rows.Sum(r => r.InTerm),
            rows.Sum(r => r.Overdue1To15),
            rows.Sum(r => r.Overdue16To30),
            rows.Sum(r => r.OverdueOver30),
            rows.Sum(r => r.TotalDebt));
    }

    private static decimal ComputePnlExpenseDelta(
        Domain.Entities.CashTransaction tx,
        out decimal deltaOtherIncome)
    {
        deltaOtherIncome = 0m;
        if (!tx.IncludeInPnl)
            return 0m;

        if (tx.TxType == CashTxTypes.Expense)
        {
            if (tx.SourceType == CashSourceTypes.Reversal && tx.PairTx?.TxType == CashTxTypes.Income)
            {
                deltaOtherIncome = -tx.Amount;
                return 0m;
            }
            return tx.Amount;
        }

        if (tx.TxType == CashTxTypes.Income)
        {
            if (tx.SourceType == CashSourceTypes.Reversal)
                return -tx.Amount;

            deltaOtherIncome = tx.Amount;
        }

        return 0m;
    }

    private static List<ChartBucketDto> BuildChartBuckets(
        string period,
        DateOnly from,
        DateOnly to,
        IReadOnlyList<Domain.Entities.SalesOrder> orders,
        IReadOnlyList<Domain.Entities.SalesReturn> returns,
        IReadOnlyList<Domain.Entities.CashTransaction> pnlCash)
    {
        var specs = new List<(string Label, DateOnly Start, DateOnly End)>();

        if (period == "7d")
        {
            for (var d = from; d <= to; d = d.AddDays(1))
                specs.Add((d.ToString("dd/MM", CultureInfo.InvariantCulture), d, d));
        }
        else if (period == "month")
        {
            var cur = from;
            var weekIdx = 1;
            while (cur <= to)
            {
                var end = cur.AddDays(6);
                if (end > to) end = to;
                var lbl = end == to ? $"Tuần {weekIdx} (Nay)" : $"Tuần {weekIdx}";
                specs.Add((lbl, cur, end));
                cur = end.AddDays(1);
                weekIdx++;
            }
        }
        else
        {
            var startMonth = new DateOnly(from.Year, from.Month, 1);
            for (var m = 0; m < 3; m++)
            {
                var ms = startMonth.AddMonths(m);
                if (ms > to)
                    continue;
                var me = ms.AddMonths(1).AddDays(-1);
                if (me > to) me = to;
                specs.Add(($"Tháng {ms.Month:00}", ms, me));
            }
        }

        var result = new List<ChartBucketDto>(specs.Count);
        foreach (var (lbl, start, end) in specs)
        {
            decimal rev = 0m, cogs = 0m, exp = 0m;
            foreach (var o in orders)
            {
                var d = VietnamClock.ToVietnamDateOnly(o.OrderDate);
                if (d < start || d > end) continue;
                rev += o.OrderTotal;
                cogs += o.Items.Sum(i => MoneyMath.RoundVnd(i.BaseQty * i.CostPriceSnapshot));
            }

            foreach (var r in returns)
            {
                var d = VietnamClock.ToVietnamDateOnly(r.ReturnDate);
                if (d < start || d > end) continue;
                rev -= r.TotalReturnAmount;
                cogs -= r.Items.Sum(i => MoneyMath.RoundVnd(i.BaseQty * i.OrigCostSnapshot));
            }

            foreach (var t in pnlCash)
            {
                var d = VietnamClock.ToVietnamDateOnly(t.TxDate);
                if (d < start || d > end) continue;
                exp += ComputePnlExpenseDelta(t, out _);
            }

            result.Add(new ChartBucketDto(lbl, rev, rev - cogs, Math.Max(0m, exp)));
        }

        return result;
    }
}
