using KiotLite.Tests.Infrastructure;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;
using KiotLite.Web.Validators;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Tests.Integration;

[Collection(nameof(PostgresCollection))]
public sealed class SalesReturnTests(PostgresTestFixture fixture)
{
    private async Task<(Customer Wholesale, Product Prod, ProductUom BaseUom, FundAccount Cash)> SeedOrderFixtureAsync(
        decimal onHand = 20m,
        decimal avgCost = 60000m,
        decimal groupPrice = 100000m)
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        var retailGroup = await db.CustomerGroups.FirstAsync(g => g.Code == "RETAIL");
        var wholesaleGroup = await db.CustomerGroups.FirstAsync(g => g.Code == "DEALER_L1");

        var customer = new Customer
        {
            Code = $"KH-RET-{suffix}",
            Name = $"Đại lý Tuấn Anh {suffix}",
            Phone = $"098{suffix[..6]}",
            GroupId = wholesaleGroup.Id,
            CreditLimit = 10000000m,
            DefaultPaymentDays = 15,
            IsActive = true
        };
        db.Customers.Add(customer);

        var prod = new Product
        {
            Sku = $"SP-SR-{suffix}",
            Name = $"Má Phanh Trước {suffix}",
            StorageLocation = "Kệ B2",
            BaseUomName = "Bộ",
            OnHandQty = onHand,
            AvgCostPrice = avgCost,
            IsActive = true
        };
        db.Products.Add(prod);
        await db.SaveChangesAsync();

        var baseUom = new ProductUom { ProductId = prod.Id, UomName = "Bộ", Factor = 1m, IsBase = true, AllowSale = true };
        db.ProductUoms.Add(baseUom);
        await db.SaveChangesAsync();

        db.ProductGroupPrices.AddRange(
            new ProductGroupPrice { ProductId = prod.Id, UomId = baseUom.Id, CustomerGroupId = retailGroup.Id, Price = groupPrice + 10000m },
            new ProductGroupPrice { ProductId = prod.Id, UomId = baseUom.Id, CustomerGroupId = wholesaleGroup.Id, Price = groupPrice });
        await db.SaveChangesAsync();

