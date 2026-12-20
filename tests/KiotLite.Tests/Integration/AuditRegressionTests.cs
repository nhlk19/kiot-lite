using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using KiotLite.Tests.Infrastructure;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;
using KiotLite.Web.Validators;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Minio;

namespace KiotLite.Tests.Integration;

public sealed class AuditRegressionTests(PostgresTestFixture fixture) : IClassFixture<PostgresTestFixture>
{
    [Fact]
    public async Task DevDemoSeeder_ProducesConsistentBalancesDebtsStockAndReports()
    {
        var isolated = new PostgresTestFixture();
        await isolated.InitializeAsync();
        try
        {
            var firstRun = await DevDemoSeeder.SeedAsync(isolated.DbFactory);
            Assert.True(firstRun);

            var secondRun = await DevDemoSeeder.SeedAsync(isolated.DbFactory);
            Assert.False(secondRun);

            await using var db = await isolated.DbFactory.CreateDbContextAsync();

            // 1. Every wallet balance == OpeningBalance + TotalIn - TotalOut
            var wallets = await db.FundAccounts.AsNoTracking().ToListAsync();
            var cashTx = await db.CashTransactions.AsNoTracking().ToListAsync();
            foreach (var w in wallets)
            {
                var totIn = cashTx
                    .Where(t => t.FundAccountId == w.Id && (t.TxType == CashTxTypes.Income || t.TxType == CashTxTypes.TransferIn))
                    .Sum(t => t.Amount);
                var totOut = cashTx
                    .Where(t => t.FundAccountId == w.Id && (t.TxType == CashTxTypes.Expense || t.TxType == CashTxTypes.TransferOut))
                    .Sum(t => t.Amount);
                Assert.Equal(w.OpeningBalance + totIn - totOut, w.CurrentBalance);
            }

            // 2. Every customer CurrentDebt == SUM(Completed SalesOrders RemainingDebt)
            var customers = await db.Customers.AsNoTracking().ToListAsync();
            var orders = await db.SalesOrders.AsNoTracking().ToListAsync();
            foreach (var c in customers)
            {
                var orderDebt = orders
                    .Where(o => o.CustomerId == c.Id && o.Status == DocumentStatuses.Completed)
                    .Sum(o => o.RemainingDebt);
                Assert.Equal(orderDebt, c.CurrentDebt);
            }

            // 3. Every supplier CurrentDebt == SUM(Completed PurchaseOrders RemainingDebt)
            var suppliers = await db.Suppliers.AsNoTracking().ToListAsync();
            var pos = await db.PurchaseOrders.AsNoTracking().ToListAsync();
            foreach (var s in suppliers)
            {
                var poDebt = pos
                    .Where(p => p.SupplierId == s.Id && p.Status == DocumentStatuses.Completed)
                    .Sum(p => p.RemainingDebt);
                Assert.Equal(poDebt, s.CurrentDebt);
            }

            // 4. Every product OnHandQty == SUM(InventoryLedger QtyDelta)
            var products = await db.Products.AsNoTracking().ToListAsync();
            var ledger = await db.InventoryLedger.AsNoTracking().ToListAsync();
            foreach (var p in products)
            {
                var sumDelta = ledger.Where(l => l.ProductId == p.Id).Sum(l => l.QtyDelta);
                Assert.Equal(sumDelta, p.OnHandQty);
            }

            // 5. All Phase 4 & 5 services execute cleanly over seeded data
            var alertSvc = new AlertService(isolated.DbFactory);
            var reportSvc = new ReportService(isolated.DbFactory, alertSvc);
            var cashSvc = new CashbookService(isolated.DbFactory, new CreateCashVoucherValidator(), new CashTransferValidator());
            var debtSvc = new DebtService(isolated.DbFactory, new SaveCustomerValidator(), new CollectCustomerDebtValidator(), new SaveSupplierValidator(), new PaySupplierDebtValidator());

            var dash = await reportSvc.GetDashboardAsync("month");
            Assert.NotNull(dash);
            Assert.NotEmpty(dash.Wallets);

            var (fromDate, toDate) = ReportService.ResolvePeriodRange("quarter");
            var pnl = await reportSvc.GetPnlAsync(fromDate, toDate, includeStockAdj: true);
            Assert.True(pnl.GrossSalesTotal > 0m);

            var inv = await reportSvc.GetInventoryReportAsync(fromDate, toDate);
            Assert.NotEmpty(inv.Rows);

            var arAging = await reportSvc.GetDebtAgingAsync("AR");
            var apAging = await reportSvc.GetDebtAgingAsync("AP");
            Assert.True(arAging.GrandTotalDebt > 0m);
            Assert.True(apAging.GrandTotalDebt > 0m);

            var alerts = await alertSvc.GetAlertsAsync();
            Assert.True(alerts.TotalCount > 0);

            var cb = await cashSvc.GetSummaryAndTransactionsAsync(new CashbookFilterRequest());
            Assert.NotEmpty(cb.Transactions);

            var custList = await debtSvc.ListCustomersAsync();
            var supList = await debtSvc.ListSuppliersAsync();
            Assert.NotEmpty(custList);
            Assert.NotEmpty(supList);
        }
        finally
        {
            await isolated.DisposeAsync();
        }
    }

