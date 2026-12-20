using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Tests.Unit;

public sealed class PerfAndPaginationTests
{
    [Theory]
    [InlineData(0, 1, 50, 1, 50, 0)]
    [InlineData(0, 5, 50, 1, 50, 0)]
    [InlineData(100, 0, 50, 1, 50, 0)]
    [InlineData(100, 2, 50, 2, 50, 50)]
    [InlineData(100, 3, 50, 2, 50, 50)]
    [InlineData(101, 3, 50, 3, 50, 100)]
    [InlineData(250, 2, 5, 2, 10, 10)]
    [InlineData(500, 2, 999, 2, 200, 200)]
    public void InventoryNormalizePage_ClampsBoundsAndComputesSkip(
        int totalCount,
        int requestedPage,
        int requestedPageSize,
        int expectedPage,
        int expectedSize,
        int expectedSkip)
    {
        var (page, pageSize, skip) = InventoryService.NormalizePage(totalCount, requestedPage, requestedPageSize);

        Assert.Equal(expectedPage, page);
        Assert.Equal(expectedSize, pageSize);
        Assert.Equal(expectedSkip, skip);
    }

    [Fact]
    public void ReportPnlAggregation_AllocatesSharedExpenseAndStockAdjWithAwayFromZeroAndZeroDrift()
    {
        var from = new DateOnly(2026, 6, 1);
        var to = new DateOnly(2026, 6, 30);

        List<ReportService.PnlGroupDef> wholesaleGroups =
        [
            new("MECHANIC_GARAGE", "Thợ / Gara"),
            new("DEALER_L1", "Đại lý cấp 1")
        ];

        List<ReportService.PnlGroupAggRow> orders =
        [
            new("RETAIL", 5, 100_000m, 60_000m),
            new("MECHANIC_GARAGE", 3, 200_000m, 120_000m)
        ];

        List<ReportService.PnlGroupAggRow> returns = [];

        List<ReportService.PnlCashAggRow> cash =
        [
            new(SegmentScopes.Shared, 10_000m, 0m),
            new(SegmentScopes.Wholesale, 5_000m, 0m),
            new(SegmentScopes.Retail, 0m, 0m)
        ];

        var pnl = ReportService.BuildPnlFromAggregates(
            from,
            to,
            includeStockAdj: true,
            orders,
            returns,
            cash,
            stockTakeDiffTotal: -1_000m,
            purchaseReturnVarTotal: 0m,
            wholesaleGroups);

        Assert.Equal(300_000m, pnl.NetRevenueTotal);
        Assert.Equal(180_000m, pnl.CogsTotal);
        Assert.Equal(120_000m, pnl.GrossProfitTotal);
        Assert.Equal(3_333m, pnl.SharedRetailAllocated);
        Assert.Equal(6_667m, pnl.SharedWholesaleAllocated);
        Assert.Equal(-333m, pnl.StockAdjRetailAllocated);
        Assert.Equal(-667m, pnl.StockAdjWholesaleAllocated);
        Assert.Equal(33.3m, pnl.RetailRevenueSharePct);
        Assert.Equal(66.7m, pnl.WholesaleRevenueSharePct);
        Assert.Equal(104_000m, pnl.NetProfitTotal);
        Assert.Equal(pnl.NetProfitTotal, pnl.RetailNetProfit + pnl.WholesaleNetProfit + pnl.OtherPnlIncome);

        var mechSub = Assert.Single(pnl.WholesaleSubgroups, g => g.GroupCode == "MECHANIC_GARAGE");
        Assert.Equal(3, mechSub.OrderCount);
        Assert.Equal(200_000m, mechSub.NetRevenue);
        Assert.Equal(80_000m, mechSub.GrossProfit);
        Assert.Equal(40.0m, mechSub.GrossMarginPct);

        var pnlNoAdj = ReportService.BuildPnlFromAggregates(
            from,
            to,
            includeStockAdj: false,
            orders,
            returns,
            cash,
            stockTakeDiffTotal: -1_000m,
            purchaseReturnVarTotal: 0m,
            wholesaleGroups);

        Assert.Equal(-1_000m, pnlNoAdj.RawStockAdjTotal);
        Assert.Equal(0m, pnlNoAdj.EffectiveStockAdj);
        Assert.Equal(105_000m, pnlNoAdj.NetProfitTotal);
    }

