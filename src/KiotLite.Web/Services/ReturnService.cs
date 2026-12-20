using FluentValidation;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using Microsoft.EntityFrameworkCore;

using KiotLite.Web.Validators;

namespace KiotLite.Web.Services;

public sealed record ReturnablePurchaseOrderDto(
    long Id,
    string Code,
    DateTimeOffset OrderDate,
    decimal RemainingDebt);

public sealed record ReturnablePurchaseOrderItemDto(
    long PurchaseOrderItemId,
    long ProductId,
    string ProductSku,
    string ProductName,
    long DefaultUomId,
    string BaseUomName,
    decimal OriginalQty,
    decimal OriginalBaseQty,
    decimal AlreadyReturnedBaseQty,
    decimal RemainingReturnableBaseQty,
    decimal CurrentAvailableBaseQty,
    decimal SuggestedReturnUnitPrice,
    decimal SuggestedBaseUnitPrice,
    IReadOnlyList<PurchaseUomOptionDto> Uoms);

public sealed record PurchaseReturnItemInput(
    long? PurchaseOrderItemId,
    long ProductId,
    long UomId,
    decimal Qty,
    decimal ReturnUnitPrice);

public sealed record CompletePurchaseReturnRequest(
    long SupplierId,
    long? PurchaseOrderId,
    DateOnly ReturnDate,
    string SettlementMode,
    long? FundAccountId,
    string? Note,
    IReadOnlyList<PurchaseReturnItemInput> Items);

public sealed record PurchaseReturnResultDto(
    long Id,
    string Code,
    string SupplierName,
    decimal TotalReturnAmount,
    decimal TotalCostOut,
    decimal ReturnVariance,
    decimal ApOffsetAmount,
    decimal CashRefundAmount);

public sealed record ReturnableSalesOrderItemDto(
    long SalesOrderItemId,
    long ProductId,
    string ProductSku,
    string ProductName,
    long DefaultUomId,
    string BaseUomName,
    decimal OriginalQty,
    decimal OriginalBaseQty,
    decimal AlreadyReturnedBaseQty,
    decimal RemainingReturnableBaseQty,
    decimal SuggestedReturnUnitPrice,
    decimal SuggestedBaseUnitPrice,
    IReadOnlyList<PosUomOptionDto> Uoms);

public sealed record SalesReturnItemInput(
    long SalesOrderItemId,
    long UomId,
    decimal Qty,
    decimal ReturnUnitPrice);

public sealed record CompleteSalesReturnRequest(
    long SalesOrderId,
    string RefundMode,
    string? Note,
    IReadOnlyList<SalesReturnItemInput> Items,
    IReadOnlyList<WalletPaymentInput> Payments);

public sealed record SalesReturnResultDto(
    long Id,
    string Code,
    string OrderCode,
    string CustomerName,
    decimal TotalReturnAmount,
    decimal ArOffsetAmount,
    decimal CreditAddedAmount,
    decimal CashRefundAmount);

