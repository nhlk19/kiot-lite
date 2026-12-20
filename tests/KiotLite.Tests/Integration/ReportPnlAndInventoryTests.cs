using KiotLite.Tests.Infrastructure;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;
using KiotLite.Web.Validators;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Tests.Integration;

[Collection(nameof(PostgresCollection))]
public sealed class ReportPnlAndInventoryTests(PostgresTestFixture fixture)
{
    private ReportService CreateReportService() =>
        new(fixture.DbFactory, new AlertService(fixture.DbFactory));

    [Fact]
    public async Task Pnl_AllocatesSharedExpensesAndStockAdjByNetRevenueWithZeroRoundingDrift()
    {
        // Use a dedicated isolated historical date 2025-06-15 so shared test fixture orders on today don't interfere
        var targetDate = new DateOnly(2025, 6, 15);
        var ts = VietnamClock.ToUtcDateTimestamp(targetDate);
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var gRetail = await db.CustomerGroups.FirstAsync(g => g.Code == "RETAIL");
            var gMech = await db.CustomerGroups.FirstAsync(g => g.Code == "MECHANIC_GARAGE");
            var retailCust = await db.Customers.FirstAsync(c => c.Code == "KH-LE");
            var cash = await db.FundAccounts.FirstAsync(f => f.AccountType == FundAccountTypes.Cash);

            var wholesaleCust = new Customer
            {
                Code = $"KH-PNL-{suffix}",
                Name = $"Gara PNL {suffix}",
                GroupId = gMech.Id,
                CreditLimit = 10_000_000m,
                IsActive = true
            };
            db.Customers.Add(wholesaleCust);

            var prod = new Product
            {
                Sku = $"SP-PNL-{suffix}",
                Name = $"Sản phẩm PNL {suffix}",
                BaseUomName = "Cái",
                OnHandQty = 100m,
                AvgCostPrice = 60_000m,
                IsActive = true
            };
            db.Products.Add(prod);
            await db.SaveChangesAsync();

            var uom = new ProductUom { ProductId = prod.Id, UomName = "Cái", Factor = 1m, IsBase = true, AllowSale = true };
            db.ProductUoms.Add(uom);
            await db.SaveChangesAsync();

            // Retail sale: 1 * 100,000đ (COGS = 60,000đ), net rev = 100,000đ (1/3)
            var retailSo = new SalesOrder
            {
                Code = $"DH-R-{suffix}",
                CustomerId = retailCust.Id,
                CustomerGroupIdSnapshot = gRetail.Id,
                OrderDate = ts,
                Status = DocumentStatuses.Completed,
                PaymentStatus = PaymentStatuses.Paid,
                SubtotalAmount = 100_000m,
                OrderTotal = 100_000m,
                PaidAmount = 100_000m
            };
            // Wholesale sale: 2 * 100,000đ = 200,000đ (COGS = 120,000đ), net rev = 200,000đ (2/3)
            var wholeSo = new SalesOrder
            {
                Code = $"DH-W-{suffix}",
                CustomerId = wholesaleCust.Id,
                CustomerGroupIdSnapshot = gMech.Id,
                OrderDate = ts,
                Status = DocumentStatuses.Completed,
                PaymentStatus = PaymentStatuses.Paid,
                SubtotalAmount = 200_000m,
                OrderTotal = 200_000m,
                PaidAmount = 200_000m
            };
            db.SalesOrders.AddRange(retailSo, wholeSo);
            await db.SaveChangesAsync();

            db.SalesOrderItems.AddRange(
                new SalesOrderItem
                {
                    SalesOrderId = retailSo.Id,
                    ProductId = prod.Id,
                    UomId = uom.Id,
                    UomNameSnapshot = "Cái",
                    UomFactor = 1m,
                    Qty = 1m,
                    BaseQty = 1m,
                    UnitPrice = 100_000m,
                    LineTotal = 100_000m,
                    CostPriceSnapshot = 60_000m
                },
                new SalesOrderItem
                {
                    SalesOrderId = wholeSo.Id,
                    ProductId = prod.Id,
                    UomId = uom.Id,
                    UomNameSnapshot = "Cái",
                    UomFactor = 1m,
                    Qty = 2m,
                    BaseQty = 2m,
                    UnitPrice = 100_000m,
                    LineTotal = 200_000m,
                    CostPriceSnapshot = 60_000m
                });

            // Shared expense = 10,000đ (cannot divide evenly by 3 -> 3,333đ Retail + 6,667đ Wholesale!)
            var sharedTx = new CashTransaction
            {
                Code = $"PC-SH-{suffix}",
                FundAccountId = cash.Id,
                TxType = CashTxTypes.Expense,
                Amount = 10_000m,
                BalanceAfter = cash.CurrentBalance,
                TxDate = ts,
                IncludeInPnl = true,
                SegmentScope = SegmentScopes.Shared,
                SourceType = CashSourceTypes.Manual
            };
            // Direct wholesale = 5,000đ + Reversed retail expense = 4,000đ (cancelled by reversal)
            var dirWhTx = new CashTransaction
            {
                Code = $"PC-DW-{suffix}",
                FundAccountId = cash.Id,
                TxType = CashTxTypes.Expense,
                Amount = 5_000m,
                BalanceAfter = cash.CurrentBalance,
                TxDate = ts,
                IncludeInPnl = true,
                SegmentScope = SegmentScopes.Wholesale,
                SourceType = CashSourceTypes.Manual
            };
            var dirRetOrig = new CashTransaction
            {
                Code = $"PC-DRO-{suffix}",
                FundAccountId = cash.Id,
                TxType = CashTxTypes.Expense,
                Amount = 4_000m,
                BalanceAfter = cash.CurrentBalance,
                TxDate = ts,
                IncludeInPnl = true,
                SegmentScope = SegmentScopes.Retail,
                SourceType = CashSourceTypes.Manual,
                IsReversed = true
            };
            db.CashTransactions.AddRange(sharedTx, dirWhTx, dirRetOrig);
            await db.SaveChangesAsync();

            db.CashTransactions.Add(new CashTransaction
            {
                Code = $"PT-DRR-{suffix}",
                FundAccountId = cash.Id,
                TxType = CashTxTypes.Income,
                Amount = 4_000m,
                BalanceAfter = cash.CurrentBalance,
                TxDate = ts,
                IncludeInPnl = true,
                SegmentScope = SegmentScopes.Retail,
                SourceType = CashSourceTypes.Reversal,
                PairTxId = dirRetOrig.Id
            });

            // StockTake diff = -1,000đ (1/3 = -333 Retail, -667 Wholesale)
            var st = new StockTake
            {
                Code = $"KK-PNL-{suffix}",
                ScopeType = "ALL",
                TakeDate = ts,
                Status = DocumentStatuses.Balanced,
                TotalDiffQty = -1m,
                TotalDiffValue = -1_000m,
                BalancedAt = ts
            };
            db.StockTakes.Add(st);
            await db.SaveChangesAsync();

            db.StockTakeItems.Add(new StockTakeItem
            {
                StockTakeId = st.Id,
                ProductId = prod.Id,
                CountedUomId = uom.Id,
                CountedQty = 99m,
                SystemOnHandQty = 100m,
                ActualBaseQty = 99m,
                DiffBaseQty = -1m,
                AvgCostSnapshot = 1_000m,
                DiffValue = -1_000m
            });
            await db.SaveChangesAsync();
        }

