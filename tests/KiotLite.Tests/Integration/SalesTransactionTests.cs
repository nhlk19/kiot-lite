using KiotLite.Tests.Infrastructure;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;
using KiotLite.Web.Validators;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Tests.Integration;

[Collection(nameof(PostgresCollection))]
public sealed class SalesTransactionTests(PostgresTestFixture fixture)
{
    private async Task<(Customer RetailCust, Customer WholesaleCust, Product ProdA, ProductUom BaseA, ProductUom BoxA, FundAccount Cash, FundAccount Bank)> SeedSalesFixturesAsync(
        decimal initialOnHandA = 30m,
        decimal avgCostA = 80000m,
        decimal retailPriceA = 100000m,
        decimal creditLimit = 500000m,
        decimal initialCreditBalance = 0m)
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        var retailGroup = await db.CustomerGroups.FirstAsync(g => g.Code == "RETAIL");
        var wholesaleGroup = await db.CustomerGroups.FirstAsync(g => g.Code == "MECHANIC_GARAGE");
        var retailCust = await db.Customers.FirstAsync(c => c.Code == "KH-LE");

        var wholesaleCust = new Customer
        {
            Code = $"KH-TEST-{suffix}",
            Name = $"Gara Minh Tiến {suffix}",
            Phone = $"091{suffix[..6]}",
            GroupId = wholesaleGroup.Id,
            CreditLimit = creditLimit,
            DefaultPaymentDays = 15,
            CurrentDebt = 0m,
            CreditBalance = initialCreditBalance,
            IsActive = true
        };
        db.Customers.Add(wholesaleCust);

        var prodA = new Product
        {
            Sku = $"SP-SAL-{suffix}",
            Name = $"Dầu Nhớt Tổng Hợp {suffix}",
            StorageLocation = "Kệ A1",
            BaseUomName = "Chai",
            OnHandQty = initialOnHandA,
            ReservedQty = 0m,
            AvgCostPrice = avgCostA,
            IsActive = true
        };
        db.Products.Add(prodA);
        await db.SaveChangesAsync();

        var baseA = new ProductUom { ProductId = prodA.Id, UomName = "Chai", Factor = 1m, IsBase = true, AllowSale = true };
        var boxA = new ProductUom { ProductId = prodA.Id, UomName = "Thùng", Factor = 12m, IsBase = false, AllowSale = true };
        db.ProductUoms.AddRange(baseA, boxA);
        await db.SaveChangesAsync();

        db.ProductGroupPrices.AddRange(
            new ProductGroupPrice { ProductId = prodA.Id, UomId = baseA.Id, CustomerGroupId = retailGroup.Id, Price = retailPriceA },
            new ProductGroupPrice { ProductId = prodA.Id, UomId = baseA.Id, CustomerGroupId = wholesaleGroup.Id, Price = 90000m },
            new ProductGroupPrice { ProductId = prodA.Id, UomId = boxA.Id, CustomerGroupId = retailGroup.Id, Price = 1140000m },
            new ProductGroupPrice { ProductId = prodA.Id, UomId = boxA.Id, CustomerGroupId = wholesaleGroup.Id, Price = 1020000m });
        await db.SaveChangesAsync();

        var wallets = await db.FundAccounts.Where(f => f.IsActive).OrderBy(f => f.Id).ToListAsync();
        var cash = wallets.First(w => w.AccountType == FundAccountTypes.Cash);
        var bank = wallets.First(w => w.AccountType == FundAccountTypes.BusinessBank);

