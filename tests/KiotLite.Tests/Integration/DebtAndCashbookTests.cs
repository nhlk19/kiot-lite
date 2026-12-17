using KiotLite.Tests.Infrastructure;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;
using KiotLite.Web.Validators;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Tests.Integration;

[Collection(nameof(PostgresCollection))]
public sealed class DebtAndCashbookTests(PostgresTestFixture fixture)
{
    private DebtService CreateDebtService() => new(
        fixture.DbFactory,
        new SaveCustomerValidator(),
        new CollectCustomerDebtValidator(),
        new SaveSupplierValidator(),
        new PaySupplierDebtValidator());

    private CashbookService CreateCashbookService() => new(
        fixture.DbFactory,
        new CreateCashVoucherValidator(),
        new CashTransferValidator());

    private async Task<(Customer Cust, Supplier Sup, Product Prod, ProductUom BaseUom, FundAccount Cash, FundAccount Bank)> SeedPartyFixturesAsync()
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        var grp = await db.CustomerGroups.FirstAsync(g => g.Code == "DEALER_L1");
        var cust = new Customer
        {
            Code = $"KH-P4-{suffix}",
            Name = $"Đại lý Test P4 {suffix}",
            Phone = $"098{suffix[..6]}",
            GroupId = grp.Id,
            CreditLimit = 50_000_000m,
            DefaultPaymentDays = 10,
            CurrentDebt = 0m,
            CreditBalance = 0m,
            IsActive = true
        };
        db.Customers.Add(cust);

        var sup = new Supplier
        {
            Code = $"NCC-P4-{suffix}",
            Name = $"NCC Test P4 {suffix}",
            Phone = "0243888999",
            BankInfo = "ACB 11223344",
            DefaultPaymentDays = 15,
            CurrentDebt = 0m,
            IsActive = true
        };
        db.Suppliers.Add(sup);

        var prod = new Product
        {
            Sku = $"SP-P4-{suffix}",
            Name = $"Sản phẩm Test P4 {suffix}",
            StorageLocation = "Kệ P4",
            BaseUomName = "Cái",
            OnHandQty = 100m,
            ReservedQty = 0m,
            MinStock = 5m,
            AvgCostPrice = 50_000m,
            IsActive = true
        };
        db.Products.Add(prod);
        await db.SaveChangesAsync();

        var uom = new ProductUom { ProductId = prod.Id, UomName = "Cái", Factor = 1m, IsBase = true, AllowSale = true };
        db.ProductUoms.Add(uom);
        await db.SaveChangesAsync();