        var cash = await db.FundAccounts.Where(f => f.IsActive && f.AccountType == FundAccountTypes.Cash).FirstAsync();
        return (customer, prod, baseUom, cash);
    }

    private SalesService CreateSalesService() => new(
        fixture.DbFactory,
        new SaveSalesOrderValidator(),
        new QuickCreateCustomerValidator());

    private ReturnService CreateReturnService() => new(
        fixture.DbFactory,
        new CompletePurchaseReturnValidator(),
        new CompleteSalesReturnValidator());

    [Fact]
    public async Task SalesReturn_OffsetAr_CutsOrigOrderThenFifo_AndReimportsStockWithOrigCost()
    {
        var (customer, prod, uom, _) = await SeedOrderFixtureAsync(onHand: 20m, avgCost: 60000m, groupPrice: 100000m);
        var salesSvc = CreateSalesService();
        var retSvc = CreateReturnService();

        // Order 1 (older): 2 Bộ = 200,000đ debt
        var ord1 = await salesSvc.CompleteAsync(new SaveSalesOrderRequest(
            null, customer.Id, null, DiscountTypes.Amount, 0m, false, false, null, null,
            [new(prod.Id, uom.Id, 2m, 0m, false)], []));
        Assert.True(ord1.Success, ord1.Error?.Message);

        // Order 2 (newer): 3 Bộ = 300,000đ, paid 200k -> remainingDebt = 100,000đ (total customer debt = 300k)
        var ord2 = await salesSvc.CompleteAsync(new SaveSalesOrderRequest(
            null, customer.Id, null, DiscountTypes.Amount, 0m, false, false, null, null,
            [new(prod.Id, uom.Id, 3m, 0m, false)],
            [new(1, 200000m)]));
        Assert.True(ord2.Success, ord2.Error?.Message);

        // Return 2 Bộ from Order 2 (200,000đ) with OFFSET_AR:
        // Should cut 100,000đ from Order 2 (paid off), then 100,000đ FIFO from Order 1 (remaining 100k)!
        var returnables = await retSvc.GetReturnableSalesOrderItemsAsync(ord2.Data!.Id);
        var itemDto = Assert.Single(returnables);
        Assert.Equal(3m, itemDto.RemainingReturnableBaseQty);

        var retRes = await retSvc.CompleteSalesReturnAsync(new CompleteSalesReturnRequest(
            ord2.Data.Id,
            SalesReturnRefundModes.OffsetAr,
            "Khách trả lại 2 bộ dư",
            [new(itemDto.SalesOrderItemId, uom.Id, 2m, itemDto.SuggestedReturnUnitPrice)],
            []));

        Assert.True(retRes.Success, retRes.Error?.Message);
        Assert.StartsWith("TH-", retRes.Data!.Code);
        Assert.Equal(200000m, retRes.Data.TotalReturnAmount);
        Assert.Equal(200000m, retRes.Data.ArOffsetAmount);
        Assert.Equal(0m, retRes.Data.CreditAddedAmount);

        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        var o1Db = await db.SalesOrders.AsNoTracking().FirstAsync(o => o.Id == ord1.Data!.Id);
        var o2Db = await db.SalesOrders.AsNoTracking().FirstAsync(o => o.Id == ord2.Data.Id);
        Assert.Equal(100000m, o1Db.RemainingDebt);
        Assert.Equal(0m, o2Db.RemainingDebt);
        Assert.Equal(PaymentStatuses.Paid, o2Db.PaymentStatus);

        var custDb = await db.Customers.AsNoTracking().FirstAsync(c => c.Id == customer.Id);
        Assert.Equal(100000m, custDb.CurrentDebt);

        var prodDb = await db.Products.AsNoTracking().FirstAsync(p => p.Id == prod.Id);
        Assert.Equal(17m, prodDb.OnHandQty); // 20 - 2 - 3 + 2
        Assert.Equal(60000m, prodDb.AvgCostPrice);
    }

    [Fact]
    public async Task SalesReturn_CustomerCreditAndCashRefund_AndOverReturnBlocked()
    {
        var (customer, prod, uom, cash) = await SeedOrderFixtureAsync(onHand: 10m, avgCost: 50000m, groupPrice: 100000m);
        var salesSvc = CreateSalesService();
        var retSvc = CreateReturnService();
        var cashStart = cash.CurrentBalance;

        var ord = await salesSvc.CompleteAsync(new SaveSalesOrderRequest(
            null, customer.Id, null, DiscountTypes.Amount, 0m, false, false, null, null,
            [new(prod.Id, uom.Id, 4m, 0m, false)],
            [new(cash.Id, 400000m)]));
        Assert.True(ord.Success, ord.Error?.Message);

        var returnables = await retSvc.GetReturnableSalesOrderItemsAsync(ord.Data!.Id);
        var itemDto = Assert.Single(returnables);

        // 1. Return 1 Bộ -> CUSTOMER_CREDIT (100,000đ)
        var creditRes = await retSvc.CompleteSalesReturnAsync(new CompleteSalesReturnRequest(
            ord.Data.Id,
            SalesReturnRefundModes.CustomerCredit,
            null,
            [new(itemDto.SalesOrderItemId, uom.Id, 1m, 100000m)],
            []));
        Assert.True(creditRes.Success, creditRes.Error?.Message);
        Assert.Equal(100000m, creditRes.Data!.CreditAddedAmount);

        // 2. Return 2 Bộ -> REFUND from cash wallet (200,000đ)
        var refundRes = await retSvc.CompleteSalesReturnAsync(new CompleteSalesReturnRequest(
            ord.Data.Id,
            SalesReturnRefundModes.Refund,
            null,
            [new(itemDto.SalesOrderItemId, uom.Id, 2m, 100000m)],
            [new(cash.Id, 200000m)]));
        Assert.True(refundRes.Success, refundRes.Error?.Message);
        Assert.Equal(200000m, refundRes.Data!.CashRefundAmount);

        // 3. Trying to return 2 more Bộ (only 1 remaining) must fail
        var overRet = await retSvc.CompleteSalesReturnAsync(new CompleteSalesReturnRequest(
            ord.Data.Id,
            SalesReturnRefundModes.CustomerCredit,
            null,
            [new(itemDto.SalesOrderItemId, uom.Id, 2m, 100000m)],
            []));
        Assert.False(overRet.Success);
        Assert.Equal(DomainErrorCodes.ValidationError, overRet.Error!.Code);

        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        var custDb = await db.Customers.AsNoTracking().FirstAsync(c => c.Id == customer.Id);
        Assert.Equal(100000m, custDb.CreditBalance);

        var cashDb = await db.FundAccounts.AsNoTracking().FirstAsync(f => f.Id == cash.Id);
        Assert.Equal(cashStart + 400000m - 200000m, cashDb.CurrentBalance);

        var retTx = await db.CashTransactions.AsNoTracking()
            .FirstAsync(t => t.RefType == "SALES_RETURN" && t.RefId == refundRes.Data.Id);
        Assert.False(retTx.IncludeInPnl);
        Assert.Equal(CashTxTypes.Expense, retTx.TxType);
    }

    [Fact]
    public async Task SalesReturn_WithOrderDiscountAndExcessOffsetAr_AllocatesOrderDiscountAndSplitsToCreditBalance()
    {
        var (customer, prod, uom, _) = await SeedOrderFixtureAsync(onHand: 15m, avgCost: 60000m, groupPrice: 100000m);
        var salesSvc = CreateSalesService();
        var retSvc = CreateReturnService();

        // Order: 4 Bộ @ 100,000 = 400,000; order discount = 40,000 -> OrderTotal = 360,000; Paid = 260,000 -> Debt = 100,000
        long cashId;
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            cashId = await db.FundAccounts.Where(f => f.IsActive && f.AccountType == FundAccountTypes.Cash).Select(f => f.Id).FirstAsync();
        }

        var ord = await salesSvc.CompleteAsync(new SaveSalesOrderRequest(
            null, customer.Id, null, DiscountTypes.Amount, 40000m, false, false, null, null,
            [new(prod.Id, uom.Id, 4m, 0m, false)],
            [new(cashId, 260000m)]));
        Assert.True(ord.Success, ord.Error?.Message);
        Assert.Equal(360000m, ord.Data!.OrderTotal);
        Assert.Equal(100000m, ord.Data.RemainingDebt);

        // Suggested return unit price must reflect net price after order discount: 360,000 / 4 = 90,000đ/Bộ
        var returnables = await retSvc.GetReturnableSalesOrderItemsAsync(ord.Data.Id);
        var itemDto = Assert.Single(returnables);
        Assert.Equal(90000m, itemDto.SuggestedReturnUnitPrice);
        Assert.Equal(90000m, itemDto.SuggestedBaseUnitPrice);

        // Return 2 Bộ (= 180,000đ) with OFFSET_AR -> 100,000đ clears debt, 80,000đ goes to CreditBalance
        var retRes = await retSvc.CompleteSalesReturnAsync(new CompleteSalesReturnRequest(
            ord.Data.Id,
            SalesReturnRefundModes.OffsetAr,
            null,
            [new(itemDto.SalesOrderItemId, uom.Id, 2m, itemDto.SuggestedReturnUnitPrice)],
            []));
        Assert.True(retRes.Success, retRes.Error?.Message);
        Assert.Equal(180000m, retRes.Data!.TotalReturnAmount);
        Assert.Equal(100000m, retRes.Data.ArOffsetAmount);
        Assert.Equal(80000m, retRes.Data.CreditAddedAmount);
        Assert.Equal(0m, retRes.Data.CashRefundAmount);

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var custDb = await db.Customers.AsNoTracking().FirstAsync(c => c.Id == customer.Id);
            Assert.Equal(0m, custDb.CurrentDebt);
            Assert.Equal(80000m, custDb.CreditBalance);
        }
    }
}