        return (retailCust, wholesaleCust, prodA, baseA, boxA, cash, bank);
    }

    private SalesService CreateService() => new(
        fixture.DbFactory,
        new SaveSalesOrderValidator(),
        new QuickCreateCustomerValidator());

    [Fact]
    public async Task ConfirmedOrder_ReservesStock_AcceptsDeposit_AndCompletesFromConfirmed()
    {
        var (_, wholesale, prodA, baseA, boxA, cash, bank) = await SeedSalesFixturesAsync(initialOnHandA: 30m);
        var svc = CreateService();

        var cashStart = cash.CurrentBalance;
        var bankStart = bank.CurrentBalance;

        // 1. Confirm 1 Thùng (12 Chai) at wholesale price 1,020,000đ with 200,000đ deposit into Cash
        var confirmRes = await svc.ConfirmAsync(new SaveSalesOrderRequest(
            Id: null,
            CustomerId: wholesale.Id,
            DueDate: null,
            OrderDiscountType: DiscountTypes.Amount,
            OrderDiscountValue: 0m,
            UseCreditBalance: false,
            IsCreditOverride: false,
            CreditOverrideNote: null,
            Note: "Giữ hàng giao chiều",
            Items: [new(prodA.Id, boxA.Id, 1m, 0m, IsManualPrice: false)],
            Payments: [new(cash.Id, 200000m)]));

        //Wait: 1,020,000 - 200,000 = 820,000 > creditLimit 500,000 -> blocked unless overridden or larger limit!
        Assert.False(confirmRes.Success);
        Assert.Equal(DomainErrorCodes.CreditLimitOrOverdue, confirmRes.Error!.Code);

        // Increase deposit to 600,000 so new debt = 420,000 <= 500,000
        var confirmOk = await svc.ConfirmAsync(new SaveSalesOrderRequest(
            Id: null,
            CustomerId: wholesale.Id,
            DueDate: null,
            OrderDiscountType: DiscountTypes.Amount,
            OrderDiscountValue: 0m,
            UseCreditBalance: false,
            IsCreditOverride: false,
            CreditOverrideNote: null,
            Note: "Giữ hàng có cọc",
            Items: [new(prodA.Id, boxA.Id, 1m, 0m, IsManualPrice: false)],
            Payments: [new(cash.Id, 600000m)]));

        Assert.True(confirmOk.Success, confirmOk.Error?.Message);
        Assert.Equal(DocumentStatuses.Confirmed, confirmOk.Data!.Status);
        Assert.Equal(1020000m, confirmOk.Data.OrderTotal);
        Assert.Equal(600000m, confirmOk.Data.PaidAmount);
        Assert.Equal(420000m, confirmOk.Data.RemainingDebt);

        // Verify reserved = 12, on_hand = 30, available = 18
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var p = await db.Products.AsNoTracking().FirstAsync(x => x.Id == prodA.Id);
            Assert.Equal(30m, p.OnHandQty);
            Assert.Equal(12m, p.ReservedQty);

            var cust = await db.Customers.AsNoTracking().FirstAsync(x => x.Id == wholesale.Id);
            Assert.Equal(0m, cust.CurrentDebt); // Debt not posted until COMPLETED
        }

        // 2. Trying to sell 20 Chai (> available 18) must fail with INSUFFICIENT_STOCK
        var overSell = await svc.CompleteAsync(new SaveSalesOrderRequest(
            Id: null,
            CustomerId: wholesale.Id,
            DueDate: null,
            OrderDiscountType: DiscountTypes.Amount,
            OrderDiscountValue: 0m,
            UseCreditBalance: false,
            IsCreditOverride: true,
            CreditOverrideNote: null,
            Note: null,
            Items: [new(prodA.Id, baseA.Id, 20m, 0m, IsManualPrice: false)],
            Payments: [new(bank.Id, 1800000m)]));
        Assert.False(overSell.Success);
        Assert.Equal(DomainErrorCodes.InsufficientStock, overSell.Error!.Code);

        // 3. Add 120,000đ deposit into Bank -> remaining becomes 300,000đ
        var depRes = await svc.AddDepositAsync(new AddOrderDepositRequest(
            confirmOk.Data.Id,
            [new(bank.Id, 120000m)]));
        Assert.True(depRes.Success, depRes.Error?.Message);
        Assert.Equal(720000m, depRes.Data!.PaidAmount);
        Assert.Equal(300000m, depRes.Data.RemainingDebt);

        // 4. Complete existing CONFIRMED order with 100,000đ additional cash -> remaining debt 200,000đ
        var completeRes = await svc.CompleteExistingOrderAsync(new CompleteExistingOrderRequest(
            confirmOk.Data.Id,
            DueDate: null,
            IsCreditOverride: false,
            CreditOverrideNote: null,
            Payments: [new(cash.Id, 100000m, CashTendered: 150000m)]));

        Assert.True(completeRes.Success, completeRes.Error?.Message);
        Assert.Equal(DocumentStatuses.Completed, completeRes.Data!.Status);
        Assert.Equal(PaymentStatuses.Partial, completeRes.Data.PaymentStatus);
        Assert.Equal(820000m, completeRes.Data.PaidAmount);
        Assert.Equal(200000m, completeRes.Data.RemainingDebt);

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var p = await db.Products.AsNoTracking().FirstAsync(x => x.Id == prodA.Id);
            Assert.Equal(18m, p.OnHandQty);
            Assert.Equal(0m, p.ReservedQty);

            var item = await db.SalesOrderItems.AsNoTracking().FirstAsync(i => i.SalesOrderId == confirmOk.Data.Id);
            Assert.Equal(80000m, item.CostPriceSnapshot);

            var ledger = await db.InventoryLedger.AsNoTracking()
                .FirstAsync(l => l.RefType == "SALES_ORDER" && l.RefId == confirmOk.Data.Id);
            Assert.Equal(InventoryChangeTypes.SalesOut, ledger.ChangeType);
            Assert.Equal(-12m, ledger.QtyDelta);

            var cust = await db.Customers.AsNoTracking().FirstAsync(x => x.Id == wholesale.Id);
            Assert.Equal(200000m, cust.CurrentDebt);

            var cWal = await db.FundAccounts.AsNoTracking().FirstAsync(f => f.Id == cash.Id);
            var bWal = await db.FundAccounts.AsNoTracking().FirstAsync(f => f.Id == bank.Id);
            Assert.Equal(cashStart + 700000m, cWal.CurrentBalance);
            Assert.Equal(bankStart + 120000m, bWal.CurrentBalance);

            var cashTxs = await db.CashTransactions.AsNoTracking()
                .Where(t => t.RefType == "SALES_ORDER" && t.RefId == confirmOk.Data.Id)
                .ToListAsync();
            Assert.Equal(3, cashTxs.Count);
            Assert.All(cashTxs, tx => Assert.False(tx.IncludeInPnl));
        }
    }

    [Fact]
    public async Task CreditBalanceUsage_DoesNotReduceOrderTotal_AndCreditOverrideRecordsTrail()
    {
        var (retail, wholesale, prodA, baseA, _, cash, bank) = await SeedSalesFixturesAsync(
            initialOnHandA: 40m,
            creditLimit: 300000m,
            initialCreditBalance: 150000m);
        var svc = CreateService();

        // 1. Retail customer cannot leave remaining debt
        var retailDebt = await svc.CompleteAsync(new SaveSalesOrderRequest(
            Id: null,
            CustomerId: retail.Id,
            DueDate: null,
            OrderDiscountType: DiscountTypes.Amount,
            OrderDiscountValue: 0m,
            UseCreditBalance: false,
            IsCreditOverride: false,
            CreditOverrideNote: null,
            Note: null,
            Items: [new(prodA.Id, baseA.Id, 2m, 0m, IsManualPrice: false)],
            Payments: [new(cash.Id, 100000m)]));
        Assert.False(retailDebt.Success);
        Assert.Equal(DomainErrorCodes.ValidationError, retailDebt.Error!.Code);

        // 2. Wholesale customer uses 150,000đ credit_balance on 6 * 90,000 = 540,000đ order, pays 0 -> debt 390,000 > 300,000 limit
        var blocked = await svc.CompleteAsync(new SaveSalesOrderRequest(
            Id: null,
            CustomerId: wholesale.Id,
            DueDate: null,
            OrderDiscountType: DiscountTypes.Amount,
            OrderDiscountValue: 0m,
            UseCreditBalance: true,
            IsCreditOverride: false,
            CreditOverrideNote: null,
            Note: null,
            Items: [new(prodA.Id, baseA.Id, 6m, 0m, IsManualPrice: false)],
            Payments: []));
        Assert.False(blocked.Success);
        Assert.Equal(DomainErrorCodes.CreditLimitOrOverdue, blocked.Error!.Code);

        // 3. Approve override & pay 50k via bank -> order_total MUST stay 540,000đ (SDD 3.3), credit_used = 150,000, debt = 340,000
        var approved = await svc.CompleteAsync(new SaveSalesOrderRequest(
            Id: null,
            CustomerId: wholesale.Id,
            DueDate: null,
            OrderDiscountType: DiscountTypes.Amount,
            OrderDiscountValue: 0m,
            UseCreditBalance: true,
            IsCreditOverride: true,
            CreditOverrideNote: "Chủ shop duyệt cho lấy tiếp",
            Note: null,
            Items: [new(prodA.Id, baseA.Id, 6m, 0m, IsManualPrice: false)],
            Payments: [new(bank.Id, 50000m)]));
        Assert.True(approved.Success, approved.Error?.Message);
        Assert.Equal(540000m, approved.Data!.OrderTotal);
        Assert.Equal(150000m, approved.Data.CreditUsedAmount);
        Assert.Equal(50000m, approved.Data.PaidAmount);
        Assert.Equal(340000m, approved.Data.RemainingDebt);

        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        var cust = await db.Customers.AsNoTracking().FirstAsync(c => c.Id == wholesale.Id);
        Assert.Equal(0m, cust.CreditBalance);
        Assert.Equal(340000m, cust.CurrentDebt);

        var order = await db.SalesOrders.AsNoTracking().FirstAsync(o => o.Id == approved.Data.Id);
        Assert.True(order.IsCreditOverride);
        Assert.Equal("Chủ shop duyệt cho lấy tiếp", order.CreditOverrideNote);
    }

    [Fact]
    public async Task CancelConfirmedOrder_ReleasesReservedStock_AndRefundsDeposit()
    {
        var (_, wholesale, prodA, baseA, _, cash, _) = await SeedSalesFixturesAsync(initialOnHandA: 20m, creditLimit: 2000000m);
        var svc = CreateService();
        var cashStart = cash.CurrentBalance;

        var confirmRes = await svc.ConfirmAsync(new SaveSalesOrderRequest(
            Id: null,
            CustomerId: wholesale.Id,
            DueDate: null,
            OrderDiscountType: DiscountTypes.Amount,
            OrderDiscountValue: 0m,
            UseCreditBalance: false,
            IsCreditOverride: false,
            CreditOverrideNote: null,
            Note: null,
            Items: [new(prodA.Id, baseA.Id, 5m, 0m, IsManualPrice: false)],
            Payments: [new(cash.Id, 150000m)]));
        Assert.True(confirmRes.Success, confirmRes.Error?.Message);

        var cancelRes = await svc.CancelAsync(new CancelSalesOrderRequest(confirmRes.Data!.Id, cash.Id));
        Assert.True(cancelRes.Success, cancelRes.Error?.Message);
        Assert.Equal(DocumentStatuses.Cancelled, cancelRes.Data!.Status);
        Assert.Equal(0m, cancelRes.Data.PaidAmount);

        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        var prod = await db.Products.AsNoTracking().FirstAsync(p => p.Id == prodA.Id);
        Assert.Equal(20m, prod.OnHandQty);
        Assert.Equal(0m, prod.ReservedQty);

        var cWal = await db.FundAccounts.AsNoTracking().FirstAsync(f => f.Id == cash.Id);
        Assert.Equal(cashStart, cWal.CurrentBalance);

        var refundPay = await db.OrderPayments.AsNoTracking()
            .FirstAsync(p => p.RefType == "SALES_ORDER" && p.RefId == confirmRes.Data.Id && p.PaymentPhase == PaymentPhases.Refund);
        Assert.Equal(150000m, refundPay.Amount);
    }

    [Fact]
    public async Task DraftWithLineDiscountAndCredit_PreservesDiscountsOnConfirm_AndCompletesViaCompleteExisting()
    {
        var (_, wholesale, prodA, baseA, _, cash, _) = await SeedSalesFixturesAsync(
            initialOnHandA: 20m,
            avgCostA: 70000m,
            creditLimit: 5000000m,
            initialCreditBalance: 40000m);
        var svc = CreateService();

        // Save draft: 2 Chai @ 90,000 with 10% line discount -> 180,000 - 18,000 = 162,000; credit used = 40,000 -> debt = 122,000
        var draftRes = await svc.SaveDraftAsync(new SaveSalesOrderRequest(
            Id: null,
            CustomerId: wholesale.Id,
            DueDate: null,
            OrderDiscountType: DiscountTypes.Amount,
            OrderDiscountValue: 0m,
            UseCreditBalance: true,
            IsCreditOverride: false,
            CreditOverrideNote: null,
            Note: "Draft CK dòng",
            Items: [new(prodA.Id, baseA.Id, 2m, 0m, IsManualPrice: false, LineDiscountType: DiscountTypes.Percent, LineDiscountValue: 10m)],
            Payments: []));
        Assert.True(draftRes.Success, draftRes.Error?.Message);
        Assert.Equal(162000m, draftRes.Data!.OrderTotal);
        Assert.Equal(40000m, draftRes.Data.CreditUsedAmount);

        // Load detail (as Orders.razor drawer does) and confirm preserving line discount
        var detail = await svc.GetOrderDetailAsync(draftRes.Data.Id);
        Assert.NotNull(detail);
        Assert.Single(detail!.Items);
        Assert.Equal(DiscountTypes.Percent, detail.Items[0].LineDiscountType);
        Assert.Equal(10m, detail.Items[0].LineDiscountValue);

        var confirmRes = await svc.ConfirmAsync(new SaveSalesOrderRequest(
            Id: detail.Id,
            CustomerId: detail.CustomerId,
            DueDate: detail.DueDate,
            OrderDiscountType: detail.OrderDiscountType,
            OrderDiscountValue: detail.OrderDiscountValue,
            UseCreditBalance: detail.CreditUsedAmount > 0m,
            IsCreditOverride: false,
            CreditOverrideNote: null,
            Note: detail.Note,
            Items: detail.Items.Select(i => new SalesOrderItemInput(
                i.ProductId, i.UomId, i.Qty, i.UnitPrice, i.IsManualPrice, i.LineDiscountType, i.LineDiscountValue)).ToList(),
            Payments: []));
        Assert.True(confirmRes.Success, confirmRes.Error?.Message);
        Assert.Equal(162000m, confirmRes.Data!.OrderTotal);
        Assert.Equal(40000m, confirmRes.Data.CreditUsedAmount);

        // Complete existing CONFIRMED order with 22,000đ cash -> remaining debt = 100,000đ, credit_balance = 0
        var completeRes = await svc.CompleteExistingOrderAsync(new CompleteExistingOrderRequest(
            confirmRes.Data.Id, null, false, null, [new(cash.Id, 22000m)]));
        Assert.True(completeRes.Success, completeRes.Error?.Message);
        Assert.Equal(162000m, completeRes.Data!.OrderTotal);
        Assert.Equal(22000m, completeRes.Data.PaidAmount);
        Assert.Equal(100000m, completeRes.Data.RemainingDebt);

        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        var cust = await db.Customers.AsNoTracking().FirstAsync(c => c.Id == wholesale.Id);
        Assert.Equal(0m, cust.CreditBalance);
        Assert.Equal(100000m, cust.CurrentDebt);

        // Reject inactive explicit refund wallet on CancelAsync
        var inactiveWallet = new FundAccount
        {
            Code = "WAL_INACT_" + Guid.NewGuid().ToString("N")[..5],
            Name = "Ví ngưng",
            AccountType = FundAccountTypes.EWallet,
            IsActive = false
        };
        db.FundAccounts.Add(inactiveWallet);
        await db.SaveChangesAsync();

        var conf2 = await svc.ConfirmAsync(new SaveSalesOrderRequest(
            null, wholesale.Id, null, DiscountTypes.Amount, 0m, false, false, null, null,
            [new(prodA.Id, baseA.Id, 1m, 0m, false)],
            [new(cash.Id, 50000m)]));
        Assert.True(conf2.Success);

        var badCancel = await svc.CancelAsync(new CancelSalesOrderRequest(conf2.Data!.Id, inactiveWallet.Id));
        Assert.False(badCancel.Success);
        Assert.Equal(DomainErrorCodes.ValidationError, badCancel.Error!.Code);

        // Cleanup conf2 so product reserved_qty is clean
        var okCancel = await svc.CancelAsync(new CancelSalesOrderRequest(conf2.Data.Id, cash.Id));
        Assert.True(okCancel.Success);
    }
}