        var reportSvc = CreateReportService();
        var pnl = await reportSvc.GetPnlAsync(targetDate, targetDate, includeStockAdj: true);

        Assert.Equal(300_000m, pnl.NetRevenueTotal);
        Assert.Equal(180_000m, pnl.CogsTotal);
        Assert.Equal(120_000m, pnl.GrossProfitTotal);
        Assert.Equal(0m, pnl.DirectRetailExpense); // Reversal cancelled out 4,000đ!
        Assert.Equal(5_000m, pnl.DirectWholesaleExpense);
        Assert.Equal(10_000m, pnl.SharedExpenseTotal);
        Assert.Equal(3_333m, pnl.SharedRetailAllocated);
        Assert.Equal(6_667m, pnl.SharedWholesaleAllocated);
        Assert.Equal(-1_000m, pnl.EffectiveStockAdj);
        Assert.Equal(-333m, pnl.StockAdjRetailAllocated);
        Assert.Equal(-667m, pnl.StockAdjWholesaleAllocated);
        Assert.Equal(pnl.NetProfitTotal, pnl.RetailNetProfit + pnl.WholesaleNetProfit);
        Assert.Equal(104_000m, pnl.NetProfitTotal);

        var pnlNoAdj = await reportSvc.GetPnlAsync(targetDate, targetDate, includeStockAdj: false);
        Assert.Equal(0m, pnlNoAdj.EffectiveStockAdj);
        Assert.Equal(105_000m, pnlNoAdj.NetProfitTotal);
    }

    [Fact]
    public async Task InventoryXntAndDebtAging_ComputeExactMovementsAndBuckets()
    {
        var reportSvc = CreateReportService();
        var d0 = new DateOnly(2025, 4, 1);
        var d1 = new DateOnly(2025, 4, 10);
        var d2 = new DateOnly(2025, 4, 20);
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        long prodId;
        long custId;
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var prod = new Product
            {
                Sku = $"SP-XNT-{suffix}",
                Name = $"Sản phẩm XNT {suffix}",
                BaseUomName = "Chai",
                OnHandQty = 14m,
                AvgCostPrice = 50_000m,
                IsActive = true
            };
            db.Products.Add(prod);

            var gMech = await db.CustomerGroups.FirstAsync(g => g.Code == "MECHANIC_GARAGE");
            var cust = new Customer
            {
                Code = $"KH-AG-{suffix}",
                Name = $"Khách Tuổi Nợ {suffix}",
                GroupId = gMech.Id,
                CurrentDebt = 4_000_000m,
                IsActive = true
            };
            db.Customers.Add(cust);
            await db.SaveChangesAsync();
            prodId = prod.Id;
            custId = cust.Id;

            db.InventoryLedger.AddRange(
                new InventoryLedger
                {
                    ProductId = prod.Id,
                    ChangeType = InventoryChangeTypes.PurchaseIn,
                    QtyDelta = 20m,
                    BalanceAfter = 20m,
                    UnitCost = 50_000m,
                    RefType = "PURCHASE_ORDER",
                    RefId = 1,
                    RefCode = $"PN-X0-{suffix}",
                    CreatedAt = VietnamClock.ToUtcDateTimestamp(d0) // Opening = 20
                },
                new InventoryLedger
                {
                    ProductId = prod.Id,
                    ChangeType = InventoryChangeTypes.PurchaseIn,
                    QtyDelta = 10m,
                    BalanceAfter = 30m,
                    UnitCost = 50_000m,
                    RefType = "PURCHASE_ORDER",
                    RefId = 2,
                    RefCode = $"PN-X1-{suffix}",
                    CreatedAt = VietnamClock.ToUtcDateTimestamp(d1) // +10 In
                },
                new InventoryLedger
                {
                    ProductId = prod.Id,
                    ChangeType = InventoryChangeTypes.SalesOut,
                    QtyDelta = -12m,
                    BalanceAfter = 18m,
                    UnitCost = 50_000m,
                    RefType = "SALES_ORDER",
                    RefId = 1,
                    RefCode = $"DH-X1-{suffix}",
                    CreatedAt = VietnamClock.ToUtcDateTimestamp(d1.AddDays(1)) // 12 Out
                },
                new InventoryLedger
                {
                    ProductId = prod.Id,
                    ChangeType = InventoryChangeTypes.AdjustOut,
                    QtyDelta = -4m,
                    BalanceAfter = 14m,
                    UnitCost = 50_000m,
                    RefType = "STOCK_TAKE",
                    RefId = 1,
                    RefCode = $"KK-X1-{suffix}",
                    CreatedAt = VietnamClock.ToUtcDateTimestamp(d2) // -4 Adj
                });

            var vnToday = VietnamClock.TodayDate();
            db.SalesOrders.AddRange(
                new SalesOrder
                {
                    Code = $"DH-AG0-{suffix}",
                    CustomerId = custId,
                    CustomerGroupIdSnapshot = gMech.Id,
                    OrderDate = VietnamClock.UtcNow,
                    DueDate = vnToday.AddDays(5), // InTerm
                    Status = DocumentStatuses.Completed,
                    PaymentStatus = PaymentStatuses.Unpaid,
                    SubtotalAmount = 1_000_000m,
                    OrderTotal = 1_000_000m,
                    RemainingDebt = 1_000_000m
                },
                new SalesOrder
                {
                    Code = $"DH-AG10-{suffix}",
                    CustomerId = custId,
                    CustomerGroupIdSnapshot = gMech.Id,
                    OrderDate = VietnamClock.UtcNow.AddDays(-20),
                    DueDate = vnToday.AddDays(-10), // 1-15d overdue
                    Status = DocumentStatuses.Completed,
                    PaymentStatus = PaymentStatuses.Unpaid,
                    SubtotalAmount = 1_000_000m,
                    OrderTotal = 1_000_000m,
                    RemainingDebt = 1_000_000m
                },
                new SalesOrder
                {
                    Code = $"DH-AG20-{suffix}",
                    CustomerId = custId,
                    CustomerGroupIdSnapshot = gMech.Id,
                    OrderDate = VietnamClock.UtcNow.AddDays(-30),
                    DueDate = vnToday.AddDays(-20), // 16-30d overdue
                    Status = DocumentStatuses.Completed,
                    PaymentStatus = PaymentStatuses.Unpaid,
                    SubtotalAmount = 1_000_000m,
                    OrderTotal = 1_000_000m,
                    RemainingDebt = 1_000_000m
                },
                new SalesOrder
                {
                    Code = $"DH-AG40-{suffix}",
                    CustomerId = custId,
                    CustomerGroupIdSnapshot = gMech.Id,
                    OrderDate = VietnamClock.UtcNow.AddDays(-60),
                    DueDate = vnToday.AddDays(-40), // >30d overdue
                    Status = DocumentStatuses.Completed,
                    PaymentStatus = PaymentStatuses.Unpaid,
                    SubtotalAmount = 1_000_000m,
                    OrderTotal = 1_000_000m,
                    RemainingDebt = 1_000_000m
                });
            await db.SaveChangesAsync();
        }

        var xnt = await reportSvc.GetInventoryReportAsync(d1, d2);
        var row = Assert.Single(xnt.Rows, r => r.ProductId == prodId);
        Assert.Equal(20m, row.OpeningQty);
        Assert.Equal(10m, row.InQty);
        Assert.Equal(12m, row.OutQty);
        Assert.Equal(-4m, row.AdjQty);
        Assert.Equal(14m, row.ClosingQty);
        Assert.Equal(700_000m, row.InventoryValue);

        var aging = await reportSvc.GetDebtAgingAsync("AR");
        var arRow = Assert.Single(aging.Rows, r => r.PartyId == custId);
        Assert.Equal(1_000_000m, arRow.InTerm);
        Assert.Equal(1_000_000m, arRow.Overdue1To15);
        Assert.Equal(1_000_000m, arRow.Overdue16To30);
        Assert.Equal(1_000_000m, arRow.OverdueOver30);
        Assert.Equal(4_000_000m, arRow.TotalDebt);
    }

    [Fact]
    public async Task DevDemoSeeder_SeedsRealisticConsistentDataIdempotently()
    {
        var csb = new Npgsql.NpgsqlConnectionStringBuilder(fixture.ConnectionString);
        var adminCs = csb.ConnectionString;
        var isoDbName = $"kiot_seed_test_{Guid.NewGuid():N}";

        await using (var adminConn = new Npgsql.NpgsqlConnection(adminCs))
        {
            await adminConn.OpenAsync();
            await using var createCmd = new Npgsql.NpgsqlCommand($"CREATE DATABASE \"{isoDbName}\";", adminConn);
            await createCmd.ExecuteNonQueryAsync();
        }

        try
        {
            csb.Database = isoDbName;
            var isoConnStr = csb.ConnectionString;
            var migrationsDir = FindMigrationsDir();
            DbMigrationRunner.EnsureMigrated(isoConnStr, migrationsDir);

            var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(isoConnStr).Options;
            IDbContextFactory<AppDbContext> isoFactory = new TestDbContextFactory(options);

            // Clean Go-live DB checks (DECISION-09)
            await using (var cleanDb = await isoFactory.CreateDbContextAsync())
            {
                Assert.Equal(0, await cleanDb.Products.CountAsync());
                Assert.Equal(2, await cleanDb.FundAccounts.CountAsync());
                Assert.All(await cleanDb.FundAccounts.ToListAsync(), f => Assert.Equal(0m, f.CurrentBalance));
            }

            // 1. Seed twice -> first true, second false (idempotent)
            var firstRun = await DevDemoSeeder.SeedAsync(isoFactory);
            Assert.True(firstRun);

            var secondRun = await DevDemoSeeder.SeedAsync(isoFactory);
            Assert.False(secondRun);

            await using var db = await isoFactory.CreateDbContextAsync();

            // 2. Verify products & exact mathematical stock/ledger reconciliation
            var products = await db.Products.AsNoTracking().ToListAsync();
            Assert.True(products.Count >= 12);

            var ledgerSums = await db.InventoryLedger
                .GroupBy(l => l.ProductId)
                .Select(g => new { g.Key, Qty = g.Sum(x => x.QtyDelta) })
                .ToDictionaryAsync(x => x.Key, x => x.Qty);

            var confirmedReserved = await db.SalesOrderItems
                .Include(i => i.SalesOrder)
                .Where(i => i.SalesOrder.Status == DocumentStatuses.Confirmed)
                .GroupBy(i => i.ProductId)
                .Select(g => new { g.Key, Qty = g.Sum(x => x.BaseQty) })
                .ToDictionaryAsync(x => x.Key, x => x.Qty);

            foreach (var p in products)
            {
                var expectedOnHand = ledgerSums.TryGetValue(p.Id, out var q) ? q : 0m;
                var expectedReserved = confirmedReserved.TryGetValue(p.Id, out var r) ? r : 0m;
                Assert.Equal(expectedOnHand, p.OnHandQty);
                Assert.Equal(expectedReserved, p.ReservedQty);
                Assert.True(p.OnHandQty >= p.ReservedQty);
            }

            // Verify key mockup test conditions exist
            var loc = products.First(p => p.Sku == "LN-HON-WIN");
            Assert.Equal(18m, loc.OnHandQty);
            Assert.Equal(10m, loc.ReservedQty);

            var hoangLong = await db.Customers.FirstAsync(c => c.Code == "KH-0003");
            Assert.Equal(2_400_000m, hoangLong.CreditBalance);

            // 3. Verify Customer & Supplier current_debt match open COMPLETED orders
            var arByCust = await db.SalesOrders
                .Where(o => o.Status == DocumentStatuses.Completed)
                .GroupBy(o => o.CustomerId)
                .Select(g => new { g.Key, Debt = g.Sum(x => x.RemainingDebt) })
                .ToDictionaryAsync(x => x.Key, x => x.Debt);

            foreach (var c in await db.Customers.AsNoTracking().ToListAsync())
            {
                var expDebt = arByCust.TryGetValue(c.Id, out var d) ? d : 0m;
                Assert.Equal(expDebt, c.CurrentDebt);
            }

            var apBySup = await db.PurchaseOrders
                .Where(p => p.Status == DocumentStatuses.Completed)
                .GroupBy(p => p.SupplierId)
                .Select(g => new { g.Key, Debt = g.Sum(x => x.RemainingDebt) })
                .ToDictionaryAsync(x => x.Key, x => x.Debt);

            foreach (var s in await db.Suppliers.AsNoTracking().ToListAsync())
            {
                var expDebt = apBySup.TryGetValue(s.Id, out var d) ? d : 0m;
                Assert.Equal(expDebt, s.CurrentDebt);
            }

            // 4. Verify FundAccounts reconcile with OpeningBalance + CashTransactions
            var wallets = await db.FundAccounts.AsNoTracking().ToListAsync();
            Assert.Equal(2, wallets.Count);
            Assert.Contains(wallets, w => w.Code == "CASH");
            Assert.Contains(wallets, w => w.Code == "BUSINESS_BANK");
            var cashDeltas = await db.CashTransactions
                .GroupBy(t => t.FundAccountId)
                .Select(g => new
                {
                    g.Key,
                    Delta = g.Sum(t => t.TxType == CashTxTypes.Income || t.TxType == CashTxTypes.TransferIn ? t.Amount : -t.Amount)
                })
                .ToDictionaryAsync(x => x.Key, x => x.Delta);

            foreach (var w in wallets)
            {
                var d = cashDeltas.TryGetValue(w.Id, out var delta) ? delta : 0m;
                Assert.Equal(w.OpeningBalance + d, w.CurrentBalance);
            }

            // 5. Verify Dashboard & P&L produce rich non-zero analytics & live alerts
            var isoReportSvc = new ReportService(isoFactory, new AlertService(isoFactory));
            var dash = await isoReportSvc.GetDashboardAsync("7d");
            Assert.True(dash.TodayNetRevenue > 0m);
            Assert.True(dash.TotalArDebt > 0m);
            Assert.True(dash.TotalApDebt > 0m);
            Assert.NotEmpty(dash.Alerts.StockAlerts);
            Assert.NotEmpty(dash.Alerts.OverdueArAlerts);
            Assert.NotEmpty(dash.Alerts.DueApAlerts);

            var (monthFrom, monthTo) = ReportService.ResolvePeriodRange("month");
            var pnl = await isoReportSvc.GetPnlAsync(monthFrom, monthTo, includeStockAdj: true);
            Assert.True(pnl.NetRevenueTotal > 0m);
            Assert.Equal(pnl.NetProfitTotal, pnl.RetailNetProfit + pnl.WholesaleNetProfit + pnl.OtherPnlIncome);
        }
        finally
        {
            Npgsql.NpgsqlConnection.ClearAllPools();
            await using var adminConn = new Npgsql.NpgsqlConnection(adminCs);
            await adminConn.OpenAsync();
            await using var dropCmd = new Npgsql.NpgsqlCommand($"DROP DATABASE IF EXISTS \"{isoDbName}\" WITH (FORCE);", adminConn);
            await dropCmd.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task Pnl_CrossPeriodManualIncomeReversal_ReducesOtherIncomeWithoutInflatingExpenses()
    {
        var prevDate = new DateOnly(2024, 11, 20);
        var currFrom = new DateOnly(2024, 12, 1);
        var currDate = new DateOnly(2024, 12, 10);
        var currTo = new DateOnly(2024, 12, 31);
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var cash = await db.FundAccounts.FirstAsync(f => f.AccountType == FundAccountTypes.Cash);

            var origIncome = new CashTransaction
            {
                Code = $"PT-XP-{suffix}",
                FundAccountId = cash.Id,
                TxType = CashTxTypes.Income,
                Amount = 500_000m,
                BalanceAfter = cash.CurrentBalance,
                TxDate = VietnamClock.ToUtcDateTimestamp(prevDate),
                IncludeInPnl = true,
                SegmentScope = SegmentScopes.Shared,
                SourceType = CashSourceTypes.Manual,
                IsReversed = true
            };
            db.CashTransactions.Add(origIncome);
            await db.SaveChangesAsync();

            var revExpense = new CashTransaction
            {
                Code = $"PC-XPR-{suffix}",
                FundAccountId = cash.Id,
                TxType = CashTxTypes.Expense,
                Amount = 500_000m,
                BalanceAfter = cash.CurrentBalance,
                TxDate = VietnamClock.ToUtcDateTimestamp(currDate),
                IncludeInPnl = true,
                SegmentScope = SegmentScopes.Shared,
                SourceType = CashSourceTypes.Reversal,
                PairTxId = origIncome.Id
            };
            db.CashTransactions.Add(revExpense);
            await db.SaveChangesAsync();
        }

        var reportSvc = CreateReportService();
        var pnlDec = await reportSvc.GetPnlAsync(currFrom, currTo, includeStockAdj: true);
        Assert.Equal(0m, pnlDec.SharedExpenseTotal);
        Assert.Equal(-500_000m, pnlDec.OtherPnlIncome);
        Assert.Equal(-500_000m, pnlDec.NetProfitTotal);

        var pnlNovDec = await reportSvc.GetPnlAsync(prevDate, currTo, includeStockAdj: true);
        Assert.Equal(0m, pnlNovDec.SharedExpenseTotal);
        Assert.Equal(0m, pnlNovDec.OtherPnlIncome);
        Assert.Equal(0m, pnlNovDec.NetProfitTotal);
    }

    [Fact]
    public async Task Pnl_RecognizesConfirmedOrderRevenueInCompletionMonth_NotCreationMonth()
    {
        var orderMonthDate = new DateOnly(2024, 6, 28);
        var completeMonthDate = new DateOnly(2024, 7, 2);
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var prod = new Product
            {
                Sku = $"SP-CM-{suffix}",
                Name = $"Cross Month {suffix}",
                BaseUomName = "Cái",
                OnHandQty = 10m,
                AvgCostPrice = 40_000m,
                IsActive = true
            };
            db.Products.Add(prod);
            await db.SaveChangesAsync();

            var uom = new ProductUom { ProductId = prod.Id, UomName = "Cái", Factor = 1m, IsBase = true, AllowSale = true };
            db.ProductUoms.Add(uom);
            await db.SaveChangesAsync();

            var retailCustId = await db.Customers.Where(c => c.Code == "KH-LE").Select(c => c.Id).FirstAsync();
            var groupId = await db.Customers.Where(c => c.Id == retailCustId).Select(c => c.GroupId).FirstAsync();

            var order = new SalesOrder
            {
                Code = $"DH-CM-{suffix}",
                CustomerId = retailCustId,
                CustomerGroupIdSnapshot = groupId,
                OrderDate = VietnamClock.ToUtcDateTimestamp(orderMonthDate),
                CompletedAt = VietnamClock.ToUtcDateTimestamp(completeMonthDate),
                Status = DocumentStatuses.Completed,
                PaymentStatus = PaymentStatuses.Paid,
                SubtotalAmount = 100_000m,
                OrderTotal = 100_000m,
                PaidAmount = 100_000m,
                RemainingDebt = 0m
            };
            db.SalesOrders.Add(order);
            await db.SaveChangesAsync();

            db.SalesOrderItems.Add(new SalesOrderItem
            {
                SalesOrderId = order.Id,
                ProductId = prod.Id,
                UomId = uom.Id,
                UomNameSnapshot = "Cái",
                UomFactor = 1m,
                Qty = 1m,
                BaseQty = 1m,
                UnitPrice = 100_000m,
                LineTotal = 100_000m,
                CostPriceSnapshot = 40_000m
            });
            await db.SaveChangesAsync();
        }

        var reportSvc = CreateReportService();
        var junePnl = await reportSvc.GetPnlAsync(new DateOnly(2024, 6, 1), new DateOnly(2024, 6, 30), includeStockAdj: true);
        var julyPnl = await reportSvc.GetPnlAsync(new DateOnly(2024, 7, 1), new DateOnly(2024, 7, 31), includeStockAdj: true);

        Assert.Equal(0m, junePnl.NetRevenueTotal);
        Assert.Equal(100_000m, julyPnl.NetRevenueTotal);
        Assert.Equal(40_000m, julyPnl.CogsTotal);
        Assert.Equal(60_000m, julyPnl.GrossProfitTotal);
    }

    [Fact]
    public async Task InventoryReport_IncludesDeactivatedProductsWithStockOrLedger_AndAlignsBackdatedPoAndPrDates()
    {
        var fromDate = new DateOnly(2024, 8, 10);
        var toDate = new DateOnly(2024, 8, 12);
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        long activeBackdatedProdId;
        long inactiveWithStockProdId;
        long inactiveEmptyProdId;

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var sup = new Supplier { Code = $"NCC-BD-{suffix}", Name = $"NCC BD {suffix}", DefaultPaymentDays = 15, IsActive = true };
            var pActive = new Product { Sku = $"SP-BDA-{suffix}", Name = $"Backdated Active {suffix}", BaseUomName = "Cái", IsActive = true };
            var pInactiveUsed = new Product { Sku = $"SP-INU-{suffix}", Name = $"Inactive Used {suffix}", BaseUomName = "Cái", OnHandQty = 7m, AvgCostPrice = 40_000m, IsActive = false };
            var pInactiveEmpty = new Product { Sku = $"SP-INE-{suffix}", Name = $"Inactive Empty {suffix}", BaseUomName = "Cái", OnHandQty = 0m, AvgCostPrice = 0m, IsActive = false };

            db.Suppliers.Add(sup);
            db.Products.AddRange(pActive, pInactiveUsed, pInactiveEmpty);
            await db.SaveChangesAsync();

            var uomA = new ProductUom { ProductId = pActive.Id, UomName = "Cái", Factor = 1m, IsBase = true, AllowSale = true, IsDefaultPurchase = true };
            db.ProductUoms.Add(uomA);
            db.InventoryLedger.Add(new InventoryLedger
            {
                ProductId = pInactiveUsed.Id,
                ChangeType = InventoryChangeTypes.PurchaseIn,
                QtyDelta = 7m,
                BalanceAfter = 7m,
                UnitCost = 40_000m,
                RefType = "PURCHASE_ORDER",
                RefId = 999,
                RefCode = $"PN-INU-{suffix}",
                CreatedAt = VietnamClock.ToUtcDateTimestamp(fromDate)
            });
            await db.SaveChangesAsync();

            activeBackdatedProdId = pActive.Id;
            inactiveWithStockProdId = pInactiveUsed.Id;
            inactiveEmptyProdId = pInactiveEmpty.Id;

            var purchasingSvc = new PurchasingService(fixture.DbFactory, new SavePurchaseOrderValidator());
            var poRes = await purchasingSvc.CompleteAsync(new SavePurchaseOrderRequest(
                Id: null,
                SupplierId: sup.Id,
                OrderDate: fromDate,
                DueDate: null,
                AllocationMethod: PurchaseAllocationMethods.ByValue,
                OrderDiscountType: DiscountTypes.Amount,
                OrderDiscountValue: 0m,
                Note: "Backdated PO",
                Items: [new PurchaseOrderItemInput(pActive.Id, uomA.Id, 10m, 50_000m, DiscountTypes.Amount, 0m)],
                Costs: [],
                Payments: []));
            Assert.True(poRes.Success, poRes.Error?.Message);

            var poItemId = await db.PurchaseOrderItems
                .Where(i => i.PurchaseOrderId == poRes.Data!.Id)
                .Select(i => i.Id)
                .FirstAsync();

            var returnSvc = new ReturnService(fixture.DbFactory, new CompletePurchaseReturnValidator(), new CompleteSalesReturnValidator());
            var prRes = await returnSvc.CompletePurchaseReturnAsync(new CompletePurchaseReturnRequest(
                SupplierId: sup.Id,
                PurchaseOrderId: poRes.Data!.Id,
                ReturnDate: toDate,
                SettlementMode: PurchaseReturnSettlementModes.OffsetAp,
                FundAccountId: null,
                Note: "Backdated PR",
                Items: [new PurchaseReturnItemInput(poItemId, pActive.Id, uomA.Id, 3m, 50_000m)]));
            Assert.True(prRes.Success, prRes.Error?.Message);
        }

        var reportSvc = CreateReportService();
        var xnt = await reportSvc.GetInventoryReportAsync(fromDate, toDate);

        var bdRow = Assert.Single(xnt.Rows, r => r.ProductId == activeBackdatedProdId);
        Assert.Equal(0m, bdRow.OpeningQty);
        Assert.Equal(10m, bdRow.InQty);
        Assert.Equal(3m, bdRow.OutQty);
        Assert.Equal(7m, bdRow.ClosingQty);
        Assert.Equal(350_000m, bdRow.InventoryValue);

        var inuRow = Assert.Single(xnt.Rows, r => r.ProductId == inactiveWithStockProdId);
        Assert.Equal(7m, inuRow.InQty);
        Assert.Equal(7m, inuRow.ClosingQty);
        Assert.Equal(280_000m, inuRow.InventoryValue);

        Assert.DoesNotContain(xnt.Rows, r => r.ProductId == inactiveEmptyProdId);
    }

    private static string FindMigrationsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "db", "migrations");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate db/migrations.");
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
    }
}
