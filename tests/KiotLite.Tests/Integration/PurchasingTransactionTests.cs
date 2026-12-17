using KiotLite.Tests.Infrastructure;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;
using KiotLite.Web.Validators;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Tests.Integration;

[Collection(nameof(PostgresCollection))]
public sealed class PurchasingTransactionTests(PostgresTestFixture fixture)
{
    private async Task<(Supplier Supplier, Product ProdA, ProductUom BoxA, Product ProdB, ProductUom BaseB, FundAccount CashWallet, FundAccount BankWallet)> SeedFixturesAsync()
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();

        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var supplier = new Supplier
        {
            Code = $"NCC-{suffix}",
            Name = $"NCC Test {suffix}",
            DefaultPaymentDays = 15,
            IsActive = true
        };
        db.Suppliers.Add(supplier);

        var prodA = new Product
        {
            Sku = $"SPA-{suffix}",
            Name = $"Nhớt Test A {suffix}",
            BaseUomName = "Chai",
            IsActive = true
        };
        var prodB = new Product
        {
            Sku = $"SPB-{suffix}",
            Name = $"Lọc Gió Test B {suffix}",
            BaseUomName = "Cái",
            IsActive = true
        };
        db.Products.AddRange(prodA, prodB);
        await db.SaveChangesAsync();

        var baseA = new ProductUom { ProductId = prodA.Id, UomName = "Chai", Factor = 1m, IsBase = true, AllowSale = true };
        var boxA = new ProductUom { ProductId = prodA.Id, UomName = "Thùng", Factor = 12m, IsBase = false, AllowSale = true, IsDefaultPurchase = true };
        var baseB = new ProductUom { ProductId = prodB.Id, UomName = "Cái", Factor = 1m, IsBase = true, AllowSale = true, IsDefaultPurchase = true };
        db.ProductUoms.AddRange(baseA, boxA, baseB);
        await db.SaveChangesAsync();