    [Fact]
    public void ReportPnlAggregation_NegativeRetailNetRevenue_ClampsShareToZeroAndOneHundred()
    {
        var from = new DateOnly(2026, 4, 1);
        var to = new DateOnly(2026, 4, 30);

        List<ReportService.PnlGroupDef> wholesaleGroups = [new("WHOLESALE_BULK", "Khách sỉ")];
        List<ReportService.PnlGroupAggRow> orders = [new("WHOLESALE_BULK", 2, 1_000_000m, 500_000m)];
        List<ReportService.PnlGroupAggRow> returns = [new("RETAIL", 1, 200_000m, 100_000m)];
        List<ReportService.PnlCashAggRow> cash = [new(SegmentScopes.Shared, 400_000m, 0m)];

        var pnl = ReportService.BuildPnlFromAggregates(
            from,
            to,
            includeStockAdj: true,
            orders,
            returns,
            cash,
            stockTakeDiffTotal: 0m,
            purchaseReturnVarTotal: 0m,
            wholesaleGroups);

        Assert.Equal(-200_000m, pnl.RetailNetRevenue);
        Assert.Equal(1_000_000m, pnl.WholesaleNetRevenue);
        Assert.Equal(0m, pnl.SharedRetailAllocated);
        Assert.Equal(400_000m, pnl.SharedWholesaleAllocated);
        Assert.Equal(0m, pnl.RetailRevenueSharePct);
        Assert.Equal(100m, pnl.WholesaleRevenueSharePct);
        Assert.Equal(pnl.NetProfitTotal, pnl.RetailNetProfit + pnl.WholesaleNetProfit + pnl.OtherPnlIncome);
    }

    [Fact]
    public void ReportPnlAggregation_ZeroNetRevenue_DoesNotDivideByZero()
    {
        var from = new DateOnly(2026, 1, 1);
        var to = new DateOnly(2026, 1, 31);

        var pnl = ReportService.BuildPnlFromAggregates(
            from,
            to,
            includeStockAdj: true,
            orderAggs: [],
            returnAggs: [],
            cashAggs: [new(SegmentScopes.Shared, 250_000m, -50_000m)],
            stockTakeDiffTotal: -10_000m,
            purchaseReturnVarTotal: 5_000m,
            wholesaleGroups: [new("MECHANIC_GARAGE", "Thợ / Gara")]);

        Assert.Equal(0m, pnl.NetRevenueTotal);
        Assert.Equal(0m, pnl.SharedRetailAllocated);
        Assert.Equal(250_000m, pnl.SharedWholesaleAllocated);
        Assert.Equal(0m, pnl.StockAdjRetailAllocated);
        Assert.Equal(-5_000m, pnl.StockAdjWholesaleAllocated);
        Assert.Equal(-50_000m, pnl.OtherPnlIncome);
        Assert.Equal(-305_000m, pnl.NetProfitTotal);
    }

    [Fact]
    public void ReportDashboardAggregation_ComputesTodayYesterdayDeltaAndBuckets()
    {
        var vnToday = new DateOnly(2026, 12, 18);
        var yesterday = vnToday.AddDays(-1);
        var periodFrom = vnToday.AddDays(-6);

        var orders = new List<ReportService.DailySegmentAggRow>
        {
            new(yesterday, true, 1_000_000m, 600_000m),
            new(vnToday, true, 750_000m, 400_000m),
            new(vnToday, false, 500_000m, 300_000m)
        };
        var returns = new List<ReportService.DailySegmentAggRow>
        {
            new(vnToday, true, 50_000m, 25_000m)
        };
        var cash = new List<ReportService.DailyPnlExpenseRow>
        {
            new(vnToday, 100_000m)
        };

        var dto = ReportService.BuildDashboardFromAggregates(
            period: "7d",
            vnToday,
            periodFrom,
            vnToday,
            totalAr: 500_000m,
            totalAp: 200_000m,
            wallets: [new DashboardWalletCardDto(1, "CASH", "Tiền mặt", null, null, 2_000_000m)],
            orders,
            returns,
            cash,
            new StoreAlertsDto([], [], []));

        // Today net = (750k - 50k) + 500k = 1,200,000; COGS = 400k + 300k - 25k = 675,000; GP = 525,000
        Assert.Equal(1_200_000m, dto.TodayNetRevenue);
        Assert.Equal(700_000m, dto.TodayRetailRevenue);
        Assert.Equal(500_000m, dto.TodayWholesaleRevenue);
        Assert.Equal(675_000m, dto.TodayCogs);
        Assert.Equal(525_000m, dto.TodayGrossProfit);
        // Margin = 525,000 / 1,200,000 * 100 = 43.75 -> 43.8 (AwayFromZero)
        Assert.Equal(43.8m, dto.TodayGrossMarginPct);
        // Change vs yesterday = (1,200,000 - 1,000,000) / 1,000,000 * 100 = 20.0%
        Assert.Equal(20.0m, dto.RevenueChangePctVsYesterday);
        Assert.Equal(7, dto.BarBuckets.Count);
        Assert.Equal(1_200_000m, dto.BarBuckets[^1].Revenue);
        Assert.Equal(525_000m, dto.BarBuckets[^1].GrossProfit);
        Assert.Equal(100_000m, dto.BarBuckets[^1].Expense);
    }