        var wallets = await db.FundAccounts.Where(w => w.IsActive).OrderBy(w => w.Id).ToListAsync();
        return (cust, sup, prod, uom, wallets.First(w => w.AccountType == FundAccountTypes.Cash), wallets.First(w => w.AccountType == FundAccountTypes.BusinessBank));
    }

    [Fact]
    public async Task CollectCustomerDebt_FifoAndMultiWallet_AllocatesOldestFirstAndLogsNonPnlIncome()
    {
        var (cust, _, _, _, cash, bank) = await SeedPartyFixturesAsync();
        var debtSvc = CreateDebtService();

        var vnToday = VietnamClock.TodayDate();
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var oldOrder = new SalesOrder
            {
                Code = $"DH-OLD-{Guid.NewGuid():N}"[..18],
                CustomerId = cust.Id,
                CustomerGroupIdSnapshot = cust.GroupId,
                OrderDate = VietnamClock.ToUtcDateTimestamp(vnToday.AddDays(-12)),
                DueDate = vnToday.AddDays(-2),
                Status = DocumentStatuses.Completed,
                PaymentStatus = PaymentStatuses.Unpaid,
                SubtotalAmount = 1_000_000m,
                OrderTotal = 1_000_000m,
                PaidAmount = 0m,
                RemainingDebt = 1_000_000m,
                CompletedAt = VietnamClock.UtcNow
            };
            var newOrder = new SalesOrder
            {
                Code = $"DH-NEW-{Guid.NewGuid():N}"[..18],
                CustomerId = cust.Id,
                CustomerGroupIdSnapshot = cust.GroupId,
                OrderDate = VietnamClock.ToUtcDateTimestamp(vnToday.AddDays(-2)),
                DueDate = vnToday.AddDays(8),
                Status = DocumentStatuses.Completed,
                PaymentStatus = PaymentStatuses.Unpaid,
                SubtotalAmount = 2_000_000m,
                OrderTotal = 2_000_000m,
                PaidAmount = 0m,
                RemainingDebt = 2_000_000m,
                CompletedAt = VietnamClock.UtcNow
            };
            db.SalesOrders.AddRange(oldOrder, newOrder);
            await db.Customers.Where(c => c.Id == cust.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.CurrentDebt, 3_000_000m));
            await db.SaveChangesAsync();
        }

        var cashBefore = cash.CurrentBalance;
        var bankBefore = bank.CurrentBalance;

        var res = await debtSvc.CollectCustomerDebtAsync(new CollectCustomerDebtRequest(
            CustomerId: cust.Id,
            Mode: "FIFO",
            Payments:
            [
                new WalletPaymentInput(cash.Id, 600_000m),
                new WalletPaymentInput(bank.Id, 900_000m)
            ],
            Allocations: [],
            Note: "Thu gối đầu 2 ví"));

        Assert.True(res.Success, res.Error?.Message);
        Assert.StartsWith("CN-", res.Data!.Code);
        Assert.Equal(1_500_000m, res.Data.CollectedAmount);
        Assert.Equal(1_500_000m, res.Data.RemainingCustomerDebt);

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var orders = await db.SalesOrders.Where(o => o.CustomerId == cust.Id).OrderBy(o => o.OrderDate).ToListAsync();
            Assert.Equal(0m, orders[0].RemainingDebt);
            Assert.Equal(PaymentStatuses.Paid, orders[0].PaymentStatus);
            Assert.Equal(1_500_000m, orders[1].RemainingDebt);
            Assert.Equal(PaymentStatuses.Partial, orders[1].PaymentStatus);

            var cashAfter = await db.FundAccounts.Where(f => f.Id == cash.Id).Select(f => f.CurrentBalance).FirstAsync();
            var bankAfter = await db.FundAccounts.Where(f => f.Id == bank.Id).Select(f => f.CurrentBalance).FirstAsync();
            Assert.Equal(cashBefore + 600_000m, cashAfter);
            Assert.Equal(bankBefore + 900_000m, bankAfter);

            var txs = await db.CashTransactions.Where(t => t.RefId == res.Data.DebtPaymentId && t.RefType == "DEBT_PAYMENT").ToListAsync();
            Assert.Equal(2, txs.Count);
            Assert.All(txs, tx =>
            {
                Assert.Equal(CashTxTypes.Income, tx.TxType);
                Assert.Equal(CashSourceTypes.AutoDebt, tx.SourceType);
                Assert.False(tx.IncludeInPnl);
            });
        }
    }

    [Fact]
    public async Task CollectCustomerDebt_ManualAllocation_ValidatesSumAndUpdatesTargetOrders()
    {
        var (cust, _, _, _, cash, _) = await SeedPartyFixturesAsync();
        var debtSvc = CreateDebtService();

        SalesOrder ord1, ord2;
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            ord1 = new SalesOrder
            {
                Code = $"DH-M1-{Guid.NewGuid():N}"[..18],
                CustomerId = cust.Id,
                CustomerGroupIdSnapshot = cust.GroupId,
                OrderDate = VietnamClock.ToUtcDateTimestamp(VietnamClock.TodayDate().AddDays(-5)),
                Status = DocumentStatuses.Completed,
                PaymentStatus = PaymentStatuses.Unpaid,
                SubtotalAmount = 1_000_000m,
                OrderTotal = 1_000_000m,
                RemainingDebt = 1_000_000m
            };
            ord2 = new SalesOrder
            {
                Code = $"DH-M2-{Guid.NewGuid():N}"[..18],
                CustomerId = cust.Id,
                CustomerGroupIdSnapshot = cust.GroupId,
                OrderDate = VietnamClock.ToUtcDateTimestamp(VietnamClock.TodayDate()),
                Status = DocumentStatuses.Completed,
                PaymentStatus = PaymentStatuses.Unpaid,
                SubtotalAmount = 800_000m,
                OrderTotal = 800_000m,
                RemainingDebt = 800_000m
            };
            db.SalesOrders.AddRange(ord1, ord2);
            await db.Customers.Where(c => c.Id == cust.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.CurrentDebt, 1_800_000m));
            await db.SaveChangesAsync();
        }

        var badExceed = await debtSvc.CollectCustomerDebtAsync(new CollectCustomerDebtRequest(
            cust.Id, "FIFO", [new WalletPaymentInput(cash.Id, 2_000_000m)], [], null));
        Assert.False(badExceed.Success);
        Assert.Equal(DomainErrorCodes.ValidationError, badExceed.Error!.Code);

        var ok = await debtSvc.CollectCustomerDebtAsync(new CollectCustomerDebtRequest(
            CustomerId: cust.Id,
            Mode: "MANUAL",
            Payments: [new WalletPaymentInput(cash.Id, 800_000m)],
            Allocations: [new ManualOrderAllocationInput(ord2.Id, 800_000m)],
            Note: "Chỉ gạch đơn mới"));

        Assert.True(ok.Success, ok.Error?.Message);

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var refreshed1 = await db.SalesOrders.FirstAsync(o => o.Id == ord1.Id);
            var refreshed2 = await db.SalesOrders.FirstAsync(o => o.Id == ord2.Id);
            Assert.Equal(1_000_000m, refreshed1.RemainingDebt);
            Assert.Equal(0m, refreshed2.RemainingDebt);
            Assert.Equal(PaymentStatuses.Paid, refreshed2.PaymentStatus);
        }
    }

    [Fact]
    public async Task PaySupplierDebt_MultiInstallmentMultiWallet_ReducesApAndLogsNonPnlExpense()
    {
        var (_, sup, _, _, cash, bank) = await SeedPartyFixturesAsync();
        var debtSvc = CreateDebtService();

        PurchaseOrder po;
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            po = new PurchaseOrder
            {
                Code = $"PN-P4-{Guid.NewGuid():N}"[..18],
                SupplierId = sup.Id,
                OrderDate = VietnamClock.UtcNow.AddDays(-10),
                DueDate = VietnamClock.TodayDate().AddDays(1),
                Status = DocumentStatuses.Completed,
                PaymentStatus = PaymentStatuses.Unpaid,
                TotalPayable = 5_000_000m,
                PaidAmount = 0m,
                RemainingDebt = 5_000_000m,
                CompletedAt = VietnamClock.UtcNow.AddDays(-10)
            };
            db.PurchaseOrders.Add(po);
            await db.Suppliers.Where(s => s.Id == sup.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.CurrentDebt, 5_000_000m));
            await db.SaveChangesAsync();
        }

        var cashStart = cash.CurrentBalance;
        var bankStart = bank.CurrentBalance;

        var payRes = await debtSvc.PaySupplierDebtAsync(new PaySupplierDebtRequest(
            SupplierId: sup.Id,
            Allocations: [new ManualPurchaseAllocationInput(po.Id, 3_200_000m)],
            Payments:
            [
                new WalletPaymentInput(cash.Id, 1_200_000m),
                new WalletPaymentInput(bank.Id, 2_000_000m)
            ],
            Note: "Trả đợt 1 NCC"));

        Assert.True(payRes.Success, payRes.Error?.Message);
        Assert.Equal(3_200_000m, payRes.Data!.PaidAmount);
        Assert.Equal(1_800_000m, payRes.Data.RemainingSupplierDebt);

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var refreshedPo = await db.PurchaseOrders.FirstAsync(p => p.Id == po.Id);
            Assert.Equal(3_200_000m, refreshedPo.PaidAmount);
            Assert.Equal(1_800_000m, refreshedPo.RemainingDebt);
            Assert.Equal(PaymentStatuses.Partial, refreshedPo.PaymentStatus);

            var cashEnd = await db.FundAccounts.Where(f => f.Id == cash.Id).Select(f => f.CurrentBalance).FirstAsync();
            var bankEnd = await db.FundAccounts.Where(f => f.Id == bank.Id).Select(f => f.CurrentBalance).FirstAsync();
            Assert.Equal(cashStart - 1_200_000m, cashEnd);
            Assert.Equal(bankStart - 2_000_000m, bankEnd);

            var txs = await db.CashTransactions.Where(t => t.RefId == payRes.Data.DebtPaymentId && t.RefType == "DEBT_PAYMENT").ToListAsync();
            Assert.Equal(2, txs.Count);
            Assert.All(txs, tx =>
            {
                Assert.Equal(CashTxTypes.Expense, tx.TxType);
                Assert.False(tx.IncludeInPnl);
            });
        }
    }

    [Fact]
    public async Task Cashbook_TransferAndReverseManualVoucher_EnforceImmutabilityAndBalanceIntegrity()
    {
        var (_, _, _, _, cash, bank) = await SeedPartyFixturesAsync();
        var cbSvc = CreateCashbookService();

        var cashStart = cash.CurrentBalance;
        var bankStart = bank.CurrentBalance;

        var transferRes = await cbSvc.TransferAsync(new CashTransferRequest(
            FromAccountId: cash.Id,
            ToAccountId: bank.Id,
            Amount: 750_000m,
            TxDate: VietnamClock.TodayDate(),
            Note: "Nộp tiền quầy vào BIDV"));

        Assert.True(transferRes.Success, transferRes.Error?.Message);
        Assert.Equal(cashStart - 750_000m, transferRes.Data!.FromNewBalance);
        Assert.Equal(bankStart + 750_000m, transferRes.Data.ToNewBalance);

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var txOut = await db.CashTransactions.FirstAsync(t => t.Id == transferRes.Data.OutTxId);
            var txIn = await db.CashTransactions.FirstAsync(t => t.Id == transferRes.Data.InTxId);
            Assert.Equal(txIn.Id, txOut.PairTxId);
            Assert.Equal(txOut.Id, txIn.PairTxId);
            Assert.False(txOut.IncludeInPnl);
            Assert.False(txIn.IncludeInPnl);

            // Cannot reverse transfer
            var revTransfer = await cbSvc.ReverseTransactionAsync(txOut.Id);
            Assert.False(revTransfer.Success);
            Assert.Equal(DomainErrorCodes.ImmutableDocument, revTransfer.Error!.Code);
        }

        // Create manual expense & reverse it
        long expCatId;
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            expCatId = await db.ExpenseCategories.Select(e => e.Id).FirstAsync();
        }

        var expRes = await cbSvc.CreateExpenseAsync(new CreateCashVoucherRequest(
            FundAccountId: cash.Id,
            Amount: 250_000m,
            TxDate: VietnamClock.TodayDate(),
            ExpenseCategoryId: expCatId,
            IncludeInPnl: true,
            SegmentScope: SegmentScopes.Retail,
            Note: "Chi thử nghiệm"));

        Assert.True(expRes.Success, expRes.Error?.Message);
        Assert.Equal(cashStart - 1_000_000m, expRes.Data!.NewWalletBalance);

        var revRes = await cbSvc.ReverseTransactionAsync(expRes.Data.TransactionId, "Nhập nhầm số tiền");
        Assert.True(revRes.Success, revRes.Error?.Message);
        Assert.Equal(cashStart - 750_000m, revRes.Data!.NewWalletBalance);

        // Cannot reverse twice
        var secondRev = await cbSvc.ReverseTransactionAsync(expRes.Data.TransactionId);
        Assert.False(secondRev.Success);
        Assert.Equal(DomainErrorCodes.ImmutableDocument, secondRev.Error!.Code);
    }

    [Fact]
    public async Task AlertService_ReturnsLiveLowStockOverdueArAndDueSoonApAlerts()
    {
        var (cust, sup, prod, _, _, _) = await SeedPartyFixturesAsync();
        var vnToday = VietnamClock.TodayDate();

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            // Force product below MinStock (MinStock = 5, set OnHand = 3)
            await db.Products.Where(p => p.Id == prod.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.OnHandQty, 3m));

            // Overdue SO
            db.SalesOrders.Add(new SalesOrder
            {
                Code = $"DH-ALR-{Guid.NewGuid():N}"[..18],
                CustomerId = cust.Id,
                CustomerGroupIdSnapshot = cust.GroupId,
                OrderDate = VietnamClock.UtcNow.AddDays(-15),
                DueDate = vnToday.AddDays(-4),
                Status = DocumentStatuses.Completed,
                PaymentStatus = PaymentStatuses.Unpaid,
                SubtotalAmount = 500_000m,
                OrderTotal = 500_000m,
                RemainingDebt = 500_000m
            });

            // Due-soon PO
            db.PurchaseOrders.Add(new PurchaseOrder
            {
                Code = $"PN-ALR-{Guid.NewGuid():N}"[..18],
                SupplierId = sup.Id,
                OrderDate = VietnamClock.UtcNow.AddDays(-5),
                DueDate = vnToday.AddDays(1),
                Status = DocumentStatuses.Completed,
                PaymentStatus = PaymentStatuses.Unpaid,
                TotalPayable = 1_200_000m,
                RemainingDebt = 1_200_000m
            });

            await db.Customers.Where(c => c.Id == cust.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.CurrentDebt, 500_000m));
            await db.Suppliers.Where(s => s.Id == sup.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.CurrentDebt, 1_200_000m));
            await db.SaveChangesAsync();
        }

        var alertSvc = new AlertService(fixture.DbFactory);
        var alerts = await alertSvc.GetAlertsAsync();

        Assert.Contains(alerts.StockAlerts, a => a.ProductId == prod.Id && a.AlertKind == "LOW");
        Assert.Contains(alerts.OverdueArAlerts, a => a.CustomerId == cust.Id && a.MaxOverdueDays >= 4);
        Assert.Contains(alerts.DueApAlerts, a => a.SupplierId == sup.Id && !a.IsOverdue);
        Assert.True(alerts.TotalCount >= 3);
    }
}