    [Fact]
    public async Task Cashbook_SearchBeyondMaxRows_FindsOlderMatchingVouchers()
    {
        var cashSvc = new CashbookService(fixture.DbFactory, new CreateCashVoucherValidator(), new CashTransferValidator());
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var needle = $"OLDNEEDLE{suffix}";

        long cashId;
        long expCatId;
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            cashId = await db.FundAccounts.Where(f => f.AccountType == FundAccountTypes.Cash).Select(f => f.Id).FirstAsync();
            expCatId = await db.ExpenseCategories.Where(e => e.IsActive).Select(e => e.Id).FirstAsync();
        }

        // Insert 1 older target transaction and 5 newer transactions on a later day
        var olderRes = await cashSvc.CreateExpenseAsync(new CreateCashVoucherRequest(
            cashId, 15_000m, new DateOnly(2023, 5, 1), expCatId, false, SegmentScopes.Shared, $"Chi đặc biệt {needle}"));
        Assert.True(olderRes.Success, olderRes.Error?.Message);

        for (var i = 0; i < 5; i++)
        {
            var newer = await cashSvc.CreateExpenseAsync(new CreateCashVoucherRequest(
                cashId, 10_000m, new DateOnly(2023, 5, 2 + i), expCatId, false, SegmentScopes.Shared, $"Chi mới {suffix} #{i}"));
            Assert.True(newer.Success, newer.Error?.Message);
        }

        var filtered = await cashSvc.GetSummaryAndTransactionsAsync(new CashbookFilterRequest(
            Search: needle,
            FromDate: new DateOnly(2023, 5, 1),
            ToDate: new DateOnly(2023, 5, 10),
            MaxRows: 2));