    [Fact]
    public async Task SearchDebouncer_CancelsSupersededRequestsAndTracksLatestSequence()
    {
        using var debouncer = new SearchDebouncer(delayMs: 40);
        var executed = new List<string>();

        var t1 = debouncer.DebounceAsync(async (seq, ct) =>
        {
            await Task.Delay(5, ct);
            if (debouncer.IsCurrent(seq))
                executed.Add("first");
        });

        var t2 = debouncer.DebounceAsync(async (seq, ct) =>
        {
            await Task.Delay(5, ct);
            if (debouncer.IsCurrent(seq))
                executed.Add("second");
        });

        await Task.WhenAll(t1, t2);
        Assert.Equal(["second"], executed);

        // BeginImmediate invalidates an older in-flight sequence
        debouncer.BeginImmediate(out var oldSeq);
        debouncer.BeginImmediate(out var newSeq);
        Assert.False(debouncer.IsCurrent(oldSeq));
        Assert.True(debouncer.IsCurrent(newSeq));
    }

    [Fact]
    public void ShellStateNotifier_TrackPageLoad_TracksNestedScopesAndFiresOnceCompleted()
    {
        var notifier = new ShellStateNotifier();
        var completedCount = 0;
        notifier.PageLoadCompleted += () => completedCount++;

        Assert.False(notifier.IsPageLoading);

        var scope1 = notifier.TrackPageLoad();
        Assert.True(notifier.IsPageLoading);

        var scope2 = notifier.TrackPageLoad();
        Assert.True(notifier.IsPageLoading);

        scope1.Dispose();
        scope1.Dispose(); // idempotent double-dispose must not decrement twice
        Assert.True(notifier.IsPageLoading);
        Assert.Equal(0, completedCount);

        scope2.Dispose();
        Assert.False(notifier.IsPageLoading);
        Assert.Equal(1, completedCount);
    }

    [Fact]
    public void ReportService_SqlQueryDtos_CompileInEfCoreModel()
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=kiot_test;Username=postgres;Password=postgres")
            .Options;
        using var db = new AppDbContext(opts);

        var sql1 = db.Database.SqlQuery<ReportService.DailySegmentAggRow>($"SELECT CURRENT_DATE AS \"VnDate\", TRUE AS \"IsRetail\", 0::numeric(18,0) AS \"Revenue\", 0::numeric(18,0) AS \"Cogs\"").ToQueryString();
        var sql2 = db.Database.SqlQuery<ReportService.DailyPnlExpenseRow>($"SELECT CURRENT_DATE AS \"VnDate\", 0::numeric(18,0) AS \"ExpenseDelta\"").ToQueryString();
        var sql3 = db.Database.SqlQuery<ReportService.PnlGroupAggRow>($"SELECT 'RETAIL' AS \"GroupCode\", 0::int AS \"OrderCount\", 0::numeric(18,0) AS \"AmountTotal\", 0::numeric(18,0) AS \"CogsTotal\"").ToQueryString();
        var sql4 = db.Database.SqlQuery<ReportService.PnlCashAggRow>($"SELECT 'SHARED' AS \"SegmentScope\", 0::numeric(18,0) AS \"ExpenseDelta\", 0::numeric(18,0) AS \"OtherIncomeDelta\"").ToQueryString();

        Assert.NotEmpty(sql1);
        Assert.NotEmpty(sql2);
        Assert.NotEmpty(sql3);
        Assert.NotEmpty(sql4);

