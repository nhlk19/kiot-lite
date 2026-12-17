using KiotLite.Tests.Infrastructure;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;
using KiotLite.Web.Validators;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Tests.Integration;

[Collection(nameof(PostgresCollection))]
public sealed class StockTakeTransactionTests(PostgresTestFixture fixture)
{
    [Fact]
    public async Task StockTake_Balance_UpdatesInventoryAndWritesLedger_AndProtectsReservedQty()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        long prodUpId, prodUpBoxUomId, prodDownId, prodDownBaseUomId, holdingOrderId;
        var holdingOrderCode = $"DH-TEST-{suffix}";

        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var prodUp = new Product
            {
                Sku = $"STU-{suffix}",
                Name = $"SP Dư {suffix}",
                StorageLocation = $"Kệ {suffix}",
                BaseUomName = "Chai",
                OnHandQty = 10m,
                ReservedQty = 0m,
                AvgCostPrice = 50000m,
                IsActive = true
            };
            var prodDown = new Product
            {
                Sku = $"STD-{suffix}",
                Name = $"SP Thiếu {suffix}",
                StorageLocation = $"Kệ {suffix}",
                BaseUomName = "Cái",
                OnHandQty = 20m,
                ReservedQty = 6m,
                AvgCostPrice = 30000m,
                IsActive = true
            };
            db.Products.AddRange(prodUp, prodDown);
            await db.SaveChangesAsync();

            var uUpBase = new ProductUom { ProductId = prodUp.Id, UomName = "Chai", Factor = 1m, IsBase = true };
            var uUpBox = new ProductUom { ProductId = prodUp.Id, UomName = "Thùng", Factor = 12m, IsBase = false };
            var uDownBase = new ProductUom { ProductId = prodDown.Id, UomName = "Cái", Factor = 1m, IsBase = true };
            db.ProductUoms.AddRange(uUpBase, uUpBox, uDownBase);
            await db.SaveChangesAsync();

            prodUpId = prodUp.Id;
            prodUpBoxUomId = uUpBox.Id;
            prodDownId = prodDown.Id;
            prodDownBaseUomId = uDownBase.Id;

            var customer = await db.Customers.FirstAsync(c => c.Code == "KH-LE");

            var holdingOrder = new SalesOrder
            {
                Code = holdingOrderCode,
                CustomerId = customer.Id,
                CustomerGroupIdSnapshot = customer.GroupId,
                OrderDate = DateTimeOffset.UtcNow,
                Status = DocumentStatuses.Confirmed,
                PaymentStatus = PaymentStatuses.Unpaid,
                OrderTotal = 180000m,
                RemainingDebt = 180000m
            };
            db.SalesOrders.Add(holdingOrder);
            await db.SaveChangesAsync();
            holdingOrderId = holdingOrder.Id;