        var wallets = await db.FundAccounts.Where(f => f.IsActive).OrderBy(f => f.Id).ToListAsync();
        var cash = wallets.First(w => w.AccountType == FundAccountTypes.Cash);
        var bank = wallets.First(w => w.AccountType == FundAccountTypes.BusinessBank);
        return (supplier, prodA, boxA, prodB, baseB, cash, bank);
    }

    [Fact]
    public async Task CompletePurchase_ComputesTwoTierDiscount_CarrierAndSupplierCosts_AndMovingAverage()
    {
        var (supplier, prodA, boxA, prodB, baseB, cash, bank) = await SeedFixturesAsync();
        var svc = new PurchasingService(fixture.DbFactory, new SavePurchaseOrderValidator());

        var cashBefore = cash.CurrentBalance;
        var bankBefore = bank.CurrentBalance;

        // First PO:
        // Row 1: 2 Thùng A (= 24 Chai), 1,200,000đ/Thùng, item CK 100,000đ -> after_item = 2,300,000đ
        // Row 2: 10 Cái B (= 10 Cái), 50,000đ/Cái, item CK 0đ -> after_item = 500,000đ
        // S = 2,800,000đ; order discount = 100,000đ AMOUNT -> alloc row1 = Round(100k*23/28)=82143, row2 = 17857
        // netGoods1 = 2,217,857; netGoods2 = 482,143; netGoodsTotal = 2,700,000
        // Costs: Carrier 200,000 (cash) + Supplier 100,000 -> TotalCost = 300,000
        // Allocate BY_VALUE: cost1 = Round(300k * 2217857 / 2700000) = 246,429; cost2 = 53,571
        // ActualUnitCost1 = Round((2217857 + 246429) / 24, 2) = 102,678.58
        // ActualUnitCost2 = Round((482143 + 53571) / 10, 2) = 53,571.40
        // TotalPayable = 2,700,000 + 100,000 = 2,800,000
        // Multi-wallet pay: 1,000,000 from bank + 500,000 from cash = 1,500,000 -> RemainingDebt = 1,300,000
        var req1 = new SavePurchaseOrderRequest(
            Id: null,
            SupplierId: supplier.Id,
            OrderDate: VietnamClock.TodayDate(),
            DueDate: null,
            AllocationMethod: PurchaseAllocationMethods.ByValue,
            OrderDiscountType: DiscountTypes.Amount,
            OrderDiscountValue: 100000m,
            Note: "PO1 test",
            Items:
            [
                new(prodA.Id, boxA.Id, 2m, 1200000m, DiscountTypes.Amount, 100000m),
                new(prodB.Id, baseB.Id, 10m, 50000m, DiscountTypes.Amount, 0m)
            ],
            Costs:
            [
                new("Cước xe tải", null, 200000m, PurchaseCostPaidTo.Carrier, cash.Id),
                new("Phí bốc xếp NCC", null, 100000m, PurchaseCostPaidTo.Supplier, null)
            ],
            Payments:
            [
                new(bank.Id, 1000000m),
                new(cash.Id, 500000m)
            ]);

        var res1 = await svc.CompleteAsync(req1);
        Assert.True(res1.Success, res1.Error?.Message);
        Assert.StartsWith("PN-", res1.Data!.Code);
        Assert.Equal(2800000m, res1.Data.TotalPayable);
        Assert.Equal(1500000m, res1.Data.PaidAmount);
        Assert.Equal(1300000m, res1.Data.RemainingDebt);

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var pA = await db.Products.AsNoTracking().FirstAsync(p => p.Id == prodA.Id);
            var pB = await db.Products.AsNoTracking().FirstAsync(p => p.Id == prodB.Id);
            Assert.Equal(24m, pA.OnHandQty);
            Assert.Equal(102678.58m, pA.AvgCostPrice);
            Assert.Equal(10m, pB.OnHandQty);
            Assert.Equal(53571.40m, pB.AvgCostPrice);

            var sup = await db.Suppliers.AsNoTracking().FirstAsync(s => s.Id == supplier.Id);
            Assert.Equal(1300000m, sup.CurrentDebt);

            var cashNow = await db.FundAccounts.AsNoTracking().FirstAsync(f => f.Id == cash.Id);
            var bankNow = await db.FundAccounts.AsNoTracking().FirstAsync(f => f.Id == bank.Id);
            Assert.Equal(cashBefore - 200000m - 500000m, cashNow.CurrentBalance);
            Assert.Equal(bankBefore - 1000000m, bankNow.CurrentBalance);

            // Carrier & PO payments must all have include_in_pnl = FALSE (DECISION-06)
            var txs = await db.CashTransactions.AsNoTracking()
                .Where(t => t.RefType == "PURCHASE_ORDER" && t.RefId == res1.Data.Id)
                .ToListAsync();
            Assert.Equal(3, txs.Count);
            Assert.All(txs, t =>
            {
                Assert.False(t.IncludeInPnl);
                Assert.Equal(CashTxTypes.Expense, t.TxType);
                Assert.Equal(CashSourceTypes.AutoPurchase, t.SourceType);
            });

            var ledgers = await db.InventoryLedger.AsNoTracking()
                .Where(l => l.RefType == "PURCHASE_ORDER" && l.RefId == res1.Data.Id)
                .ToListAsync();
            Assert.Equal(2, ledgers.Count);
            Assert.All(ledgers, l => Assert.Equal(InventoryChangeTypes.PurchaseIn, l.ChangeType));
        }

        // Second PO on ProdA (testing Moving Average when on_hand_old > 0 and BY_QUANTITY allocation)
        // ProdA: old_hand = 24, old_avg = 102678.58
        // New: 1 Thùng (12 Chai) at 1,000,000đ -> gross = 1,000,000đ; ProdB: 12 Cái at 60,000đ -> gross = 720,000đ
        // TotalCost = 240,000đ Carrier -> BY_QUANTITY (12 vs 12) => 120,000đ each!
        // ProdA avg_cost_new = Round(((24 * 102678.58) + 1,000,000 + 120,000) / (24 + 12), 2) = 99563.50
        var req2 = new SavePurchaseOrderRequest(
            Id: null,
            SupplierId: supplier.Id,
            OrderDate: VietnamClock.TodayDate(),
            DueDate: null,
            AllocationMethod: PurchaseAllocationMethods.ByQuantity,
            OrderDiscountType: DiscountTypes.Amount,
            OrderDiscountValue: 0m,
            Note: "PO2 moving avg",
            Items:
            [
                new(prodA.Id, boxA.Id, 1m, 1000000m),
                new(prodB.Id, baseB.Id, 12m, 60000m)
            ],
            Costs:
            [
                new("Phí bốc xếp", null, 240000m, PurchaseCostPaidTo.Carrier, cash.Id)
            ],
            Payments: []);

        var res2 = await svc.CompleteAsync(req2);
        Assert.True(res2.Success, res2.Error?.Message);

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var pA = await db.Products.AsNoTracking().FirstAsync(p => p.Id == prodA.Id);
            Assert.Equal(36m, pA.OnHandQty);
            var expectedAvgA = MoneyMath.RoundUnitCost(((24m * 102678.58m) + 1000000m + 120000m) / 36m);
            Assert.Equal(expectedAvgA, pA.AvgCostPrice);
        }
    }

    [Fact]
    public async Task DraftLifecycle_AndPurchaseReturn_OffsetApAndCashRefund_AndStockGuard()
    {
        var (supplier, prodA, boxA, prodB, baseB, cash, _) = await SeedFixturesAsync();
        var poSvc = new PurchasingService(fixture.DbFactory, new SavePurchaseOrderValidator());
        var retSvc = new ReturnService(fixture.DbFactory, new CompletePurchaseReturnValidator());

        // 1. Save Draft -> no stock/debt change -> Delete Draft -> succeeds
        var draftReq = new SavePurchaseOrderRequest(
            null, supplier.Id, VietnamClock.TodayDate(), null,
            PurchaseAllocationMethods.ByValue, DiscountTypes.Amount, 0m, null,
            [new(prodA.Id, boxA.Id, 1m, 1000000m)],
            [],
            []);
        var draftRes = await poSvc.SaveDraftAsync(draftReq);
        Assert.True(draftRes.Success);

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var pA = await db.Products.AsNoTracking().FirstAsync(p => p.Id == prodA.Id);
            Assert.Equal(0m, pA.OnHandQty);
        }

        var delDraft = await poSvc.DeleteDraftAsync(draftRes.Data!.Id);
        Assert.True(delDraft.Success);

        // 2. Complete PO for 1 Thùng (12 Chai) @ 1,200,000đ -> paid 200,000đ -> remainingDebt = 1,000,000đ
        var compRes = await poSvc.CompleteAsync(new SavePurchaseOrderRequest(
            null, supplier.Id, VietnamClock.TodayDate(), null,
            PurchaseAllocationMethods.ByValue, DiscountTypes.Amount, 0m, null,
            [new(prodA.Id, boxA.Id, 1m, 1200000m)],
            [],
            [new(cash.Id, 200000m)]));
        Assert.True(compRes.Success);

        // Deleting completed PO fails with IMMUTABLE_DOCUMENT
        var delComp = await poSvc.DeleteDraftAsync(compRes.Data!.Id);
        Assert.False(delComp.Success);
        Assert.Equal(DomainErrorCodes.ImmutableDocument, delComp.Error!.Code);

        // Simulate 3 Chai reserved -> available = 12 - 3 = 9 Chai
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE products SET reserved_qty = 3 WHERE id = {prodA.Id}");
        }

        // Query returnable PO items
        var returnableItems = await retSvc.GetReturnableItemsForPurchaseOrderAsync(compRes.Data.Id);
        Assert.Single(returnableItems);
        var poItem = returnableItems[0];

        // 3. Purchase return of 10 Chai (exceeds available 9) fails INSUFFICIENT_STOCK
        var baseAId = poItem.Uoms.First(u => u.IsBase).Id;
        var overAvail = await retSvc.CompletePurchaseReturnAsync(new CompletePurchaseReturnRequest(
            supplier.Id,
            compRes.Data.Id,
            VietnamClock.TodayDate(),
            PurchaseReturnSettlementModes.OffsetAp,
            null,
            null,
            [new(poItem.PurchaseOrderItemId, prodA.Id, baseAId, 10m, 100000m)]));
        Assert.False(overAvail.Success);
        Assert.Equal(DomainErrorCodes.InsufficientStock, overAvail.Error!.Code);

        // 4. Valid Purchase return of 4 Chai @ 95,000đ (= 380,000đ vs cost_out = 400,000đ -> variance = -20,000đ), OFFSET_AP
        var ret1 = await retSvc.CompletePurchaseReturnAsync(new CompletePurchaseReturnRequest(
            supplier.Id,
            compRes.Data.Id,
            VietnamClock.TodayDate(),
            PurchaseReturnSettlementModes.OffsetAp,
            null,
            "Trả hàng lỗi",
            [new(poItem.PurchaseOrderItemId, prodA.Id, baseAId, 4m, 95000m)]));
        Assert.True(ret1.Success, ret1.Error?.Message);
        Assert.StartsWith("TN-", ret1.Data!.Code);
        Assert.Equal(380000m, ret1.Data.TotalReturnAmount);
        Assert.Equal(400000m, ret1.Data.TotalCostOut);
        Assert.Equal(-20000m, ret1.Data.ReturnVariance);
        Assert.Equal(380000m, ret1.Data.ApOffsetAmount);
        Assert.Equal(0m, ret1.Data.CashRefundAmount);

        // 5. Second Purchase return of 2 Chai @ 100,000đ (= 200,000đ), CASH_REFUND
        var walletBefore = (await fixture.DbFactory.CreateDbContextAsync()).FundAccounts.AsNoTracking().First(f => f.Id == cash.Id).CurrentBalance;
        var ret2 = await retSvc.CompletePurchaseReturnAsync(new CompletePurchaseReturnRequest(
            supplier.Id,
            compRes.Data.Id,
            VietnamClock.TodayDate(),
            PurchaseReturnSettlementModes.CashRefund,
            cash.Id,
            null,
            [new(poItem.PurchaseOrderItemId, prodA.Id, baseAId, 2m, 100000m)]));
        Assert.True(ret2.Success, ret2.Error?.Message);
        Assert.Equal(0m, ret2.Data!.ApOffsetAmount);
        Assert.Equal(200000m, ret2.Data.CashRefundAmount);

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var pA = await db.Products.AsNoTracking().FirstAsync(p => p.Id == prodA.Id);
            Assert.Equal(6m, pA.OnHandQty); // 12 - 4 - 2
            Assert.Equal(100000m, pA.AvgCostPrice); // Unchanged on purchase return

            var sup = await db.Suppliers.AsNoTracking().FirstAsync(s => s.Id == supplier.Id);
            Assert.Equal(620000m, sup.CurrentDebt); // 1,000,000 - 380,000

            var walletAfter = await db.FundAccounts.AsNoTracking().FirstAsync(f => f.Id == cash.Id);
            Assert.Equal(walletBefore + 200000m, walletAfter.CurrentBalance);

            var cashTx = await db.CashTransactions.AsNoTracking()
                .FirstAsync(t => t.RefType == "PURCHASE_RETURN" && t.RefId == ret2.Data.Id);
            Assert.False(cashTx.IncludeInPnl);
            Assert.Equal(CashTxTypes.Income, cashTx.TxType);
            Assert.Equal(CashSourceTypes.AutoReturn, cashTx.SourceType);
        }
    }

    [Fact]
    public async Task EdgeCases_MissingIdsReturnNotFound_InvalidDraftWalletRejected_AndOffsetApOverflowSplitsRefund()
    {
        var (supplier, prodA, boxA, _, _, cash, _) = await SeedFixturesAsync();
        var poSvc = new PurchasingService(fixture.DbFactory, new SavePurchaseOrderValidator());
        var retSvc = new ReturnService(fixture.DbFactory, new CompletePurchaseReturnValidator());

        // 1. Missing PO id returns DomainResult.Fail(NotFound) without throwing
        var missingPoReq = new SavePurchaseOrderRequest(
            Id: 99999999L, supplier.Id, VietnamClock.TodayDate(), null,
            PurchaseAllocationMethods.ByValue, DiscountTypes.Amount, 0m, null,
            [new(prodA.Id, boxA.Id, 1m, 1000000m)], [], []);
        var missingDraft = await poSvc.SaveDraftAsync(missingPoReq);
        Assert.False(missingDraft.Success);
        Assert.Equal(DomainErrorCodes.NotFound, missingDraft.Error!.Code);

        var missingComplete = await poSvc.CompleteAsync(missingPoReq);
        Assert.False(missingComplete.Success);
        Assert.Equal(DomainErrorCodes.NotFound, missingComplete.Error!.Code);

        // 2. Draft with invalid carrier wallet returns ValidationError cleanly
        var badWalletDraft = await poSvc.SaveDraftAsync(new SavePurchaseOrderRequest(
            Id: null, supplier.Id, VietnamClock.TodayDate(), null,
            PurchaseAllocationMethods.ByValue, DiscountTypes.Amount, 0m, null,
            [new(prodA.Id, boxA.Id, 1m, 1000000m)],
            [new("Cước xe", null, 50000m, PurchaseCostPaidTo.Carrier, 99999999L)],
            []));
        Assert.False(badWalletDraft.Success);
        Assert.Equal(DomainErrorCodes.ValidationError, badWalletDraft.Error!.Code);

        // 3. Complete PO 1 Thùng (12 Chai) = 1,200,000đ, pay 1,000,000đ -> remainingDebt = 200,000đ
        var compRes = await poSvc.CompleteAsync(new SavePurchaseOrderRequest(
            Id: null, supplier.Id, VietnamClock.TodayDate(), null,
            PurchaseAllocationMethods.ByValue, DiscountTypes.Amount, 0m, null,
            [new(prodA.Id, boxA.Id, 1m, 1200000m)],
            [],
            [new(cash.Id, 1000000m)]));
        Assert.True(compRes.Success);

        var poItems = await retSvc.GetReturnableItemsForPurchaseOrderAsync(compRes.Data!.Id);
        var baseAId = poItems[0].Uoms.First(u => u.IsBase).Id;

        // Return 5 Chai @ 100,000đ = 500,000đ with OFFSET_AP (> 200,000đ debt)
        // Without wallet -> fails ValidationError cleanly (no DB partial mutation)
        var noWalletOverflow = await retSvc.CompletePurchaseReturnAsync(new CompletePurchaseReturnRequest(
            supplier.Id, compRes.Data.Id, VietnamClock.TodayDate(),
            PurchaseReturnSettlementModes.OffsetAp, null, null,
            [new(poItems[0].PurchaseOrderItemId, prodA.Id, baseAId, 5m, 100000m)]));
        Assert.False(noWalletOverflow.Success);
        Assert.Equal(DomainErrorCodes.ValidationError, noWalletOverflow.Error!.Code);

        // With wallet -> splits 200,000đ AP offset + 300,000đ Cash refund
        var walletBefore = (await fixture.DbFactory.CreateDbContextAsync()).FundAccounts.AsNoTracking().First(f => f.Id == cash.Id).CurrentBalance;
        var splitOverflow = await retSvc.CompletePurchaseReturnAsync(new CompletePurchaseReturnRequest(
            supplier.Id, compRes.Data.Id, VietnamClock.TodayDate(),
            PurchaseReturnSettlementModes.OffsetAp, cash.Id, null,
            [new(poItems[0].PurchaseOrderItemId, prodA.Id, baseAId, 5m, 100000m)]));
        Assert.True(splitOverflow.Success, splitOverflow.Error?.Message);
        Assert.Equal(200000m, splitOverflow.Data!.ApOffsetAmount);
        Assert.Equal(300000m, splitOverflow.Data.CashRefundAmount);

        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        var supNow = await db.Suppliers.AsNoTracking().FirstAsync(s => s.Id == supplier.Id);
        var walNow = await db.FundAccounts.AsNoTracking().FirstAsync(f => f.Id == cash.Id);
        Assert.Equal(0m, supNow.CurrentDebt);
        Assert.Equal(walletBefore + 300000m, walNow.CurrentBalance);
    }

    [Fact]
    public async Task DuplicateProductLinesInOnePo_MatchesProjectedMovingAverage_AndRejectsZeroBaseQty()
    {
        var (supplier, prodA, boxA, _, _, _, _) = await SeedFixturesAsync();
        var svc = new PurchasingService(fixture.DbFactory, new SavePurchaseOrderValidator());
        var retSvc = new ReturnService(fixture.DbFactory, new CompletePurchaseReturnValidator());

        long baseAId;
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            baseAId = await db.ProductUoms.Where(u => u.ProductId == prodA.Id && u.IsBase).Select(u => u.Id).SingleAsync();
        }

        // Tiny qty * factor = 0.00001 * 1 -> rounds to 0.0000 base_qty -> must fail ValidationError
        var zeroBaseRes = await svc.CompleteAsync(new SavePurchaseOrderRequest(
            Id: null, supplier.Id, VietnamClock.TodayDate(), null,
            PurchaseAllocationMethods.ByValue, DiscountTypes.Amount, 0m, null,
            [new(prodA.Id, baseAId, 0.00001m, 100000m)], [], []));
        Assert.False(zeroBaseRes.Success);
        Assert.Equal(DomainErrorCodes.ValidationError, zeroBaseRes.Error!.Code);

        // Same product on 2 lines (1 Thùng = 12 Chai @ 1,200,000 + 6 Chai @ 90,000)
        // Line 1: 12 Chai, net = 1,200,000 -> actual = 100,000 -> running avg = 100,000 (onHand = 12)
        // Line 2: 6 Chai, net = 540,000 -> actual = 90,000 -> running avg = (12*100,000 + 540,000)/18 = 96,666.67
        var projected = PurchasingService.CalculatePurchaseOrder(
            [
                new(prodA.Id, 0m, 0m, 12m, 1m, 1200000m, DiscountTypes.Amount, 0m),
                new(prodA.Id, 0m, 0m, 1m, 6m, 90000m, DiscountTypes.Amount, 0m)
            ],
            DiscountTypes.Amount, 0m, PurchaseAllocationMethods.ByValue, []);
        Assert.Equal(96666.67m, projected.Lines[1].ProjectedNewAvgCost);

        var poRes = await svc.CompleteAsync(new SavePurchaseOrderRequest(
            Id: null, supplier.Id, VietnamClock.TodayDate(), null,
            PurchaseAllocationMethods.ByValue, DiscountTypes.Amount, 0m, null,
            [
                new(prodA.Id, boxA.Id, 1m, 1200000m),
                new(prodA.Id, baseAId, 6m, 90000m)
            ],
            [], []));
        Assert.True(poRes.Success, poRes.Error?.Message);

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var prod = await db.Products.AsNoTracking().FirstAsync(p => p.Id == prodA.Id);
            Assert.Equal(18m, prod.OnHandQty);
            Assert.Equal(projected.Lines[1].ProjectedNewAvgCost, prod.AvgCostPrice);
        }

        var returnables = await retSvc.GetReturnableItemsForPurchaseOrderAsync(poRes.Data!.Id);
        Assert.Equal(2, returnables.Count);
        Assert.Equal(100000m, returnables[0].SuggestedBaseUnitPrice);
        Assert.Equal(90000m, returnables[1].SuggestedBaseUnitPrice);
    }
}
