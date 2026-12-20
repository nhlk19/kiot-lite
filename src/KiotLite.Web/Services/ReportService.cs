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

    internal sealed record DailySegmentAggRow(DateOnly VnDate, bool IsRetail, decimal Revenue, decimal Cogs);
    internal sealed record DailyPnlExpenseRow(DateOnly VnDate, decimal ExpenseDelta);
    internal sealed record PnlGroupAggRow(string GroupCode, int OrderCount, decimal AmountTotal, decimal CogsTotal);
    internal sealed record PnlCashAggRow(string SegmentScope, decimal ExpenseDelta, decimal OtherIncomeDelta);
    internal sealed record PnlGroupDef(string Code, string Name);

    public async Task<DashboardDto> GetDashboardAsync(string period = "7d", CancellationToken ct = default)
    {
        var vnToday = VietnamClock.TodayDate();
        var yesterday = vnToday.AddDays(-1);
        var normalizedPeriod = period is "month" or "quarter" ? period : "7d";
        var (periodFrom, periodTo) = ResolvePeriodRange(normalizedPeriod);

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

        var orderAggs = await db.Database
            .SqlQuery<DailySegmentAggRow>($"""
                SELECT
                    (COALESCE(o.completed_at, o.order_date) AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS "VnDate",
                    (cg.code = 'RETAIL') AS "IsRetail",
                    COALESCE(SUM(o.order_total), 0)::numeric(18,0) AS "Revenue",
                    COALESCE(SUM(ic.order_cogs), 0)::numeric(18,0) AS "Cogs"
                FROM sales_orders o
                JOIN customer_groups cg ON cg.id = o.customer_group_id_snapshot
                LEFT JOIN LATERAL (
                    SELECT COALESCE(SUM(ROUND(i.base_qty * i.cost_price_snapshot, 0)), 0) AS order_cogs
                    FROM sales_order_items i
                    WHERE i.sales_order_id = o.id
                ) ic ON TRUE
                WHERE o.status = 'COMPLETED'
                  AND COALESCE(o.completed_at, o.order_date) >= {minUtc}
                  AND COALESCE(o.completed_at, o.order_date) < {maxUtcExclusive}
                GROUP BY 1, 2
                """)
            .ToListAsync(ct);

        var returnAggs = await db.Database
            .SqlQuery<DailySegmentAggRow>($"""
                SELECT
                    (r.return_date AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS "VnDate",
                    (cg.code = 'RETAIL') AS "IsRetail",
                    COALESCE(SUM(r.total_return_amount), 0)::numeric(18,0) AS "Revenue",
                    COALESCE(SUM(rc.ret_cogs), 0)::numeric(18,0) AS "Cogs"
                FROM sales_returns r
                JOIN sales_orders o ON o.id = r.sales_order_id
                JOIN customer_groups cg ON cg.id = o.customer_group_id_snapshot
                LEFT JOIN LATERAL (
                    SELECT COALESCE(SUM(ROUND(ri.base_qty * ri.orig_cost_snapshot, 0)), 0) AS ret_cogs
                    FROM sales_return_items ri
                    WHERE ri.sales_return_id = r.id
                ) rc ON TRUE
                WHERE r.status = 'COMPLETED'
                  AND r.return_date >= {minUtc}
                  AND r.return_date < {maxUtcExclusive}
                GROUP BY 1, 2
                """)
            .ToListAsync(ct);

        var cashAggs = await db.Database
            .SqlQuery<DailyPnlExpenseRow>($"""
                SELECT
                    (t.tx_date AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS "VnDate",
                    COALESCE(SUM(
                        CASE
                            WHEN t.tx_type = 'EXPENSE' AND NOT (t.source_type = 'REVERSAL' AND COALESCE(pair.tx_type = 'INCOME', FALSE)) THEN t.amount
                            WHEN t.tx_type = 'INCOME' AND t.source_type = 'REVERSAL' THEN -t.amount
                            ELSE 0
                        END
                    ), 0)::numeric(18,0) AS "ExpenseDelta"
                FROM cash_transactions t
                LEFT JOIN cash_transactions pair ON pair.id = t.pair_tx_id
                WHERE t.include_in_pnl = TRUE
                  AND t.tx_date >= {minUtc}
                  AND t.tx_date < {maxUtcExclusive}
                GROUP BY 1
                """)
            .ToListAsync(ct);

        var alerts = await alertService.GetAlertsAsync(ct);

        return BuildDashboardFromAggregates(
            normalizedPeriod,
            vnToday,
            periodFrom,
            periodTo,
            totalAr,
            totalAp,
            wallets,
            orderAggs,
            returnAggs,
            cashAggs,
            alerts);
    }

    internal static DashboardDto BuildDashboardFromAggregates(
        string period,
        DateOnly vnToday,
        DateOnly periodFrom,
        DateOnly periodTo,
        decimal totalAr,
        decimal totalAp,
        IReadOnlyList<DashboardWalletCardDto> wallets,
        IReadOnlyList<DailySegmentAggRow> orderAggs,
        IReadOnlyList<DailySegmentAggRow> returnAggs,
        IReadOnlyList<DailyPnlExpenseRow> cashAggs,
        StoreAlertsDto alerts)
    {
        var yesterday = vnToday.AddDays(-1);
        decimal todayRetailRev = 0m, todayWholesaleRev = 0m, todayCogs = 0m, yesterdayNetRev = 0m;
        decimal segRetailRev = 0m, segWholesaleRev = 0m, segRetailCogs = 0m, segWholesaleCogs = 0m;

        foreach (var o in orderAggs)
        {
            if (o.VnDate == vnToday)
            {
                if (o.IsRetail) todayRetailRev += o.Revenue;
                else todayWholesaleRev += o.Revenue;
                todayCogs += o.Cogs;
            }
            else if (o.VnDate == yesterday)
            {
                yesterdayNetRev += o.Revenue;
            }

            if (o.VnDate >= periodFrom && o.VnDate <= periodTo)
            {
                if (o.IsRetail)
                {
                    segRetailRev += o.Revenue;
                    segRetailCogs += o.Cogs;
                }
                else
                {
                    segWholesaleRev += o.Revenue;
                    segWholesaleCogs += o.Cogs;
                }
            }
        }

        foreach (var r in returnAggs)
        {
            if (r.VnDate == vnToday)
            {
                if (r.IsRetail) todayRetailRev -= r.Revenue;
                else todayWholesaleRev -= r.Revenue;
                todayCogs -= r.Cogs;
            }
            else if (r.VnDate == yesterday)
            {
                yesterdayNetRev -= r.Revenue;
            }

            if (r.VnDate >= periodFrom && r.VnDate <= periodTo)
            {
                if (r.IsRetail)
                {
                    segRetailRev -= r.Revenue;
                    segRetailCogs -= r.Cogs;
                }
                else
                {
                    segWholesaleRev -= r.Revenue;
                    segWholesaleCogs -= r.Cogs;
                }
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

        var buckets = BuildChartBucketsFromAgg(period, periodFrom, periodTo, orderAggs, returnAggs, cashAggs);

        var periodTitle = period switch
        {
            "month" => "Tháng này",
            "quarter" => "Quý này",
            _ => "7 ngày"
        };

        var segBars = new List<SegmentComparisonBarDto>
        {
            new($"Tiền bán thực tế ({periodTitle})", segRetailRev, segWholesaleRev),
            new($"Tiền lời bán hàng ({periodTitle})", segRetailRev - segRetailCogs, segWholesaleRev - segWholesaleCogs)
        };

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

        var orderAggs = await db.Database
            .SqlQuery<PnlGroupAggRow>($"""
                SELECT
                    cg.code AS "GroupCode",
                    COUNT(*)::int AS "OrderCount",
                    COALESCE(SUM(o.order_total), 0)::numeric(18,0) AS "AmountTotal",
                    COALESCE(SUM(ic.order_cogs), 0)::numeric(18,0) AS "CogsTotal"
                FROM sales_orders o
                JOIN customer_groups cg ON cg.id = o.customer_group_id_snapshot
                LEFT JOIN LATERAL (
                    SELECT COALESCE(SUM(ROUND(i.base_qty * i.cost_price_snapshot, 0)), 0) AS order_cogs
                    FROM sales_order_items i
                    WHERE i.sales_order_id = o.id
                ) ic ON TRUE
                WHERE o.status = 'COMPLETED'
                  AND COALESCE(o.completed_at, o.order_date) >= {fromUtc}
                  AND COALESCE(o.completed_at, o.order_date) < {toUtcExclusive}
                GROUP BY cg.code
                """)
            .ToListAsync(ct);

        var returnAggs = await db.Database
            .SqlQuery<PnlGroupAggRow>($"""
                SELECT
                    cg.code AS "GroupCode",
                    COUNT(*)::int AS "OrderCount",
                    COALESCE(SUM(r.total_return_amount), 0)::numeric(18,0) AS "AmountTotal",
                    COALESCE(SUM(rc.ret_cogs), 0)::numeric(18,0) AS "CogsTotal"
                FROM sales_returns r
                JOIN sales_orders o ON o.id = r.sales_order_id
                JOIN customer_groups cg ON cg.id = o.customer_group_id_snapshot
                LEFT JOIN LATERAL (
                    SELECT COALESCE(SUM(ROUND(ri.base_qty * ri.orig_cost_snapshot, 0)), 0) AS ret_cogs
                    FROM sales_return_items ri
                    WHERE ri.sales_return_id = r.id
                ) rc ON TRUE
                WHERE r.status = 'COMPLETED'
                  AND r.return_date >= {fromUtc}
                  AND r.return_date < {toUtcExclusive}
                GROUP BY cg.code
                """)
            .ToListAsync(ct);

        var cashAggs = await db.Database
            .SqlQuery<PnlCashAggRow>($"""
                SELECT
                    t.segment_scope AS "SegmentScope",
                    COALESCE(SUM(
                        CASE
                            WHEN t.tx_type = 'EXPENSE' AND NOT (t.source_type = 'REVERSAL' AND COALESCE(pair.tx_type = 'INCOME', FALSE)) THEN t.amount
                            WHEN t.tx_type = 'INCOME' AND t.source_type = 'REVERSAL' THEN -t.amount
                            ELSE 0
                        END
                    ), 0)::numeric(18,0) AS "ExpenseDelta",
                    COALESCE(SUM(
                        CASE
                            WHEN t.tx_type = 'EXPENSE' AND t.source_type = 'REVERSAL' AND COALESCE(pair.tx_type = 'INCOME', FALSE) THEN -t.amount
                            WHEN t.tx_type = 'INCOME' AND t.source_type <> 'REVERSAL' THEN t.amount
                            ELSE 0
                        END
                    ), 0)::numeric(18,0) AS "OtherIncomeDelta"
                FROM cash_transactions t
                LEFT JOIN cash_transactions pair ON pair.id = t.pair_tx_id
                WHERE t.include_in_pnl = TRUE
                  AND t.tx_date >= {fromUtc}
                  AND t.tx_date < {toUtcExclusive}
                GROUP BY t.segment_scope
                """)
            .ToListAsync(ct);

        var stockTakeDiffTotal = await db.StockTakeItems
            .AsNoTracking()
            .Where(i => i.StockTake.Status == DocumentStatuses.Balanced
                        && i.StockTake.TakeDate >= fromUtc
                        && i.StockTake.TakeDate < toUtcExclusive)
            .SumAsync(i => (decimal?)i.DiffValue, ct) ?? 0m;

        var purchaseReturnVarTotal = await db.PurchaseReturns
            .AsNoTracking()
            .Where(pr => pr.Status == DocumentStatuses.Completed
                         && pr.ReturnDate >= fromUtc
                         && pr.ReturnDate < toUtcExclusive)
            .SumAsync(pr => (decimal?)pr.ReturnVariance, ct) ?? 0m;

        var allGroups = await db.CustomerGroups
            .AsNoTracking()
            .Where(g => g.Code != "RETAIL")
            .OrderBy(g => g.SortOrder)
            .ThenBy(g => g.Id)
            .Select(g => new PnlGroupDef(g.Code, g.Name))
            .ToListAsync(ct);

        return BuildPnlFromAggregates(
            fromDate,
            toDate,
            includeStockAdj,
            orderAggs,
            returnAggs,
            cashAggs,
            stockTakeDiffTotal,
            purchaseReturnVarTotal,
            allGroups);
    }

    internal static PnlReportDto BuildPnlFromAggregates(
        DateOnly fromDate,
        DateOnly toDate,
        bool includeStockAdj,
        IReadOnlyList<PnlGroupAggRow> orderAggs,
        IReadOnlyList<PnlGroupAggRow> returnAggs,
        IReadOnlyList<PnlCashAggRow> cashAggs,
        decimal stockTakeDiffTotal,
        decimal purchaseReturnVarTotal,
        IReadOnlyList<PnlGroupDef> wholesaleGroups)
    {
        decimal grossSalesTotal = 0m, returnsTotal = 0m;
        decimal retailGrossSales = 0m, retailReturns = 0m, retailGrossCogs = 0m, retailReturnedCogs = 0m;
        decimal wholesaleGrossSales = 0m, wholesaleReturns = 0m, wholesaleGrossCogs = 0m, wholesaleReturnedCogs = 0m;

        var subgroupStats = wholesaleGroups.ToDictionary(
            g => g.Code,
            g => (GroupName: g.Name, OrderCount: 0, NetRev: 0m, NetCogs: 0m));

        foreach (var o in orderAggs)
        {
            grossSalesTotal += o.AmountTotal;
            if (o.GroupCode == "RETAIL")
            {
                retailGrossSales += o.AmountTotal;
                retailGrossCogs += o.CogsTotal;
            }
            else
            {
                wholesaleGrossSales += o.AmountTotal;
                wholesaleGrossCogs += o.CogsTotal;
                if (subgroupStats.TryGetValue(o.GroupCode, out var cur))
                {
                    subgroupStats[o.GroupCode] = (cur.GroupName, cur.OrderCount + o.OrderCount, cur.NetRev + o.AmountTotal, cur.NetCogs + o.CogsTotal);
                }
            }
        }

        foreach (var r in returnAggs)
        {
            returnsTotal += r.AmountTotal;
            if (r.GroupCode == "RETAIL")
            {
                retailReturns += r.AmountTotal;
                retailReturnedCogs += r.CogsTotal;
            }
            else
            {
                wholesaleReturns += r.AmountTotal;
                wholesaleReturnedCogs += r.CogsTotal;
                if (subgroupStats.TryGetValue(r.GroupCode, out var cur))
                {
                    subgroupStats[r.GroupCode] = (cur.GroupName, cur.OrderCount, cur.NetRev - r.AmountTotal, cur.NetCogs - r.CogsTotal);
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
        foreach (var tx in cashAggs)
        {
            otherPnlIncome += tx.OtherIncomeDelta;
            switch (tx.SegmentScope)
            {
                case SegmentScopes.Retail:
                    directRetail += tx.ExpenseDelta;
                    break;
                case SegmentScopes.Wholesale:
                    directWholesale += tx.ExpenseDelta;
                    break;
                default:
                    sharedExp += tx.ExpenseDelta;
                    break;
            }
        }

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

        var subgroupList = wholesaleGroups.Select(g =>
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

        var prodQuery = db.Products
            .AsNoTracking()
            .AsQueryable();

        if (categoryId.HasValue)
            prodQuery = prodQuery.Where(p => p.CategoryId == categoryId.Value);

        if (!string.IsNullOrWhiteSpace(location) && location != "ALL")
            prodQuery = prodQuery.Where(p => p.StorageLocation == location);

        var products = await prodQuery
            .OrderBy(p => p.Id)
            .Select(p => new
            {
                p.Id,
                p.Sku,
                p.Name,
                CategoryName = p.Category != null ? p.Category.Name : "—",
                StorageLocation = p.StorageLocation ?? "—",
                p.BaseUomName,
                p.OnHandQty,
                p.AvgCostPrice,
                p.IsActive
            })
            .ToListAsync(ct);

        var productIds = products.Select(p => p.Id).ToArray();

        var ledgerAggByProduct = productIds.Length == 0
            ? new Dictionary<long, (decimal Opening, decimal InQty, decimal OutQty, decimal AdjQty)>()
            : await db.InventoryLedger
                .AsNoTracking()
                .Where(l => productIds.Contains(l.ProductId) && l.CreatedAt < toUtcExclusive)
                .GroupBy(l => l.ProductId)
                .Select(g => new
                {
                    ProductId = g.Key,
                    Opening = g.Sum(l => l.CreatedAt < fromUtc ? l.QtyDelta : 0m),
                    InQty = g.Sum(l => l.CreatedAt >= fromUtc && (l.ChangeType == InventoryChangeTypes.PurchaseIn || l.ChangeType == InventoryChangeTypes.ReturnIn) ? l.QtyDelta : 0m),
                    OutQty = g.Sum(l => l.CreatedAt >= fromUtc && (l.ChangeType == InventoryChangeTypes.SalesOut || l.ChangeType == InventoryChangeTypes.PurchaseReturnOut) ? -l.QtyDelta : 0m),
                    AdjQty = g.Sum(l => l.CreatedAt >= fromUtc && (l.ChangeType == InventoryChangeTypes.AdjustIn || l.ChangeType == InventoryChangeTypes.AdjustOut) ? l.QtyDelta : 0m)
                })
                .ToDictionaryAsync(
                    x => x.ProductId,
                    x => (x.Opening, x.InQty, x.OutQty, x.AdjQty),
                    ct);

        var rows = new List<InventoryXntRowDto>(products.Count);
        foreach (var p in products)
        {
            var hasLedger = ledgerAggByProduct.TryGetValue(p.Id, out var agg);
            if (!p.IsActive && !hasLedger && p.OnHandQty == 0m)
                continue;

            var (opening, inQty, outQty, adjQty) = hasLedger ? agg : (0m, 0m, 0m, 0m);
            var closing = opening + inQty - outQty + adjQty;
            var value = MoneyMath.RoundVnd(closing * p.AvgCostPrice);
            rows.Add(new InventoryXntRowDto(
                p.Id,
                p.Sku,
                p.Name,
                p.CategoryName,
                p.StorageLocation,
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
                .Where(o => o.Status == DocumentStatuses.Completed && o.RemainingDebt > 0m)
                .Select(o => new
                {
                    o.CustomerId,
                    o.Customer.Code,
                    o.Customer.Name,
                    o.Customer.Phone,
                    o.DueDate,
                    o.RemainingDebt
                })
                .ToListAsync(ct);

            foreach (var grp in openOrders.GroupBy(o => o.CustomerId))
            {
                var first = grp.First();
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
                    rows.Add(new DebtAgingRowDto(first.CustomerId, first.Code, first.Name, first.Phone, inTerm, d15, d30, dOver, tot));
            }
        }
        else
        {
            var openPos = await db.PurchaseOrders
                .AsNoTracking()
                .Where(p => p.Status == DocumentStatuses.Completed && p.RemainingDebt > 0m)
                .Select(p => new
                {
                    p.SupplierId,
                    p.Supplier.Code,
                    p.Supplier.Name,
                    p.Supplier.Phone,
                    p.DueDate,
                    p.RemainingDebt
                })
                .ToListAsync(ct);

            foreach (var grp in openPos.GroupBy(p => p.SupplierId))
            {
                var first = grp.First();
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
                    rows.Add(new DebtAgingRowDto(first.SupplierId, first.Code, first.Name, first.Phone, inTerm, d15, d30, dOver, tot));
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

    internal static List<ChartBucketDto> BuildChartBucketsFromAgg(
        string period,
        DateOnly from,
        DateOnly to,
        IReadOnlyList<DailySegmentAggRow> orderAggs,
        IReadOnlyList<DailySegmentAggRow> returnAggs,
        IReadOnlyList<DailyPnlExpenseRow> cashAggs)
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
            foreach (var o in orderAggs)
            {
                if (o.VnDate < start || o.VnDate > end) continue;
                rev += o.Revenue;
                cogs += o.Cogs;
            }

            foreach (var r in returnAggs)
            {
                if (r.VnDate < start || r.VnDate > end) continue;
                rev -= r.Revenue;
                cogs -= r.Cogs;
            }

            foreach (var t in cashAggs)
            {
                if (t.VnDate < start || t.VnDate > end) continue;
                exp += t.ExpenseDelta;
            }

            result.Add(new ChartBucketDto(lbl, rev, rev - cogs, Math.Max(0m, exp)));
        }

        return result;
    }
}