            db.SalesOrderItems.Add(new SalesOrderItem
            {
                SalesOrderId = holdingOrder.Id,
                ProductId = prodDown.Id,
                UomId = uDownBase.Id,
                UomNameSnapshot = "Cái",
                UomFactor = 1m,
                Qty = 6m,
                BaseQty = 6m,
                UnitPrice = 30000m,
                LineTotal = 180000m
            });
            await db.SaveChangesAsync();
        }

        var svc = new StockTakeService(fixture.DbFactory, new SaveStockTakeValidator());

        // 1. Attempt Balance where prodDown counted 5 (< reserved 6) -> MUST block with STOCK_BELOW_RESERVED
        var blockedReq = new SaveStockTakeRequest(
            Id: null,
            ScopeType: StockTakeScopeTypes.Location,
            ScopeLocation: $"Kệ {suffix}",
            Note: "Kiểm thử giữ chỗ",
            Items:
            [
                new(prodUpId, prodUpBoxUomId, 1m), // 1 Thùng = 12 Chai (+2 Chai)
                new(prodDownId, prodDownBaseUomId, 5m) // 5 < 6 reserved!
            ]);

        var blockedRes = await svc.BalanceAsync(blockedReq);
        Assert.False(blockedRes.Success);
        Assert.Equal(DomainErrorCodes.StockBelowReserved, blockedRes.Error!.Code);
        Assert.Contains(holdingOrderCode, blockedRes.Error.Message);

        var violations = Assert.IsAssignableFrom<IReadOnlyList<StockReservedViolationDto>>(blockedRes.Error.Details);
        Assert.Single(violations);
        Assert.Equal(prodDownId, violations[0].ProductId);
        Assert.Contains(violations[0].HoldingOrders, h => h.OrderId == holdingOrderId && h.OrderCode == holdingOrderCode);

        // Verify inventory untouched on rollback
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var pUp = await db.Products.AsNoTracking().FirstAsync(p => p.Id == prodUpId);
            var pDown = await db.Products.AsNoTracking().FirstAsync(p => p.Id == prodDownId);
            Assert.Equal(10m, pUp.OnHandQty);
            Assert.Equal(20m, pDown.OnHandQty);
        }

        // 2. Save Draft, then Balance with valid counts:
        // prodUp: 1 Thùng (= 12 Chai, diff = +2 * 50,000 = +100,000đ -> ADJUST_IN)
        // prodDown: 17 Cái (>= 6 reserved, diff = -3 * 30,000 = -90,000đ -> ADJUST_OUT)
        // Net diff_value = +10,000đ, net diff_qty = -1
        var draftReq = new SaveStockTakeRequest(
            Id: null,
            ScopeType: StockTakeScopeTypes.Location,
            ScopeLocation: $"Kệ {suffix}",
            Note: null,
            Items:
            [
                new(prodUpId, prodUpBoxUomId, 1m),
                new(prodDownId, prodDownBaseUomId, 17m)
            ]);
        var draftRes = await svc.SaveDraftAsync(draftReq);
        Assert.True(draftRes.Success, draftRes.Error?.Message);
        Assert.Equal(DocumentStatuses.Draft, draftRes.Data!.Status);

        var balRes = await svc.BalanceAsync(draftReq with { Id = draftRes.Data.Id });
        Assert.True(balRes.Success, balRes.Error?.Message);
        Assert.Equal(DocumentStatuses.Balanced, balRes.Data!.Status);
        Assert.Equal(-1m, balRes.Data.TotalDiffQty);
        Assert.Equal(10000m, balRes.Data.TotalDiffValue);

        // Verify products & ledger
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            var pUp = await db.Products.AsNoTracking().FirstAsync(p => p.Id == prodUpId);
            var pDown = await db.Products.AsNoTracking().FirstAsync(p => p.Id == prodDownId);
            Assert.Equal(12m, pUp.OnHandQty);
            Assert.Equal(17m, pDown.OnHandQty);

            var ledgers = await db.InventoryLedger.AsNoTracking()
                .Where(l => l.RefType == "STOCK_TAKE" && l.RefId == balRes.Data.Id && l.RefCode == balRes.Data.Code)
                .OrderBy(l => l.ProductId)
                .ToListAsync();
            Assert.Equal(2, ledgers.Count);
            Assert.Equal(InventoryChangeTypes.AdjustIn, ledgers[0].ChangeType);
            Assert.Equal(2m, ledgers[0].QtyDelta);
            Assert.Equal(InventoryChangeTypes.AdjustOut, ledgers[1].ChangeType);
            Assert.Equal(-3m, ledgers[1].QtyDelta);
        }

        // 3. Cannot cancel a balanced stock take
        var cancelBalanced = await svc.CancelAsync(balRes.Data.Id);
        Assert.False(cancelBalanced.Success);
        Assert.Equal(DomainErrorCodes.ImmutableDocument, cancelBalanced.Error!.Code);

        // 4. Missing stock take id returns DomainResult.Fail(NotFound) without throwing
        var missingDraft = await svc.SaveDraftAsync(draftReq with { Id = 99999999L });
        Assert.False(missingDraft.Success);
        Assert.Equal(DomainErrorCodes.NotFound, missingDraft.Error!.Code);

        var missingBal = await svc.BalanceAsync(draftReq with { Id = 99999999L });
        Assert.False(missingBal.Success);
        Assert.Equal(DomainErrorCodes.NotFound, missingBal.Error!.Code);

        // Clean up synthetic sales order so remaining tests aren't affected by orphan CONFIRMED order
        await using (var db = await fixture.DbFactory.CreateDbContextAsync())
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM sales_orders WHERE id = {holdingOrderId}");
        }
    }
}