        var hit = Assert.Single(filtered.Transactions);
        Assert.Equal(olderRes.Data!.Code, hit.Code);
    }

    [Fact]
    public async Task CashbookExportEndpoint_HonorsExpenseCategoryIdFilter()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        long catAId, catBId, cashId;
        string codeA, codeB;

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var catA = new ExpenseCategory { Name = $"CatA-{suffix}", DefaultIncludeInPnl = true, DefaultSegmentScope = SegmentScopes.Shared, IsActive = true };
            var catB = new ExpenseCategory { Name = $"CatB-{suffix}", DefaultIncludeInPnl = true, DefaultSegmentScope = SegmentScopes.Shared, IsActive = true };
            db.ExpenseCategories.AddRange(catA, catB);
            await db.SaveChangesAsync();
            catAId = catA.Id;
            catBId = catB.Id;
            cashId = await db.FundAccounts.Where(f => f.AccountType == FundAccountTypes.Cash).Select(f => f.Id).FirstAsync();
        }

        var cashSvc = new CashbookService(fixture.DbFactory, new CreateCashVoucherValidator(), new CashTransferValidator());
        var resA = await cashSvc.CreateExpenseAsync(new CreateCashVoucherRequest(
            cashId, 111_000m, new DateOnly(2023, 6, 5), catAId, true, SegmentScopes.Shared, $"ExpA-{suffix}"));
        var resB = await cashSvc.CreateExpenseAsync(new CreateCashVoucherRequest(
            cashId, 222_000m, new DateOnly(2023, 6, 5), catBId, true, SegmentScopes.Shared, $"ExpB-{suffix}"));
        Assert.True(resA.Success && resB.Success);
        codeA = resA.Data!.Code;
        codeB = resB.Data!.Code;

        var tempKeysDir = Path.Combine(Path.GetTempPath(), "kiot-expcat-keys-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempKeysDir);
        try
        {
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseSetting("ConnectionStrings:DefaultConnection", fixture.ConnectionString);
                    builder.UseSetting("DataProtection:KeysPath", tempKeysDir);
                });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true
            });

            var loginHtml = await (await client.GetAsync("/login")).Content.ReadAsStringAsync();
            var match = Regex.Match(loginHtml, """name="__RequestVerificationToken"[^>]*value="([^"]+)""", RegexOptions.IgnoreCase);
            Assert.True(match.Success);

            var loginResp = await client.PostAsync("/auth/login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = match.Groups[1].Value,
                ["username"] = "admin",
                ["password"] = "123456",
                ["target"] = "/dashboard"
            }));
            Assert.Equal(HttpStatusCode.Redirect, loginResp.StatusCode);

            var csvResp = await client.GetAsync($"/api/v1/cashbook/export?expenseCategoryId={catAId}&from=2023-06-01&to=2023-06-10&format=csv");
            Assert.Equal(HttpStatusCode.OK, csvResp.StatusCode);
            var csvText = Encoding.UTF8.GetString(await csvResp.Content.ReadAsByteArrayAsync());
            Assert.Contains(codeA, csvText);
            Assert.DoesNotContain(codeB, csvText);
        }
        finally
        {
            if (Directory.Exists(tempKeysDir))
                Directory.Delete(tempKeysDir, recursive: true);
        }
    }

    [Fact]
    public async Task ReportService_PnlWithNegativeSegmentRevenue_ClampsShareBetweenZeroAndOneHundred()
    {
        var fromDate = new DateOnly(2022, 4, 1);
        var toDate = new DateOnly(2022, 4, 30);
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var gRetail = await db.CustomerGroups.FirstAsync(g => g.Code == "RETAIL");
            var gBulk = await db.CustomerGroups.FirstAsync(g => g.Code == "WHOLESALE_BULK");
            var custRetail = await db.Customers.FirstAsync(c => c.Code == "KH-LE");
            var cash = await db.FundAccounts.FirstAsync(f => f.AccountType == FundAccountTypes.Cash);
            var expCat = await db.ExpenseCategories.FirstAsync(e => e.IsActive);

            var custWholesale = new Customer
            {
                Code = $"KH-NEG-{suffix}",
                Name = $"Wholesale NegShare {suffix}",
                GroupId = gBulk.Id,
                DefaultPaymentDays = 15,
                IsActive = true
            };
            var prod = new Product
            {
                Sku = $"SP-NEG-{suffix}",
                Name = $"Product NegShare {suffix}",
                BaseUomName = "Cái",
                AvgCostPrice = 50_000m,
                IsActive = true
            };
            db.Customers.Add(custWholesale);
            db.Products.Add(prod);
            await db.SaveChangesAsync();

            var uom = new ProductUom { ProductId = prod.Id, UomName = "Cái", Factor = 1m, IsBase = true, AllowSale = true, IsDefaultPurchase = true };
            db.ProductUoms.Add(uom);
            await db.SaveChangesAsync();

            // Prior-month retail order (outside April) returned in April -> RetailNetRevenue = -200,000 in April
            var priorRetailOrder = new SalesOrder
            {
                Code = $"DH-NPR-{suffix}",
                CustomerId = custRetail.Id,
                CustomerGroupIdSnapshot = gRetail.Id,
                OrderDate = VietnamClock.ToUtcDateTimestamp(new DateOnly(2022, 3, 25)),
                Status = DocumentStatuses.Completed,
                PaymentStatus = PaymentStatuses.Paid,
                SubtotalAmount = 200_000m,
                OrderTotal = 200_000m,
                PaidAmount = 200_000m,
                RemainingDebt = 0m
            };
            db.SalesOrders.Add(priorRetailOrder);
            await db.SaveChangesAsync();

            var priorRetailItem = new SalesOrderItem
            {
                SalesOrderId = priorRetailOrder.Id,
                ProductId = prod.Id,
                UomId = uom.Id,
                UomNameSnapshot = "Cái",
                UomFactor = 1m,
                Qty = 2m,
                BaseQty = 2m,
                UnitPrice = 100_000m,
                CostPriceSnapshot = 50_000m,
                LineTotal = 200_000m
            };
            db.SalesOrderItems.Add(priorRetailItem);

            // April wholesale sale = 1,000,000
            var aprilWholesaleOrder = new SalesOrder
            {
                Code = $"DH-NPW-{suffix}",
                CustomerId = custWholesale.Id,
                CustomerGroupIdSnapshot = gBulk.Id,
                OrderDate = VietnamClock.ToUtcDateTimestamp(new DateOnly(2022, 4, 10)),
                Status = DocumentStatuses.Completed,
                PaymentStatus = PaymentStatuses.Paid,
                SubtotalAmount = 1_000_000m,
                OrderTotal = 1_000_000m,
                PaidAmount = 1_000_000m,
                RemainingDebt = 0m
            };
            db.SalesOrders.Add(aprilWholesaleOrder);
            await db.SaveChangesAsync();

            db.SalesOrderItems.Add(new SalesOrderItem
            {
                SalesOrderId = aprilWholesaleOrder.Id,
                ProductId = prod.Id,
                UomId = uom.Id,
                UomNameSnapshot = "Cái",
                UomFactor = 1m,
                Qty = 10m,
                BaseQty = 10m,
                UnitPrice = 100_000m,
                CostPriceSnapshot = 50_000m,
                LineTotal = 1_000_000m
            });

            // April retail sales return = 200,000
            var retailReturn = new SalesReturn
            {
                Code = $"TH-NP-{suffix}",
                SalesOrderId = priorRetailOrder.Id,
                CustomerId = custRetail.Id,
                ReturnDate = VietnamClock.ToUtcDateTimestamp(new DateOnly(2022, 4, 12)),
                Status = DocumentStatuses.Completed,
                TotalReturnAmount = 200_000m,
                RefundMode = SalesReturnRefundModes.Refund,
                CashRefundAmount = 200_000m
            };
            db.SalesReturns.Add(retailReturn);
            await db.SaveChangesAsync();

            db.SalesReturnItems.Add(new SalesReturnItem
            {
                SalesReturnId = retailReturn.Id,
                SalesOrderItemId = priorRetailItem.Id,
                ProductId = prod.Id,
                UomId = uom.Id,
                UomFactor = 1m,
                Qty = 2m,
                BaseQty = 2m,
                ReturnUnitPrice = 100_000m,
                LineTotal = 200_000m,
                OrigCostSnapshot = 50_000m
            });

            // April shared expense = 400,000
            db.CashTransactions.Add(new CashTransaction
            {
                Code = $"PC-NP-{suffix}",
                FundAccountId = cash.Id,
                TxType = CashTxTypes.Expense,
                Amount = 400_000m,
                BalanceAfter = cash.CurrentBalance,
                TxDate = VietnamClock.ToUtcDateTimestamp(new DateOnly(2022, 4, 15)),
                ExpenseCategoryId = expCat.Id,
                IncludeInPnl = true,
                SegmentScope = SegmentScopes.Shared,
                SourceType = CashSourceTypes.Manual
            });
            await db.SaveChangesAsync();
        }

        var reportSvc = new ReportService(fixture.DbFactory, new AlertService(fixture.DbFactory));
        var pnl = await reportSvc.GetPnlAsync(fromDate, toDate, includeStockAdj: true);

        Assert.Equal(-200_000m, pnl.RetailNetRevenue);
        Assert.Equal(1_000_000m, pnl.WholesaleNetRevenue);
        Assert.Equal(0m, pnl.SharedRetailAllocated);
        Assert.Equal(400_000m, pnl.SharedWholesaleAllocated);
        Assert.Equal(0m, pnl.RetailRevenueSharePct);
        Assert.Equal(100m, pnl.WholesaleRevenueSharePct);
        Assert.Equal(pnl.NetProfitTotal, pnl.RetailNetProfit + pnl.WholesaleNetProfit + pnl.OtherPnlIncome);
    }

    [Fact]
    public async Task BackupEndpoints_ConfigureLargeUploadLimit_And_TarDotSlashAndPaxHeaderSupported()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "kiot-dotslash-test");
        var dumpPath = BackupService.ValidateArchiveEntryPath("./database.dump", tempRoot);
        Assert.Equal(Path.Combine(Path.GetFullPath(tempRoot), "database.dump"), dumpPath);

        var imgPath = BackupService.ValidateArchiveEntryPath("./minio/products/item.webp", tempRoot);
        Assert.Equal(Path.Combine(Path.GetFullPath(tempRoot), "minio", "products", "item.webp"), imgPath);

        // Verify BackupEndpoints configures >= 200MB limits on /api/v1/backup/restore
        var tempKeysDir = Path.Combine(Path.GetTempPath(), "kiot-bkp-keys-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempKeysDir);
        try
        {
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseSetting("ConnectionStrings:DefaultConnection", fixture.ConnectionString);
                    builder.UseSetting("DataProtection:KeysPath", tempKeysDir);
                });

            var endpointDataSource = factory.Services.GetRequiredService<EndpointDataSource>();
            var restoreEndpoint = endpointDataSource.Endpoints
                .OfType<RouteEndpoint>()
                .FirstOrDefault(e => e.RoutePattern.RawText == "/api/v1/backup/restore");
            Assert.NotNull(restoreEndpoint);

            var sizeMeta = restoreEndpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>();
            Assert.NotNull(sizeMeta);
            Assert.True(sizeMeta.MaxRequestBodySize >= BackupService.MaxRestoreFileBytes);

            var formMeta = restoreEndpoint.Metadata.GetMetadata<RequestFormLimitsAttribute>();
            Assert.NotNull(formMeta);
            Assert.True(formMeta.MultipartBodyLengthLimit >= BackupService.MaxRestoreFileBytes);
        }
        finally
        {
            if (Directory.Exists(tempKeysDir))
                Directory.Delete(tempKeysDir, recursive: true);
        }

        // Verify ExtractArchiveSafeAsync skips PAX GlobalExtendedAttributes and extracts ./ entries safely
        var extractDir = Path.Combine(Path.GetTempPath(), "kiot-tar-extract-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(extractDir);
        try
        {
            await using var ms = new MemoryStream();
            await using (var gzip = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
            await using (var tar = new TarWriter(gzip, TarEntryFormat.Pax, leaveOpen: true))
            {
                var paxEntry = new PaxGlobalExtendedAttributesTarEntry(new Dictionary<string, string> { ["comment"] = "test" });
                await tar.WriteEntryAsync(paxEntry);

                var dumpEntry = new PaxTarEntry(TarEntryType.RegularFile, "./database.dump")
                {
                    DataStream = new MemoryStream(Encoding.UTF8.GetBytes("PGDMP_DUMMY"))
                };
                await tar.WriteEntryAsync(dumpEntry);

                var imgEntry = new PaxTarEntry(TarEntryType.RegularFile, "./minio/products/item.webp")
                {
                    DataStream = new MemoryStream([0x52, 0x49, 0x46, 0x46])
                };
                await tar.WriteEntryAsync(imgEntry);
            }
            ms.Position = 0;

            await BackupService.ExtractArchiveSafeAsync(ms, extractDir);
            Assert.True(File.Exists(Path.Combine(extractDir, "database.dump")));
            Assert.True(File.Exists(Path.Combine(extractDir, "minio", "products", "item.webp")));

            // Verify symlinks in archive are still blocked
            await using var symMs = new MemoryStream();
            await using (var gzip = new GZipStream(symMs, CompressionLevel.Fastest, leaveOpen: true))
            await using (var tar = new TarWriter(gzip, TarEntryFormat.Pax, leaveOpen: true))
            {
                var symEntry = new PaxTarEntry(TarEntryType.SymbolicLink, "evil-link")
                {
                    LinkName = "/etc/passwd"
                };
                await tar.WriteEntryAsync(symEntry);
            }
            symMs.Position = 0;

            var ex = await Assert.ThrowsAsync<DomainException>(() => BackupService.ExtractArchiveSafeAsync(symMs, extractDir));
            Assert.Equal(DomainErrorCodes.ValidationError, ex.Code);
        }
        finally
        {
            if (Directory.Exists(extractDir))
                Directory.Delete(extractDir, recursive: true);
        }
    }

    [Fact]
    public async Task Migration005_NormalizeSearchText_IsLocaleIndependent_AndHandlesVietnameseDiacritics()
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        await using var cmd = db.Database.GetDbConnection().CreateCommand();
        if (cmd.Connection!.State != System.Data.ConnectionState.Open)
            await cmd.Connection.OpenAsync();

        cmd.CommandText = "SELECT public.normalize_search_text('ĐẦU NHỚT Á - Castrol ĐẶC BIỆT');";
        var normalized = (await cmd.ExecuteScalarAsync())?.ToString();
        Assert.Equal("dau nhot a - castrol dac biet", normalized);
    }

    [Fact]
    public async Task AuditHardening_GuardsConfirmedCreditClamp_WholesaleToRetailDebt_MultiDefaultPurchase_PurchaseReturnItemId_AndDbMapper()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var invSvc = new InventoryService(
            fixture.DbFactory,
            new SaveProductValidator(),
            new MediaService(new MinioClient(), new ConfigurationBuilder().Build()));
        var debtSvc = new DebtService(
            fixture.DbFactory,
            new SaveCustomerValidator(),
            new CollectCustomerDebtValidator(),
            new SaveSupplierValidator(),
            new PaySupplierDebtValidator());
        var salesSvc = new SalesService(
            fixture.DbFactory,
            new SaveSalesOrderValidator(),
            new QuickCreateCustomerValidator());
        var returnSvc = new ReturnService(
            fixture.DbFactory,
            new CompletePurchaseReturnValidator(),
            new CompleteSalesReturnValidator());

        // 1. Multiple IsDefaultPurchase = true rejected
        var multiDefRes = await invSvc.SaveProductAsync(new SaveProductRequest(
            null,
            $"SP-MD-{suffix}",
            $"MultiDef {suffix}",
            null,
            null,
            "Cái",
            0m,
            null,
            null,
            [
                new ProductUomInput(null, "Cái", 1m, true, null, true, true, []),
                new ProductUomInput(null, "Thùng", 10m, false, null, true, true, [])
            ],
            [],
            []));
        Assert.False(multiDefRes.Success);

        // 2. Create valid product + wholesale customer + supplier + PO, then verify guards
        var validProdRes = await invSvc.SaveProductAsync(new SaveProductRequest(
            null,
            $"SP-AR-{suffix}",
            $"Audit Product {suffix}",
            null,
            "Kệ Z9",
            "Cái",
            0m,
            null,
            null,
            [new ProductUomInput(null, "Cái", 1m, true, null, true, true, [])],
            [],
            []));
        Assert.True(validProdRes.Success, validProdRes.Error?.Message);

        long retailGrpId;
        long wholesaleGrpId;
        long cashId;
        long uomId;
        long supId;
        long poId;
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            retailGrpId = await db.CustomerGroups.Where(g => g.Code == "RETAIL").Select(g => g.Id).FirstAsync();
            wholesaleGrpId = await db.CustomerGroups.Where(g => g.Code == "MECHANIC_GARAGE").Select(g => g.Id).FirstAsync();
            cashId = await db.FundAccounts.Where(f => f.AccountType == FundAccountTypes.Cash).Select(f => f.Id).FirstAsync();
            uomId = await db.ProductUoms.Where(u => u.ProductId == validProdRes.Data && u.IsBase).Select(u => u.Id).FirstAsync();

            var sup = new Supplier { Code = $"NCC-AR-{suffix}", Name = $"NCC Audit {suffix}", DefaultPaymentDays = 15, IsActive = true };
            db.Suppliers.Add(sup);
            await db.SaveChangesAsync();
            supId = sup.Id;
        }

        var purchSvc = new PurchasingService(fixture.DbFactory, new SavePurchaseOrderValidator());
        var poRes = await purchSvc.CompleteAsync(new SavePurchaseOrderRequest(
            null,
            supId,
            VietnamClock.TodayDate(),
            null,
            PurchaseAllocationMethods.ByValue,
            DiscountTypes.Amount,
            0m,
            null,
            [new PurchaseOrderItemInput(validProdRes.Data, uomId, 10m, 50_000m, DiscountTypes.Amount, 0m)],
            [],
            []));
        Assert.True(poRes.Success, poRes.Error?.Message);
        poId = poRes.Data!.Id;

        // 3. PurchaseReturn against PO without PurchaseOrderItemId is rejected
        var badPrRes = await returnSvc.CompletePurchaseReturnAsync(new CompletePurchaseReturnRequest(
            supId,
            poId,
            VietnamClock.TodayDate(),
            PurchaseReturnSettlementModes.OffsetAp,
            null,
            null,
            [new PurchaseReturnItemInput(null, validProdRes.Data, uomId, 1m, 50_000m)]));
        Assert.False(badPrRes.Success);

        // 4. Create wholesale customer with CreditBalance = 40,000 -> confirm order using credit -> shrink CreditBalance to 10,000 -> CompleteExistingOrder clamps CreditUsedAmount!
        var custCreate = await debtSvc.CreateCustomerAsync(new SaveCustomerRequest(
            $"Gara Audit {suffix}", "0908000999", wholesaleGrpId, null, 0m, 5_000_000m, 15));
        Assert.True(custCreate.Success, custCreate.Error?.Message);
        var custId = custCreate.Data!.Id;

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var c = await db.Customers.FirstAsync(x => x.Id == custId);
            c.CreditBalance = 40_000m;
            await db.SaveChangesAsync();
        }

        // Cannot switch wholesale customer with CreditBalance > 0 to RETAIL
        var switchErr = await debtSvc.UpdateCustomerAsync(custId, new SaveCustomerRequest(
            $"Gara Audit {suffix}", "0908000999", retailGrpId, null, 0m, 5_000_000m, 15));
        Assert.False(switchErr.Success);

        var confirmRes = await salesSvc.ConfirmAsync(new SaveSalesOrderRequest(
            null,
            custId,
            VietnamClock.TodayDate().AddDays(10),
            DiscountTypes.Amount,
            0m,
            UseCreditBalance: true,
            IsCreditOverride: false,
            CreditOverrideNote: null,
            Note: null,
            [new SalesOrderItemInput(validProdRes.Data, uomId, 1m, 100_000m, true)],
            []));
        Assert.True(confirmRes.Success, confirmRes.Error?.Message);

        // Simulate credit being reduced concurrently (e.g. used elsewhere) before order completes
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var c = await db.Customers.FirstAsync(x => x.Id == custId);
            c.CreditBalance = 10_000m;
            await db.SaveChangesAsync();
        }

        var completeConfirmedRes = await salesSvc.CompleteExistingOrderAsync(new CompleteExistingOrderRequest(
            confirmRes.Data!.Id,
            VietnamClock.TodayDate().AddDays(10),
            false,
            null,
            [new WalletPaymentInput(cashId, 90_000m)]));
        Assert.True(completeConfirmedRes.Success, completeConfirmedRes.Error?.Message);
        Assert.Equal(0m, completeConfirmedRes.Data!.RemainingDebt);

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var ord = await db.SalesOrders.AsNoTracking().FirstAsync(o => o.Id == confirmRes.Data.Id);
            var custAfter = await db.Customers.AsNoTracking().FirstAsync(c => c.Id == custId);
            Assert.Equal(10_000m, ord.CreditUsedAmount);
            Assert.Equal(0m, custAfter.CreditBalance);

            // 5. Real DbUpdateException duplicate SKU maps cleanly via DbExceptionMapper
            db.Products.Add(new Product
            {
                Sku = $"SP-AR-{suffix}",
                Name = "Duplicate SKU",
                BaseUomName = "Cái",
                IsActive = true
            });
            var dbEx = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            var mapped = DbExceptionMapper.Map(dbEx);
            Assert.Equal(DomainErrorCodes.Conflict, mapped.Code);
            Assert.Contains("Mã hàng", mapped.Message);
        }
    }
}