public sealed class ReturnService(
    IDbContextFactory<AppDbContext> dbFactory,
    IValidator<CompletePurchaseReturnRequest> purchaseReturnValidator,
    IValidator<CompleteSalesReturnRequest>? salesReturnValidator = null)
{
    private readonly IValidator<CompleteSalesReturnRequest> _salesReturnValidator =
        salesReturnValidator ?? new CompleteSalesReturnValidator();
    public async Task<IReadOnlyList<ReturnablePurchaseOrderDto>> GetReturnablePurchaseOrdersAsync(
        long supplierId,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.PurchaseOrders
            .AsNoTracking()
            .Where(po => po.SupplierId == supplierId && po.Status == DocumentStatuses.Completed)
            .OrderByDescending(po => po.RemainingDebt > 0m)
            .ThenByDescending(po => po.OrderDate)
            .ThenByDescending(po => po.Id)
            .Take(50)
            .Select(po => new ReturnablePurchaseOrderDto(po.Id, po.Code, po.OrderDate, po.RemainingDebt))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ReturnablePurchaseOrderItemDto>> GetReturnableItemsForPurchaseOrderAsync(
        long purchaseOrderId,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var items = await db.PurchaseOrderItems
            .AsNoTracking()
            .Where(i => i.PurchaseOrderId == purchaseOrderId)
            .Include(i => i.Product).ThenInclude(p => p.Uoms)
            .OrderBy(i => i.Id)
            .ToListAsync(ct);

        if (items.Count == 0)
            return [];

        var itemIds = items.Select(i => i.Id).ToArray();
        var returnedByPoItem = await db.PurchaseReturnItems
            .AsNoTracking()
            .Where(ri => ri.PurchaseOrderItemId.HasValue
                         && itemIds.Contains(ri.PurchaseOrderItemId.Value)
                         && ri.PurchaseReturn.Status == DocumentStatuses.Completed)
            .GroupBy(ri => ri.PurchaseOrderItemId!.Value)
            .Select(g => new { ItemId = g.Key, BaseQty = g.Sum(x => x.BaseQty) })
            .ToDictionaryAsync(x => x.ItemId, x => x.BaseQty, ct);

        var result = new List<ReturnablePurchaseOrderItemDto>(items.Count);
        foreach (var i in items)
        {
            var prevReturned = returnedByPoItem.GetValueOrDefault(i.Id, 0m);
            var remReturnable = Math.Max(0m, i.BaseQty - prevReturned);
            var availBase = Math.Max(0m, i.Product.OnHandQty - i.Product.ReservedQty);
            var suggestedPrice = MoneyMath.RoundVnd(i.ActualUnitCost * i.UomFactor);

            result.Add(new ReturnablePurchaseOrderItemDto(
                PurchaseOrderItemId: i.Id,
                ProductId: i.ProductId,
                ProductSku: i.Product.Sku,
                ProductName: i.Product.Name,
                DefaultUomId: i.UomId,
                BaseUomName: i.Product.BaseUomName,
                OriginalQty: i.Qty,
                OriginalBaseQty: i.BaseQty,
                AlreadyReturnedBaseQty: prevReturned,
                RemainingReturnableBaseQty: remReturnable,
                CurrentAvailableBaseQty: availBase,
                SuggestedReturnUnitPrice: suggestedPrice,
                SuggestedBaseUnitPrice: i.ActualUnitCost,
                Uoms: i.Product.Uoms
                    .OrderByDescending(u => u.IsBase)
                    .ThenBy(u => u.Factor)
                    .Select(u => new PurchaseUomOptionDto(u.Id, u.UomName, u.Factor, u.IsBase, u.IsDefaultPurchase))
                    .ToList()));
        }

        return result;
    }

    public async Task<DomainResult<PurchaseReturnResultDto>> CompletePurchaseReturnAsync(
        CompletePurchaseReturnRequest req,
        CancellationToken ct = default)
    {
        var vr = await purchaseReturnValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<PurchaseReturnResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var supplier = await db.Suppliers
            .FromSqlInterpolated($"SELECT * FROM suppliers WHERE id = {req.SupplierId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (supplier is null)
            return DomainResult<PurchaseReturnResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy nhà cung cấp.");

        PurchaseOrder? refPo = null;
        Dictionary<long, PurchaseOrderItem> refPoItems = [];
        Dictionary<long, decimal> alreadyReturnedByPoItem = [];
        if (req.PurchaseOrderId.HasValue)
        {
            refPo = await db.PurchaseOrders
                .FromSqlInterpolated($"SELECT * FROM purchase_orders WHERE id = {req.PurchaseOrderId.Value} FOR UPDATE")
                .FirstOrDefaultAsync(ct);

            if (refPo is null || refPo.SupplierId != req.SupplierId || refPo.Status != DocumentStatuses.Completed)
            {
                return DomainResult<PurchaseReturnResultDto>.Fail(
                    DomainErrorCodes.ValidationError,
                    "Phiếu nhập đối chiếu không tồn tại hoặc chưa hoàn thành.");
            }

            var poItemsList = await db.PurchaseOrderItems
                .Where(i => i.PurchaseOrderId == refPo.Id)
                .ToListAsync(ct);
            refPoItems = poItemsList.ToDictionary(i => i.Id);

            var poItemIds = poItemsList.Select(i => i.Id).ToArray();
            if (poItemIds.Length > 0)
            {
                alreadyReturnedByPoItem = await db.PurchaseReturnItems
                    .Where(ri => ri.PurchaseOrderItemId.HasValue
                                 && poItemIds.Contains(ri.PurchaseOrderItemId.Value)
                                 && ri.PurchaseReturn.Status == DocumentStatuses.Completed)
                    .GroupBy(ri => ri.PurchaseOrderItemId!.Value)
                    .Select(g => new { ItemId = g.Key, BaseQty = g.Sum(x => x.BaseQty) })
                    .ToDictionaryAsync(x => x.ItemId, x => x.BaseQty, ct);
            }
        }

        // Lock products ascending (SDD 3.3)
        var productIds = req.Items.Select(i => i.ProductId).Distinct().OrderBy(id => id).ToArray();
        var lockedProducts = await DbTransactionHelpers.LockProductsAscAsync(db, productIds, ct);
        if (lockedProducts.Count != productIds.Length)
            return DomainResult<PurchaseReturnResultDto>.Fail(DomainErrorCodes.NotFound, "Có sản phẩm trong phiếu trả không tồn tại.");

        var uomIds = req.Items.Select(i => i.UomId).Distinct().ToArray();
        var uomsById = await db.ProductUoms.Where(u => uomIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);

        // Pre-validate UOMs, PO line bounds, and total available stock per SKU before mutating
        var requestedBaseByProduct = new Dictionary<long, decimal>();
        var requestedBaseByPoItem = new Dictionary<long, decimal>();
        var computedRows = new List<(PurchaseReturnItemInput Input, ProductUom Uom, decimal BaseQty, decimal LineTotal)>(req.Items.Count);

        foreach (var item in req.Items)
        {
            if (!uomsById.TryGetValue(item.UomId, out var uom) || uom.ProductId != item.ProductId)
                return DomainResult<PurchaseReturnResultDto>.Fail(DomainErrorCodes.ValidationError, "Đơn vị tính không khớp sản phẩm.");

            var qty = MoneyMath.RoundQty(item.Qty);
            var baseQty = MoneyMath.RoundQty(qty * uom.Factor);
            if (qty <= 0m || baseQty <= 0m)
                return DomainResult<PurchaseReturnResultDto>.Fail(DomainErrorCodes.ValidationError, "Số lượng quy đổi trả hàng phải lớn hơn 0.");

            if (refPo is not null && !item.PurchaseOrderItemId.HasValue)
            {
                return DomainResult<PurchaseReturnResultDto>.Fail(
                    DomainErrorCodes.ValidationError,
                    "Khi trả theo phiếu nhập gốc, từng dòng phải chọn đúng dòng hàng trên phiếu nhập.");
            }

            if (item.PurchaseOrderItemId.HasValue)
            {
                if (!refPoItems.TryGetValue(item.PurchaseOrderItemId.Value, out var poItem) || poItem.ProductId != item.ProductId)
                {
                    return DomainResult<PurchaseReturnResultDto>.Fail(
                        DomainErrorCodes.ValidationError,
                        "Dòng hàng trả không khớp với phiếu nhập đối chiếu.");
                }

                var newPoItemReturned = requestedBaseByPoItem.GetValueOrDefault(poItem.Id, 0m) + baseQty;
                var prevReturned = alreadyReturnedByPoItem.GetValueOrDefault(poItem.Id, 0m);
                var maxReturnable = Math.Max(0m, poItem.BaseQty - prevReturned);
                if (newPoItemReturned > maxReturnable)
                {
                    var prod = lockedProducts[item.ProductId];
                    return DomainResult<PurchaseReturnResultDto>.Fail(
                        DomainErrorCodes.ValidationError,
                        $"Số lượng trả của \"{prod.Name}\" ({FormatHelpers.Qty(newPoItemReturned)} {prod.BaseUomName}) vượt phần còn có thể trả trên phiếu nhập ({FormatHelpers.Qty(maxReturnable)} {prod.BaseUomName}).");
                }
                requestedBaseByPoItem[poItem.Id] = newPoItemReturned;
            }

            requestedBaseByProduct[item.ProductId] = requestedBaseByProduct.GetValueOrDefault(item.ProductId, 0m) + baseQty;
            var roundedPrice = MoneyMath.RoundVnd(item.ReturnUnitPrice);
            var lineTotal = MoneyMath.RoundVnd(qty * roundedPrice);
            computedRows.Add((item with { Qty = qty, ReturnUnitPrice = roundedPrice }, uom, baseQty, lineTotal));
        }

        foreach (var (prodId, reqBase) in requestedBaseByProduct)
        {
            var prod = lockedProducts[prodId];
            var available = Math.Max(0m, prod.OnHandQty - prod.ReservedQty);
            if (reqBase > available)
            {
                return DomainResult<PurchaseReturnResultDto>.Fail(
                    DomainErrorCodes.InsufficientStock,
                    $"Không đủ hàng để trả \"{prod.Name}\" (còn bán được {FormatHelpers.Qty(available)} {prod.BaseUomName}, không thể trả {FormatHelpers.Qty(reqBase)} {prod.BaseUomName}).");
            }
        }

        // Lock open POs for OFFSET_AP or wallet for CASH_REFUND / excess refund
        var vnDocDate = req.ReturnDate;
        var returnTimestamp = VietnamClock.ToUtcDateTimestamp(vnDocDate);
        var nowUtc = VietnamClock.UtcNow;
        var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.PurchaseReturn, vnDocDate, ct);

        decimal totalReturnAmount = computedRows.Sum(r => r.LineTotal);
        decimal totalCostOut = 0m;
        foreach (var row in computedRows)
        {
            var prod = lockedProducts[row.Input.ProductId];
            totalCostOut += MoneyMath.RoundVnd(row.BaseQty * prod.AvgCostPrice);
        }
        var returnVariance = totalReturnAmount - totalCostOut;

        decimal apOffsetAmount = 0m;
        decimal cashRefundAmount = 0m;

        try
        {
            var pr = new PurchaseReturn
            {
                Code = code,
                SupplierId = supplier.Id,
                PurchaseOrderId = refPo?.Id,
                ReturnDate = returnTimestamp,
                Status = DocumentStatuses.Completed,
                TotalReturnAmount = totalReturnAmount,
                TotalCostOut = totalCostOut,
                ReturnVariance = returnVariance,
                SettlementMode = req.SettlementMode,
                Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim(),
                CompletedAt = nowUtc
            };
            db.PurchaseReturns.Add(pr);
            await db.SaveChangesAsync(ct);

            if (req.SettlementMode == PurchaseReturnSettlementModes.OffsetAp)
            {
                var openPos = await db.PurchaseOrders
                    .FromSqlInterpolated($"""
                        SELECT * FROM purchase_orders
                        WHERE supplier_id = {supplier.Id}
                          AND status = 'COMPLETED'
                          AND remaining_debt > 0
                        ORDER BY id ASC
                        FOR UPDATE
                        """)
                    .ToListAsync(ct);

                openPos = openPos
                    .OrderByDescending(p => refPo is not null && p.Id == refPo.Id)
                    .ThenBy(p => p.OrderDate)
                    .ThenBy(p => p.CreatedAt)
                    .ThenBy(p => p.Id)
                    .ToList();

                var left = totalReturnAmount;
                foreach (var openPo in openPos)
                {
                    if (left <= 0m) break;
                    var cut = Math.Min(openPo.RemainingDebt, left);
                    openPo.RemainingDebt = MoneyMath.RoundVnd(openPo.RemainingDebt - cut);
                    openPo.PaymentStatus = openPo.RemainingDebt <= 0m
                        ? PaymentStatuses.Paid
                        : openPo.PaidAmount > 0m || openPo.RemainingDebt < openPo.TotalPayable
                            ? PaymentStatuses.Partial
                            : PaymentStatuses.Unpaid;
                    apOffsetAmount += cut;
                    left -= cut;
                }

                supplier.CurrentDebt = Math.Max(0m, MoneyMath.RoundVnd(supplier.CurrentDebt - apOffsetAmount));

                if (left > 0m)
                {
                    if (!req.FundAccountId.HasValue || req.FundAccountId.Value <= 0)
                    {
                        return DomainResult<PurchaseReturnResultDto>.Fail(
                            DomainErrorCodes.ValidationError,
                            $"Giá trị trả hàng vượt nợ Nhà cung cấp hiện tại ({FormatHelpers.Vnd(apOffsetAmount)}). Vui lòng chọn ví nhận phần tiền hoàn dư {FormatHelpers.Vnd(left)} hoặc chọn Thu tiền hoàn về ví.");
                    }

                    var refundRes = await ApplyCashRefundAsync(db, req.FundAccountId.Value, left, supplier.Name, pr, vnDocDate, returnTimestamp, ct);
                    if (!refundRes.Success)
                        return DomainResult<PurchaseReturnResultDto>.Fail(refundRes.Error!.Code, refundRes.Error.Message);
                    cashRefundAmount = refundRes.Data;
                }
            }
            else if (totalReturnAmount > 0m)
            {
                if (!req.FundAccountId.HasValue || req.FundAccountId.Value <= 0)
                    return DomainResult<PurchaseReturnResultDto>.Fail(DomainErrorCodes.ValidationError, "Vui lòng chọn ví nhận tiền hoàn từ Nhà cung cấp.");

                var refundRes = await ApplyCashRefundAsync(db, req.FundAccountId.Value, totalReturnAmount, supplier.Name, pr, vnDocDate, returnTimestamp, ct);
                if (!refundRes.Success)
                    return DomainResult<PurchaseReturnResultDto>.Fail(refundRes.Error!.Code, refundRes.Error.Message);
                cashRefundAmount = refundRes.Data;
            }

            pr.ApOffsetAmount = apOffsetAmount;
            pr.CashRefundAmount = cashRefundAmount;

            // Mutate stock & write PurchaseReturnItems + InventoryLedger (avg_cost_price remains unchanged per FSD 2.5.2)
            foreach (var row in computedRows)
            {
                var prod = lockedProducts[row.Input.ProductId];
                var snapAvgCost = prod.AvgCostPrice;
                prod.OnHandQty = MoneyMath.RoundQty(prod.OnHandQty - row.BaseQty);

                db.PurchaseReturnItems.Add(new PurchaseReturnItem
                {
                    PurchaseReturnId = pr.Id,
                    PurchaseOrderItemId = row.Input.PurchaseOrderItemId,
                    ProductId = prod.Id,
                    UomId = row.Uom.Id,
                    UomFactor = row.Uom.Factor,
                    Qty = row.Input.Qty,
                    BaseQty = row.BaseQty,
                    ReturnUnitPrice = row.Input.ReturnUnitPrice,
                    LineTotal = row.LineTotal,
                    AvgCostSnapshot = snapAvgCost
                });

                db.InventoryLedger.Add(new InventoryLedger
                {
                    ProductId = prod.Id,
                    ChangeType = InventoryChangeTypes.PurchaseReturnOut,
                    QtyDelta = -row.BaseQty,
                    BalanceAfter = prod.OnHandQty,
                    UnitCost = snapAvgCost,
                    RefType = "PURCHASE_RETURN",
                    RefId = pr.Id,
                    RefCode = pr.Code,
                    CreatedAt = pr.ReturnDate
                });
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<PurchaseReturnResultDto>.Ok(
                new PurchaseReturnResultDto(
                    pr.Id,
                    pr.Code,
                    supplier.Name,
                    pr.TotalReturnAmount,
                    pr.TotalCostOut,
                    pr.ReturnVariance,
                    pr.ApOffsetAmount,
                    pr.CashRefundAmount));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<PurchaseReturnResultDto>(ex);
        }
    }

    private static async Task<DomainResult<decimal>> ApplyCashRefundAsync(
        AppDbContext db,
        long fundAccountId,
        decimal amount,
        string supplierName,
        PurchaseReturn pr,
        DateOnly vnDocDate,
        DateTimeOffset txTimestamp,
        CancellationToken ct)
    {
        var wallets = await DbTransactionHelpers.LockFundAccountsAscAsync(db, [fundAccountId], ct);
        if (!wallets.TryGetValue(fundAccountId, out var wallet) || !wallet.IsActive)
            return DomainResult<decimal>.Fail(DomainErrorCodes.ValidationError, "Ví nhận tiền hoàn không tồn tại hoặc đã ngưng sử dụng.");

        var rounded = MoneyMath.RoundVnd(amount);
        wallet.CurrentBalance = MoneyMath.RoundVnd(wallet.CurrentBalance + rounded);
        var txCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashIncome, vnDocDate, ct);

        var cashTx = new CashTransaction
        {
            Code = txCode,
            FundAccountId = wallet.Id,
            TxType = CashTxTypes.Income,
            Amount = rounded,
            BalanceAfter = wallet.CurrentBalance,
            TxDate = txTimestamp,
            IncludeInPnl = false,
            SegmentScope = SegmentScopes.Shared,
            SourceType = CashSourceTypes.AutoReturn,
            RefType = "PURCHASE_RETURN",
            RefId = pr.Id,
            RefCode = pr.Code,
            Note = $"Thu tiền Nhà cung cấp hoàn trả hàng {supplierName} ({pr.Code})"
        };
        db.CashTransactions.Add(cashTx);
        await db.SaveChangesAsync(ct);

        db.OrderPayments.Add(new OrderPayment
        {
            RefType = "PURCHASE_RETURN",
            RefId = pr.Id,
            PaymentPhase = PaymentPhases.Refund,
            FundAccountId = wallet.Id,
            Amount = rounded,
            PaymentDate = txTimestamp,
            CashTransactionId = cashTx.Id
        });

        return DomainResult<decimal>.Ok(rounded);
    }

    public async Task<IReadOnlyList<ReturnableSalesOrderItemDto>> GetReturnableSalesOrderItemsAsync(
        long salesOrderId,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var order = await db.SalesOrders
            .AsNoTracking()
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
                    .ThenInclude(p => p.Uoms)
            .FirstOrDefaultAsync(o => o.Id == salesOrderId, ct);

        if (order is null || order.Items.Count == 0)
            return [];

        var orderedItems = order.Items.OrderBy(i => i.Id).ToList();
        var itemIds = orderedItems.Select(i => i.Id).ToArray();

        var returnedByOrderItem = await db.SalesReturnItems
            .AsNoTracking()
            .Where(ri => itemIds.Contains(ri.SalesOrderItemId) && ri.SalesReturn.Status == DocumentStatuses.Completed)
            .GroupBy(ri => ri.SalesOrderItemId)
            .Select(g => new { ItemId = g.Key, BaseQty = g.Sum(x => x.BaseQty) })
            .ToDictionaryAsync(x => x.ItemId, x => x.BaseQty, ct);

        var allocOrderDisc = MoneyMath.AllocateProportional(
            order.OrderDiscountAmount,
            orderedItems.Select(i => i.LineTotal).ToList());

        var result = new List<ReturnableSalesOrderItemDto>(orderedItems.Count);
        for (var idx = 0; idx < orderedItems.Count; idx++)
        {
            var i = orderedItems[idx];
            var prevReturned = returnedByOrderItem.GetValueOrDefault(i.Id, 0m);
            var remReturnable = Math.Max(0m, i.BaseQty - prevReturned);
            var netItemTotal = Math.Max(0m, i.LineTotal - allocOrderDisc[idx]);
            var suggestedBasePrice = i.BaseQty > 0m ? netItemTotal / i.BaseQty : 0m;
            var suggestedPrice = MoneyMath.RoundVnd(suggestedBasePrice * i.UomFactor);

            var uoms = i.Product.Uoms
                .OrderByDescending(u => u.Id == i.UomId)
                .ThenByDescending(u => u.IsBase)
                .ThenBy(u => u.Factor)
                .Select(u => new PosUomOptionDto(u.Id, u.UomName, u.Factor, u.IsBase, u.Barcode, u.AllowSale))
                .ToList();

            result.Add(new ReturnableSalesOrderItemDto(
                SalesOrderItemId: i.Id,
                ProductId: i.ProductId,
                ProductSku: i.Product.Sku,
                ProductName: i.Product.Name,
                DefaultUomId: i.UomId,
                BaseUomName: i.Product.BaseUomName,
                OriginalQty: i.Qty,
                OriginalBaseQty: i.BaseQty,
                AlreadyReturnedBaseQty: prevReturned,
                RemainingReturnableBaseQty: remReturnable,
                SuggestedReturnUnitPrice: suggestedPrice,
                SuggestedBaseUnitPrice: suggestedBasePrice,
                Uoms: uoms));
        }

        return result;
    }

    public async Task<DomainResult<SalesReturnResultDto>> CompleteSalesReturnAsync(
        CompleteSalesReturnRequest req,
        CancellationToken ct = default)
    {
        var vr = await _salesReturnValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<SalesReturnResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var customerIdRef = await db.SalesOrders
            .AsNoTracking()
            .Where(o => o.Id == req.SalesOrderId)
            .Select(o => (long?)o.CustomerId)
            .FirstOrDefaultAsync(ct);
        if (!customerIdRef.HasValue)
            return DomainResult<SalesReturnResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy đơn bán hàng gốc.");

        // Enforce global lock order: customers -> sales_orders (ORDER BY id ASC) -> products/fund_accounts
        var customer = await db.Customers
            .FromSqlInterpolated($"SELECT * FROM customers WHERE id = {customerIdRef.Value} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (customer is null)
            return DomainResult<SalesReturnResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy khách hàng của đơn.");

        var lockedOrders = await db.SalesOrders
            .FromSqlInterpolated($"""
                SELECT * FROM sales_orders
                WHERE customer_id = {customer.Id}
                  AND (
                    id = {req.SalesOrderId}
                    OR (status = 'COMPLETED' AND remaining_debt > 0)
                  )
                ORDER BY id ASC
                FOR UPDATE
                """)
            .ToListAsync(ct);

        var origOrder = lockedOrders.FirstOrDefault(o => o.Id == req.SalesOrderId);
        if (origOrder is null)
            return DomainResult<SalesReturnResultDto>.Fail(DomainErrorCodes.Conflict, "Thông tin đơn hàng vừa thay đổi. Vui lòng thử lại.");

        if (origOrder.Status != DocumentStatuses.Completed)
        {
            return DomainResult<SalesReturnResultDto>.Fail(
                DomainErrorCodes.ImmutableDocument,
                $"Đơn {origOrder.Code} chưa hoàn thành nên không thể lập phiếu trả hàng.");
        }

        await db.Entry(customer).Reference(c => c.Group).LoadAsync(ct);
        var isRetail = customer.Group.Code == "RETAIL";

        if (req.RefundMode == SalesReturnRefundModes.CustomerCredit && isRetail)
        {
            return DomainResult<SalesReturnResultDto>.Fail(
                DomainErrorCodes.ValidationError,
                "Khách lẻ không giữ tiền cho đơn sau, vui lòng chọn Hoàn tiền mặt / chuyển khoản.");
        }

        var origItems = await db.SalesOrderItems
            .Where(i => i.SalesOrderId == origOrder.Id)
            .ToDictionaryAsync(i => i.Id, ct);

        var origItemIds = origItems.Keys.ToArray();
        var prevReturnedByItem = origItemIds.Length > 0
            ? await db.SalesReturnItems
                .Where(ri => origItemIds.Contains(ri.SalesOrderItemId) && ri.SalesReturn.Status == DocumentStatuses.Completed)
                .GroupBy(ri => ri.SalesOrderItemId)
                .Select(g => new { ItemId = g.Key, BaseQty = g.Sum(x => x.BaseQty) })
                .ToDictionaryAsync(x => x.ItemId, x => x.BaseQty, ct)
            : [];

        var uomIds = req.Items.Select(i => i.UomId).Distinct().ToArray();
        var uomsById = await db.ProductUoms.Where(u => uomIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);

        var requestedBaseByOrderItem = new Dictionary<long, decimal>();
        var computedRows = new List<(SalesReturnItemInput Input, SalesOrderItem OrigItem, ProductUom Uom, decimal BaseQty, decimal LineTotal)>(req.Items.Count);
        decimal totalReturnAmount = 0m;

        foreach (var input in req.Items)
        {
            if (!origItems.TryGetValue(input.SalesOrderItemId, out var origItem))
                return DomainResult<SalesReturnResultDto>.Fail(DomainErrorCodes.ValidationError, "Dòng hàng trả không thuộc đơn bán gốc.");

            if (!uomsById.TryGetValue(input.UomId, out var uom) || uom.ProductId != origItem.ProductId)
                return DomainResult<SalesReturnResultDto>.Fail(DomainErrorCodes.ValidationError, "Đơn vị trả không khớp với sản phẩm.");

            var qty = MoneyMath.RoundQty(input.Qty);
            var baseQty = MoneyMath.RoundQty(qty * uom.Factor);
            if (qty <= 0m || baseQty <= 0m)
                return DomainResult<SalesReturnResultDto>.Fail(DomainErrorCodes.ValidationError, "Số lượng trả phải lớn hơn 0.");

            requestedBaseByOrderItem[origItem.Id] = MoneyMath.RoundQty(
                requestedBaseByOrderItem.GetValueOrDefault(origItem.Id, 0m) + baseQty);

            var prevRet = prevReturnedByItem.GetValueOrDefault(origItem.Id, 0m);
            var maxReturnable = MoneyMath.RoundQty(origItem.BaseQty - prevRet);
            if (requestedBaseByOrderItem[origItem.Id] > maxReturnable)
            {
                return DomainResult<SalesReturnResultDto>.Fail(
                    DomainErrorCodes.ValidationError,
                    $"Số lượng trả vượt quá số còn lại có thể trả trên đơn cũ (tối đa {FormatHelpers.Qty(maxReturnable)} đơn vị nhỏ nhất).");
            }

            var unitPrice = MoneyMath.RoundVnd(input.ReturnUnitPrice);
            var lineTotal = MoneyMath.RoundVnd(qty * unitPrice);
            totalReturnAmount = MoneyMath.RoundVnd(totalReturnAmount + lineTotal);

            computedRows.Add((input with { Qty = qty, ReturnUnitPrice = unitPrice }, origItem, uom, baseQty, lineTotal));
        }

        // Lock products ascending before mutating stock & Moving Average
        var productIds = computedRows.Select(r => r.OrigItem.ProductId).Distinct().OrderBy(id => id).ToArray();
        var lockedProducts = await DbTransactionHelpers.LockProductsAscAsync(db, productIds, ct);

        var vnToday = VietnamClock.TodayDate();
        var nowUtc = DateTimeOffset.UtcNow;
        var srCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.SalesReturn, vnToday, ct);

        decimal arOffsetAmount = 0m;
        decimal creditAddedAmount = 0m;
        decimal cashRefundAmount = 0m;

        if (req.RefundMode == SalesReturnRefundModes.OffsetAr)
        {
            var left = totalReturnAmount;
            if (left > 0m && origOrder.RemainingDebt > 0m)
            {
                var cutOrig = Math.Min(origOrder.RemainingDebt, left);
                origOrder.RemainingDebt = MoneyMath.RoundVnd(origOrder.RemainingDebt - cutOrig);
                origOrder.PaymentStatus = origOrder.RemainingDebt <= 0m
                    ? PaymentStatuses.Paid
                    : (origOrder.PaidAmount > 0m || origOrder.RemainingDebt < origOrder.OrderTotal
                        ? PaymentStatuses.Partial
                        : PaymentStatuses.Unpaid);
                arOffsetAmount = MoneyMath.RoundVnd(arOffsetAmount + cutOrig);
                left = MoneyMath.RoundVnd(left - cutOrig);
            }

            if (left > 0m)
            {
                var otherOpenOrders = lockedOrders
                    .Where(o => o.Id != origOrder.Id && o.Status == DocumentStatuses.Completed && o.RemainingDebt > 0m)
                    .OrderBy(o => o.OrderDate)
                    .ThenBy(o => o.CreatedAt)
                    .ThenBy(o => o.Id)
                    .ToList();

                foreach (var openOrder in otherOpenOrders)
                {
                    if (left <= 0m) break;
                    var cut = Math.Min(openOrder.RemainingDebt, left);
                    openOrder.RemainingDebt = MoneyMath.RoundVnd(openOrder.RemainingDebt - cut);
                    openOrder.PaymentStatus = openOrder.RemainingDebt <= 0m
                        ? PaymentStatuses.Paid
                        : (openOrder.PaidAmount > 0m || openOrder.RemainingDebt < openOrder.OrderTotal
                            ? PaymentStatuses.Partial
                            : PaymentStatuses.Unpaid);
                    arOffsetAmount = MoneyMath.RoundVnd(arOffsetAmount + cut);
                    left = MoneyMath.RoundVnd(left - cut);
                }
            }

            customer.CurrentDebt = Math.Max(0m, MoneyMath.RoundVnd(customer.CurrentDebt - arOffsetAmount));

            if (left > 0m)
            {
                var providedRefundSum = req.Payments.Sum(p => MoneyMath.RoundVnd(p.Amount));
                if (providedRefundSum > 0m)
                {
                    if (providedRefundSum != left)
                    {
                        return DomainResult<SalesReturnResultDto>.Fail(
                            DomainErrorCodes.ValidationError,
                            $"Phần tiền dư sau khi trừ nợ là {FormatHelpers.Vnd(left)}, vui lòng nhập đúng số tiền hoàn lại từ ví.");
                    }
                    cashRefundAmount = left;
                }
                else if (!isRetail)
                {
                    creditAddedAmount = left;
                    customer.CreditBalance = MoneyMath.RoundVnd(customer.CreditBalance + left);
                }
                else
                {
                    return DomainResult<SalesReturnResultDto>.Fail(
                        DomainErrorCodes.ValidationError,
                        "Khách lẻ không có nợ để trừ, vui lòng chọn ví để hoàn tiền.");
                }
            }
        }
        else if (req.RefundMode == SalesReturnRefundModes.CustomerCredit)
        {
            creditAddedAmount = totalReturnAmount;
            customer.CreditBalance = MoneyMath.RoundVnd(customer.CreditBalance + totalReturnAmount);
        }
        else
        {
            var refundSum = req.Payments.Sum(p => MoneyMath.RoundVnd(p.Amount));
            if (refundSum != totalReturnAmount)
            {
                return DomainResult<SalesReturnResultDto>.Fail(
                    DomainErrorCodes.ValidationError,
                    $"Tổng tiền chi hoàn ({FormatHelpers.Vnd(refundSum)}) phải bằng tổng tiền trả hàng ({FormatHelpers.Vnd(totalReturnAmount)}).");
            }
            cashRefundAmount = refundSum;
        }

        try
        {
            var sr = new SalesReturn
            {
                Code = srCode,
                SalesOrderId = origOrder.Id,
                CustomerId = customer.Id,
                ReturnDate = nowUtc,
                Status = DocumentStatuses.Completed,
                TotalReturnAmount = totalReturnAmount,
                RefundMode = req.RefundMode,
                ArOffsetAmount = arOffsetAmount,
                CreditAddedAmount = creditAddedAmount,
                CashRefundAmount = cashRefundAmount,
                Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim(),
                CompletedAt = nowUtc
            };
            db.SalesReturns.Add(sr);
            await db.SaveChangesAsync(ct);

            if (cashRefundAmount > 0m)
            {
                var walletIds = req.Payments.Select(p => p.FundAccountId).Distinct().OrderBy(id => id).ToArray();
                var lockedWallets = await DbTransactionHelpers.LockFundAccountsAscAsync(db, walletIds, ct);
                var segment = isRetail ? SegmentScopes.Retail : SegmentScopes.Wholesale;

                foreach (var pay in req.Payments)
                {
                    var amt = MoneyMath.RoundVnd(pay.Amount);
                    if (amt <= 0m) continue;

                    if (!lockedWallets.TryGetValue(pay.FundAccountId, out var wallet) || !wallet.IsActive)
                    {
                        return DomainResult<SalesReturnResultDto>.Fail(
                            DomainErrorCodes.ValidationError,
                            "Ví hoàn tiền không tồn tại hoặc đã ngưng sử dụng.");
                    }

                    wallet.CurrentBalance = MoneyMath.RoundVnd(wallet.CurrentBalance - amt);
                    var txCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashExpense, vnToday, ct);

                    var cashTx = new CashTransaction
                    {
                        Code = txCode,
                        FundAccountId = wallet.Id,
                        TxType = CashTxTypes.Expense,
                        Amount = amt,
                        BalanceAfter = wallet.CurrentBalance,
                        TxDate = nowUtc,
                        IncludeInPnl = false,
                        SegmentScope = segment,
                        SourceType = CashSourceTypes.AutoReturn,
                        RefType = "SALES_RETURN",
                        RefId = sr.Id,
                        RefCode = sr.Code,
                        Note = $"Hoàn tiền Khách trả hàng {customer.Name} ({origOrder.Code} / {sr.Code})"
                    };
                    db.CashTransactions.Add(cashTx);
                    await db.SaveChangesAsync(ct);

                    db.OrderPayments.Add(new OrderPayment
                    {
                        RefType = "SALES_RETURN",
                        RefId = sr.Id,
                        PaymentPhase = PaymentPhases.Refund,
                        FundAccountId = wallet.Id,
                        Amount = amt,
                        PaymentDate = nowUtc,
                        CashTransactionId = cashTx.Id
                    });
                }
            }

            // Re-import stock using original cost_price_snapshot & Moving Average (FSD 2.5)
            foreach (var row in computedRows)
            {
                var prod = lockedProducts[row.OrigItem.ProductId];
                var snap = row.OrigItem.CostPriceSnapshot;

                if (prod.OnHandQty > 0m)
                {
                    prod.AvgCostPrice = MoneyMath.RoundUnitCost(
                        ((prod.OnHandQty * prod.AvgCostPrice) + (row.BaseQty * snap)) / (prod.OnHandQty + row.BaseQty));
                }
                else
                {
                    prod.AvgCostPrice = MoneyMath.RoundUnitCost(snap);
                }

                prod.OnHandQty = MoneyMath.RoundQty(prod.OnHandQty + row.BaseQty);

                db.SalesReturnItems.Add(new SalesReturnItem
                {
                    SalesReturnId = sr.Id,
                    SalesOrderItemId = row.OrigItem.Id,
                    ProductId = prod.Id,
                    UomId = row.Uom.Id,
                    UomFactor = row.Uom.Factor,
                    Qty = row.Input.Qty,
                    BaseQty = row.BaseQty,
                    ReturnUnitPrice = row.Input.ReturnUnitPrice,
                    LineTotal = row.LineTotal,
                    OrigCostSnapshot = snap
                });

                db.InventoryLedger.Add(new InventoryLedger
                {
                    ProductId = prod.Id,
                    ChangeType = InventoryChangeTypes.ReturnIn,
                    QtyDelta = row.BaseQty,
                    BalanceAfter = prod.OnHandQty,
                    UnitCost = snap,
                    RefType = "SALES_RETURN",
                    RefId = sr.Id,
                    RefCode = sr.Code
                });
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<SalesReturnResultDto>.Ok(
                new SalesReturnResultDto(
                    sr.Id,
                    sr.Code,
                    origOrder.Code,
                    customer.Name,
                    sr.TotalReturnAmount,
                    sr.ArOffsetAmount,
                    sr.CreditAddedAmount,
                    sr.CashRefundAmount));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<SalesReturnResultDto>(ex);
        }
    }
}