        // Test InventoryReport GroupBy conditional Sum translation
        var fromUtc = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var toUtc = new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero);
        long[] prodIds = [1L, 2L];
        var invSql = db.InventoryLedger
            .AsNoTracking()
            .Where(l => prodIds.Contains(l.ProductId) && l.CreatedAt < toUtc)
            .GroupBy(l => l.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                Opening = g.Sum(l => l.CreatedAt < fromUtc ? l.QtyDelta : 0m),
                InQty = g.Sum(l => l.CreatedAt >= fromUtc && (l.ChangeType == InventoryChangeTypes.PurchaseIn || l.ChangeType == InventoryChangeTypes.ReturnIn) ? l.QtyDelta : 0m),
                OutQty = g.Sum(l => l.CreatedAt >= fromUtc && (l.ChangeType == InventoryChangeTypes.SalesOut || l.ChangeType == InventoryChangeTypes.PurchaseReturnOut) ? -l.QtyDelta : 0m),
                AdjQty = g.Sum(l => l.CreatedAt >= fromUtc && (l.ChangeType == InventoryChangeTypes.AdjustIn || l.ChangeType == InventoryChangeTypes.AdjustOut) ? l.QtyDelta : 0m)
            })
            .ToQueryString();
        Assert.NotEmpty(invSql);

        // Test DebtService ListSuppliersAsync GroupBy translation
        var vnToday = new DateOnly(2026, 6, 15);
        var soonCutoff = vnToday.AddDays(2);
        long[] supIds = [1L];
        var supSql = db.PurchaseOrders
            .AsNoTracking()
            .Where(p => p.Status == DocumentStatuses.Completed && supIds.Contains(p.SupplierId))
            .GroupBy(p => p.SupplierId)
            .Select(g => new
            {
                SupplierId = g.Key,
                TotalPurchased = g.Sum(x => x.TotalPayable),
                OverdueCount = g.Sum(x => x.RemainingDebt > 0m && x.DueDate != null && x.DueDate < vnToday ? 1 : 0),
                DueSoonCount = g.Sum(x => x.RemainingDebt > 0m && x.DueDate != null && x.DueDate >= vnToday && x.DueDate <= soonCutoff ? 1 : 0)
            })
            .ToQueryString();
        Assert.NotEmpty(supSql);

        // Test CashbookService GroupBy Where Sum translation
        var cashSql = db.CashTransactions
            .AsNoTracking()
            .GroupBy(t => t.FundAccountId)
            .Select(g => new
            {
                AccountId = g.Key,
                TotalIn = g.Where(x => x.TxType == CashTxTypes.Income || x.TxType == CashTxTypes.TransferIn).Sum(x => x.Amount),
                TotalOut = g.Where(x => x.TxType == CashTxTypes.Expense || x.TxType == CashTxTypes.TransferOut).Sum(x => x.Amount)
            })
            .ToQueryString();
        Assert.NotEmpty(cashSql);

        // Test InventoryService FromSqlInterpolated + Include + Skip + Take translation
        var escaped = "test";
        var trimmed = "test";
        var prodPagedSql = db.Products
            .FromSqlInterpolated($"""
                SELECT p.*
                FROM products p
                WHERE (
                    (public.normalize_search_text({escaped}) <> ''
                     AND p.search_text LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!')
                    OR EXISTS (
                        SELECT 1 FROM product_uoms u
                        WHERE u.product_id = p.id AND u.barcode = {trimmed}
                    )
                )
                """)
            .AsNoTracking()
            .Where(p => p.IsActive && (p.OnHandQty - p.ReservedQty) <= p.MinStock)
            .Include(p => p.Category)
            .Include(p => p.Uoms)
            .Include(p => p.Images)
            .OrderByDescending(p => p.Id)
            .Skip(0)
            .Take(50)
            .ToQueryString();
        Assert.NotEmpty(prodPagedSql);

        // Test AlertService & DebtService GroupBy Min(DueDate) translation
        var alertArSql = db.SalesOrders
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
            .ToQueryString();
        Assert.NotEmpty(alertArSql);

        long[] custIds = [1L];
        var custDebtSql = db.SalesOrders
            .AsNoTracking()
            .Where(o => custIds.Contains(o.CustomerId)
                        && o.Status == DocumentStatuses.Completed
                        && o.RemainingDebt > 0m
                        && o.DueDate != null
                        && o.DueDate < vnToday)
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                CustomerId = g.Key,
                OverdueDebt = g.Sum(x => x.RemainingDebt),
                MinDueDate = g.Min(x => x.DueDate!.Value)
            })
            .ToQueryString();
        Assert.NotEmpty(custDebtSql);
    }
}
