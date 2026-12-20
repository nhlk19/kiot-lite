using FluentValidation;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Services;

public sealed record PurchaseUomOptionDto(
    long Id,
    string UomName,
    decimal Factor,
    bool IsBase,
    bool IsDefaultPurchase);

public sealed record PurchaseProductOptionDto(
    long Id,
    string Sku,
    string Name,
    string BaseUomName,
    decimal OnHandQty,
    decimal ReservedQty,
    decimal AvgCostPrice,
    IReadOnlyList<PurchaseUomOptionDto> Uoms);

public sealed record PurchaseSupplierOptionDto(
    long Id,
    string Code,
    string Name,
    string? Phone,
    int DefaultPaymentDays,
    decimal CurrentDebt);

public sealed record PurchaseCostTypeOptionDto(long Id, string Name, string DefaultPaidTo);

public sealed record PurchaseOrderItemInput(
    long ProductId,
    long UomId,
    decimal Qty,
    decimal VendorCost,
    string ItemDiscountType = DiscountTypes.Amount,
    decimal ItemDiscountValue = 0m);

public sealed record PurchaseOrderCostInput(
    string CostType,
    string? Description,
    decimal Amount,
    string PaidTo,
    long? FundAccountId);

public sealed record SavePurchaseOrderRequest(
    long? Id,
    long SupplierId,
    DateOnly OrderDate,
    DateOnly? DueDate,
    string AllocationMethod,
    string OrderDiscountType,
    decimal OrderDiscountValue,
    string? Note,
    IReadOnlyList<PurchaseOrderItemInput> Items,
    IReadOnlyList<PurchaseOrderCostInput> Costs,
    IReadOnlyList<WalletPaymentInput> Payments);

public sealed record PurchaseCalcLineInput(
    long ProductId,
    decimal OnHandOld,
    decimal AvgCostOld,
    decimal UomFactor,
    decimal Qty,
    decimal VendorCost,
    string ItemDiscountType,
    decimal ItemDiscountValue);

public sealed record PurchaseCalcLineResult(
    decimal BaseQty,
    decimal GrossAmount,
    decimal ItemDiscountAmount,
    decimal AfterItemCkAmount,
    decimal AllocOrderDiscount,
    decimal NetGoodsAmount,
    decimal AllocPurchaseCost,
    decimal ActualUnitCost,
    decimal ProjectedNewAvgCost);

public sealed record PurchaseCalcResult(
    IReadOnlyList<PurchaseCalcLineResult> Lines,
    decimal SubtotalAfterItemCk,
    decimal OrderDiscountAmount,
    decimal NetGoodsTotal,
    decimal SupplierCostTotal,
    decimal CarrierCostTotal,
    decimal TotalPayable);

public sealed record PurchaseOrderHistoryDto(
    long Id,
    string Code,
    long SupplierId,
    string SupplierName,
    DateTimeOffset OrderDate,
    DateOnly? DueDate,
    string Status,
    string PaymentStatus,
    decimal TotalPayable,
    decimal PaidAmount,
    decimal RemainingDebt);

public sealed record PurchaseOrderDetailItemDto(
    long ItemId,
    long ProductId,
    string ProductSku,
    string ProductName,
    long UomId,
    string UomName,
    decimal UomFactor,
    decimal Qty,
    decimal BaseQty,
    decimal VendorCost,
    string ItemDiscountType,
    decimal ItemDiscountValue,
    decimal ItemDiscountAmount,
    decimal AllocOrderDiscount,
    decimal NetGoodsAmount,
    decimal AllocPurchaseCost,
    decimal ActualUnitCost);

public sealed record PurchaseOrderDetailDto(
    long Id,
    string Code,
    long SupplierId,
    DateOnly OrderDate,
    DateOnly? DueDate,
    string Status,
    string AllocationMethod,
    string OrderDiscountType,
    decimal OrderDiscountValue,
    string? Note,
    IReadOnlyList<PurchaseOrderDetailItemDto> Items,
    IReadOnlyList<PurchaseOrderCostInput> Costs);

public sealed record PurchaseCompletionResultDto(
    long Id,
    string Code,
    string SupplierName,
    decimal TotalPayable,
    decimal PaidAmount,
    decimal RemainingDebt);

public sealed class PurchasingService(
    IDbContextFactory<AppDbContext> dbFactory,
    IValidator<SavePurchaseOrderRequest> validator)
{
    /// <summary>
    /// Deterministic decimal calculation of two-tier supplier discount, shipping cost allocation,
    /// actual unit cost, and projected Moving Average Cost (FSD 2.3).
    /// </summary>
    public static PurchaseCalcResult CalculatePurchaseOrder(
        IReadOnlyList<PurchaseCalcLineInput> lines,
        string orderDiscountType,
        decimal orderDiscountValue,
        string allocationMethod,
        IReadOnlyList<PurchaseOrderCostInput> costs)
    {
        if (lines.Count == 0)
            return new PurchaseCalcResult([], 0m, 0m, 0m, 0m, 0m, 0m);

        var baseQtys = new decimal[lines.Count];
        var grosses = new decimal[lines.Count];
        var itemDiscAmounts = new decimal[lines.Count];
        var afterItemCks = new decimal[lines.Count];

        decimal subtotalAfterItemCk = 0m;
        for (var i = 0; i < lines.Count; i++)
        {
            var ln = lines[i];
            var baseQty = MoneyMath.RoundQty(ln.Qty * ln.UomFactor);
            var gross = MoneyMath.RoundVnd(ln.Qty * ln.VendorCost);
            var rawItemCk = ln.ItemDiscountType == DiscountTypes.Percent
                ? MoneyMath.RoundVnd(gross * ln.ItemDiscountValue / 100m)
                : MoneyMath.RoundVnd(ln.ItemDiscountValue);
            var itemCk = Math.Clamp(rawItemCk, 0m, gross);
            var afterItem = gross - itemCk;

            baseQtys[i] = baseQty;
            grosses[i] = gross;
            itemDiscAmounts[i] = itemCk;
            afterItemCks[i] = afterItem;
            subtotalAfterItemCk += afterItem;
        }

        var rawOrderDisc = orderDiscountType == DiscountTypes.Percent
            ? MoneyMath.RoundVnd(subtotalAfterItemCk * orderDiscountValue / 100m)
            : MoneyMath.RoundVnd(orderDiscountValue);
        var orderDiscAmount = Math.Clamp(rawOrderDisc, 0m, subtotalAfterItemCk);

        var allocOrderDiscounts = MoneyMath.AllocateProportional(orderDiscAmount, afterItemCks);
        var netGoodsArr = new decimal[lines.Count];
        decimal netGoodsTotal = 0m;
        for (var i = 0; i < lines.Count; i++)
        {
            netGoodsArr[i] = Math.Max(0m, afterItemCks[i] - allocOrderDiscounts[i]);
            netGoodsTotal += netGoodsArr[i];
        }

        decimal supplierCostTotal = 0m;
        decimal carrierCostTotal = 0m;
        foreach (var c in costs)
        {
            var amt = MoneyMath.RoundVnd(Math.Max(0m, c.Amount));
            if (c.PaidTo == PurchaseCostPaidTo.Supplier)
                supplierCostTotal += amt;
            else
                carrierCostTotal += amt;
        }

        var totalPurchaseCost = supplierCostTotal + carrierCostTotal;
        var allocWeights = allocationMethod == PurchaseAllocationMethods.ByQuantity || netGoodsTotal <= 0m
            ? baseQtys
            : netGoodsArr;
        var allocPurchaseCosts = MoneyMath.AllocateProportional(totalPurchaseCost, allocWeights);

        // Track running inventory per product so duplicate product lines in 1 PO compute Moving Average accurately.
        var runningOnHand = new Dictionary<long, decimal>();
        var runningAvgCost = new Dictionary<long, decimal>();
        var resultLines = new List<PurchaseCalcLineResult>(lines.Count);

        for (var i = 0; i < lines.Count; i++)
        {
            var ln = lines[i];
            var baseQty = baseQtys[i];
            var netGoods = netGoodsArr[i];
            var allocCost = allocPurchaseCosts[i];
            var actualUnitCost = baseQty > 0m
                ? MoneyMath.RoundUnitCost((netGoods + allocCost) / baseQty)
                : 0m;

            var oldHand = runningOnHand.TryGetValue(ln.ProductId, out var curHand) ? curHand : ln.OnHandOld;
            var oldAvg = runningAvgCost.TryGetValue(ln.ProductId, out var curAvg) ? curAvg : ln.AvgCostOld;

            decimal newAvgCost;
            if (oldHand > 0m && (oldHand + baseQty) > 0m)
            {
                newAvgCost = MoneyMath.RoundUnitCost(((oldHand * oldAvg) + netGoods + allocCost) / (oldHand + baseQty));
            }
            else
            {
                newAvgCost = actualUnitCost;
            }

            runningOnHand[ln.ProductId] = MoneyMath.RoundQty(oldHand + baseQty);
            runningAvgCost[ln.ProductId] = newAvgCost;

            resultLines.Add(new PurchaseCalcLineResult(
                BaseQty: baseQty,
                GrossAmount: grosses[i],
                ItemDiscountAmount: itemDiscAmounts[i],
                AfterItemCkAmount: afterItemCks[i],
                AllocOrderDiscount: allocOrderDiscounts[i],
                NetGoodsAmount: netGoods,
                AllocPurchaseCost: allocCost,
                ActualUnitCost: actualUnitCost,
                ProjectedNewAvgCost: newAvgCost));
        }

        var totalPayable = netGoodsTotal + supplierCostTotal;
        return new PurchaseCalcResult(
            Lines: resultLines,
            SubtotalAfterItemCk: subtotalAfterItemCk,
            OrderDiscountAmount: orderDiscAmount,
            NetGoodsTotal: netGoodsTotal,
            SupplierCostTotal: supplierCostTotal,
            CarrierCostTotal: carrierCostTotal,
            TotalPayable: totalPayable);
    }

    public async Task<IReadOnlyList<PurchaseSupplierOptionDto>> GetActiveSuppliersAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Suppliers
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new PurchaseSupplierOptionDto(s.Id, s.Code, s.Name, s.Phone, s.DefaultPaymentDays, s.CurrentDebt))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PurchaseProductOptionDto>> GetActiveProductsForPurchaseAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var products = await db.Products
            .AsNoTracking()
            .Where(p => p.IsActive)
            .Include(p => p.Uoms)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);

        return MapPurchaseProductOptions(products);
    }

    public async Task<IReadOnlyList<PurchaseProductOptionDto>> SearchActiveProductsForPurchaseAsync(
        string? query,
        int limit = 25,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var safeLimit = Math.Clamp(limit, 1, 50);
        var trimmed = query?.Trim();

        IQueryable<Product> baseQuery;
        if (!string.IsNullOrEmpty(trimmed))
        {
            var escaped = DbTransactionHelpers.EscapeLikePattern(trimmed);
            baseQuery = db.Products.FromSqlInterpolated($"""
                SELECT p.*
                FROM products p
                WHERE p.is_active = TRUE
                  AND (
                    (public.normalize_search_text({escaped}) <> ''
                     AND p.search_text LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!')
                    OR EXISTS (
                        SELECT 1 FROM product_uoms u
                        WHERE u.product_id = p.id AND u.barcode = {trimmed}
                    )
                  )
                """);
        }
        else
        {
            baseQuery = db.Products.Where(p => p.IsActive);
        }

        var products = await baseQuery
            .AsNoTracking()
            .Include(p => p.Uoms)
            .OrderBy(p => p.Name)
            .Take(safeLimit)
            .ToListAsync(ct);

        return MapPurchaseProductOptions(products);
    }

    public async Task<IReadOnlyList<PurchaseProductOptionDto>> GetProductsForPurchaseByIdsAsync(
        IReadOnlyList<long> productIds,
        CancellationToken ct = default)
    {
        if (productIds.Count == 0)
            return [];

        var distinctIds = productIds.Distinct().ToArray();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var products = await db.Products
            .AsNoTracking()
            .Where(p => distinctIds.Contains(p.Id))
            .Include(p => p.Uoms)
            .ToListAsync(ct);

        return MapPurchaseProductOptions(products);
    }

    private static List<PurchaseProductOptionDto> MapPurchaseProductOptions(IReadOnlyList<Product> products) =>
        products.Select(p => new PurchaseProductOptionDto(
            p.Id,
            p.Sku,
            p.Name,
            p.BaseUomName,
            p.OnHandQty,
            p.ReservedQty,
            p.AvgCostPrice,
            p.Uoms
                .OrderByDescending(u => u.IsBase)
                .ThenBy(u => u.Factor)
                .Select(u => new PurchaseUomOptionDto(u.Id, u.UomName, u.Factor, u.IsBase, u.IsDefaultPurchase))
                .ToList()))
            .ToList();

    public async Task<IReadOnlyList<PurchaseCostTypeOptionDto>> GetActiveCostTypesAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.PurchaseCostTypes
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Id)
            .Select(c => new PurchaseCostTypeOptionDto(c.Id, c.Name, c.DefaultPaidTo))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PurchaseOrderHistoryDto>> GetPurchaseHistoryAsync(int limit = 50, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.PurchaseOrders
            .AsNoTracking()
            .Include(p => p.Supplier)
            .OrderByDescending(p => p.OrderDate)
            .ThenByDescending(p => p.Id)
            .Take(limit)
            .Select(p => new PurchaseOrderHistoryDto(
                p.Id,
                p.Code,
                p.SupplierId,
                p.Supplier.Name,
                p.OrderDate,
                p.DueDate,
                p.Status,
                p.PaymentStatus,
                p.TotalPayable,
                p.PaidAmount,
                p.RemainingDebt))
            .ToListAsync(ct);
    }

    public async Task<PurchaseOrderDetailDto?> GetDetailAsync(long id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var po = await db.PurchaseOrders
            .AsNoTracking()
            .Include(p => p.Items).ThenInclude(i => i.Product)
            .Include(p => p.Costs)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        if (po is null)
            return null;

        var vnDate = DateOnly.FromDateTime(VietnamClock.ToVietnamTime(po.OrderDate).DateTime);
        return new PurchaseOrderDetailDto(
            po.Id,
            po.Code,
            po.SupplierId,
            vnDate,
            po.DueDate,
            po.Status,
            po.AllocationMethod,
            po.OrderDiscountType,
            po.OrderDiscountValue,
            po.Note,
            po.Items.OrderBy(i => i.Id).Select(i => new PurchaseOrderDetailItemDto(
                i.Id,
                i.ProductId,
                i.Product.Sku,
                i.Product.Name,
                i.UomId,
                i.UomNameSnapshot,
                i.UomFactor,
                i.Qty,
                i.BaseQty,
                i.VendorCost,
                i.ItemDiscountType,
                i.ItemDiscountValue,
                i.ItemDiscountAmount,
                i.AllocOrderDiscount,
                i.NetGoodsAmount,
                i.AllocPurchaseCost,
                i.ActualUnitCost)).ToList(),
            po.Costs.OrderBy(c => c.Id).Select(c => new PurchaseOrderCostInput(
                c.CostType, c.Description, c.Amount, c.PaidTo, c.FundAccountId)).ToList());
    }

    public async Task<DomainResult<PurchaseCompletionResultDto>> SaveDraftAsync(
        SavePurchaseOrderRequest req,
        CancellationToken ct = default)
    {
        var vr = await validator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == req.SupplierId, ct);
        if (supplier is null)
            return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy nhà cung cấp.");

        var loaded = await LoadAndValidateReferencesAsync(db, req, ct);
        if (!loaded.Success)
            return DomainResult<PurchaseCompletionResultDto>.Fail(loaded.Error!.Code, loaded.Error.Message);

        var (products, uomsById) = loaded.Data;
        var discountErr = ValidateItemDiscounts(req, uomsById);
        if (discountErr is not null)
            return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.ValidationError, discountErr);

        var draftWalletIds = req.Costs
            .Where(c => c.PaidTo == PurchaseCostPaidTo.Carrier && c.FundAccountId.HasValue && c.FundAccountId.Value > 0)
            .Select(c => c.FundAccountId!.Value)
            .Distinct()
            .ToArray();
        if (draftWalletIds.Length > 0)
        {
            var validCount = await db.FundAccounts.AsNoTracking().CountAsync(f => draftWalletIds.Contains(f.Id) && f.IsActive, ct);
            if (validCount != draftWalletIds.Length)
                return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.ValidationError, "Ví thanh toán chi phí nhà xe không tồn tại hoặc đã ngưng sử dụng.");
        }

        var calcLines = req.Items.Select(it =>
        {
            var prod = products[it.ProductId];
            var uom = uomsById[it.UomId];
            return new PurchaseCalcLineInput(
                it.ProductId,
                prod.OnHandQty,
                prod.AvgCostPrice,
                uom.Factor,
                MoneyMath.RoundQty(it.Qty),
                MoneyMath.RoundVnd(it.VendorCost),
                it.ItemDiscountType,
                it.ItemDiscountValue);
        }).ToList();

        var calc = CalculatePurchaseOrder(calcLines, req.OrderDiscountType, req.OrderDiscountValue, req.AllocationMethod, req.Costs);
        if (calc.Lines.Any(l => l.BaseQty <= 0m))
        {
            return DomainResult<PurchaseCompletionResultDto>.Fail(
                DomainErrorCodes.ValidationError,
                "Tổng số lẻ quy ra của từng dòng hàng phải lớn hơn 0.");
        }

        var orderDiscErr = ValidateOrderDiscount(req, calc.SubtotalAfterItemCk);
        if (orderDiscErr is not null)
            return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.ValidationError, orderDiscErr);

        var orderTimestamp = VietnamClock.ToUtcDateTimestamp(req.OrderDate);
        var dueDate = req.DueDate ?? req.OrderDate.AddDays(supplier.DefaultPaymentDays);

        try
        {
            PurchaseOrder po;
            if (req.Id.HasValue)
            {
                var foundPo = await db.PurchaseOrders
                    .FromSqlInterpolated($"SELECT * FROM purchase_orders WHERE id = {req.Id.Value} FOR UPDATE")
                    .FirstOrDefaultAsync(ct);
                if (foundPo is null)
                    return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy phiếu nhập.");

                po = foundPo;
                if (po.Status != DocumentStatuses.Draft)
                {
                    return DomainResult<PurchaseCompletionResultDto>.Fail(
                        DomainErrorCodes.ImmutableDocument,
                        $"Phiếu nhập {po.Code} đã hoàn thành hoặc đã hủy, không thể sửa.");
                }

                await RemoveOrderChildrenAsync(db, po.Id, ct);
            }
            else
            {
                var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.PurchaseOrder, req.OrderDate, ct);
                po = new PurchaseOrder
                {
                    Code = code,
                    Status = DocumentStatuses.Draft
                };
                db.PurchaseOrders.Add(po);
            }

            ApplyOrderTotals(po, req, calc, dueDate, orderTimestamp, DocumentStatuses.Draft, PaymentStatuses.Unpaid, 0m, calc.TotalPayable, null);

            await db.SaveChangesAsync(ct);

            AddItemsAndCosts(db, po.Id, req, calc, uomsById);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<PurchaseCompletionResultDto>.Ok(
                new PurchaseCompletionResultDto(po.Id, po.Code, supplier.Name, po.TotalPayable, 0m, po.RemainingDebt));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<PurchaseCompletionResultDto>(ex);
        }
    }

    public async Task<DomainResult<PurchaseCompletionResultDto>> CompleteAsync(
        SavePurchaseOrderRequest req,
        CancellationToken ct = default)
    {
        var vr = await validator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        var totalPaidNow = req.Payments.Sum(p => MoneyMath.RoundVnd(p.Amount));

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        PurchaseOrder po;
        if (req.Id.HasValue)
        {
            var foundPo = await db.PurchaseOrders
                .FromSqlInterpolated($"SELECT * FROM purchase_orders WHERE id = {req.Id.Value} FOR UPDATE")
                .FirstOrDefaultAsync(ct);
            if (foundPo is null)
                return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy phiếu nhập.");

            po = foundPo;
            if (po.Status != DocumentStatuses.Draft)
            {
                return DomainResult<PurchaseCompletionResultDto>.Fail(
                    DomainErrorCodes.ImmutableDocument,
                    $"Phiếu nhập {po.Code} đang ở trạng thái {UiTextHelpers.DocumentStatusLabel(po.Status)}, không thể hoàn thành lại.");
            }
        }
        else
        {
            var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.PurchaseOrder, req.OrderDate, ct);
            po = new PurchaseOrder { Code = code, Status = DocumentStatuses.Draft };
            db.PurchaseOrders.Add(po);
        }

        // Lock supplier row before mutating current_debt
        var supplier = await db.Suppliers
            .FromSqlInterpolated($"SELECT * FROM suppliers WHERE id = {req.SupplierId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (supplier is null)
            return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy nhà cung cấp.");

        // Validate & lock all referenced products ASC (SDD 3.3.2)
        var productIds = req.Items.Select(i => i.ProductId).Distinct().OrderBy(id => id).ToArray();
        var lockedProducts = await DbTransactionHelpers.LockProductsAscAsync(db, productIds, ct);
        if (lockedProducts.Count != productIds.Length)
            return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.NotFound, "Có sản phẩm trong phiếu nhập không tồn tại.");

        var uomIds = req.Items.Select(i => i.UomId).Distinct().ToArray();
        var uomsById = await db.ProductUoms.Where(u => uomIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);
        foreach (var it in req.Items)
        {
            if (!uomsById.TryGetValue(it.UomId, out var uom) || uom.ProductId != it.ProductId)
                return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.ValidationError, "Đơn vị không hợp lệ cho sản phẩm đã chọn.");
        }

        var discountErr = ValidateItemDiscounts(req, uomsById);
        if (discountErr is not null)
            return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.ValidationError, discountErr);

        // Collect all wallet IDs (supplier immediate payments + carrier costs) & lock ASC
        var neededWalletIds = req.Payments.Select(p => p.FundAccountId)
            .Concat(req.Costs.Where(c => c.PaidTo == PurchaseCostPaidTo.Carrier && c.Amount > 0m && c.FundAccountId.HasValue).Select(c => c.FundAccountId!.Value))
            .Distinct()
            .ToArray();
        var lockedWallets = await DbTransactionHelpers.LockFundAccountsAscAsync(db, neededWalletIds, ct);
        foreach (var wid in neededWalletIds)
        {
            if (!lockedWallets.TryGetValue(wid, out var wal) || !wal.IsActive)
                return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.ValidationError, "Ví thanh toán được chọn không tồn tại hoặc đã ngưng sử dụng.");
        }

        // Compute allocation & projected moving average cost
        var calcLines = req.Items.Select(it =>
        {
            var prod = lockedProducts[it.ProductId];
            var uom = uomsById[it.UomId];
            return new PurchaseCalcLineInput(
                it.ProductId,
                prod.OnHandQty,
                prod.AvgCostPrice,
                uom.Factor,
                MoneyMath.RoundQty(it.Qty),
                MoneyMath.RoundVnd(it.VendorCost),
                it.ItemDiscountType,
                it.ItemDiscountValue);
        }).ToList();

        var calc = CalculatePurchaseOrder(calcLines, req.OrderDiscountType, req.OrderDiscountValue, req.AllocationMethod, req.Costs);
        if (calc.Lines.Any(l => l.BaseQty <= 0m))
        {
            return DomainResult<PurchaseCompletionResultDto>.Fail(
                DomainErrorCodes.ValidationError,
                "Tổng số lẻ quy ra của từng dòng hàng phải lớn hơn 0.");
        }

        var orderDiscErr = ValidateOrderDiscount(req, calc.SubtotalAfterItemCk);
        if (orderDiscErr is not null)
            return DomainResult<PurchaseCompletionResultDto>.Fail(DomainErrorCodes.ValidationError, orderDiscErr);

        if (totalPaidNow > calc.TotalPayable)
        {
            return DomainResult<PurchaseCompletionResultDto>.Fail(
                DomainErrorCodes.ValidationError,
                $"Số tiền trả ngay ({FormatHelpers.Vnd(totalPaidNow)}) không được vượt quá Tổng phải trả Nhà cung cấp ({FormatHelpers.Vnd(calc.TotalPayable)}).");
        }

        var remainingDebt = calc.TotalPayable - totalPaidNow;
        var paymentStatus = remainingDebt == 0m
            ? PaymentStatuses.Paid
            : totalPaidNow > 0m
                ? PaymentStatuses.Partial
                : PaymentStatuses.Unpaid;

        var nowUtc = VietnamClock.UtcNow;
        var orderTimestamp = VietnamClock.ToUtcDateTimestamp(req.OrderDate);
        var vnDocDate = req.OrderDate;
        var dueDate = req.DueDate ?? req.OrderDate.AddDays(supplier.DefaultPaymentDays);

        try
        {
            if (po.Id > 0)
                await RemoveOrderChildrenAsync(db, po.Id, ct);

            ApplyOrderTotals(po, req, calc, dueDate, orderTimestamp, DocumentStatuses.Completed, paymentStatus, totalPaidNow, remainingDebt, nowUtc);

            await db.SaveChangesAsync(ct);

            AddItemsAndCosts(db, po.Id, req, calc, uomsById);
            await ApplyStockAndLedgerEffectsAsync(db, po, req.Items, calc, lockedProducts);
            supplier.CurrentDebt = MoneyMath.RoundVnd(supplier.CurrentDebt + remainingDebt);

            await RecordCarrierCostsAsync(db, po, req.Costs, lockedWallets, vnDocDate, orderTimestamp, ct);
            await RecordSupplierPaymentsAsync(db, po, supplier.Name, req.Payments, lockedWallets, vnDocDate, orderTimestamp, ct);

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<PurchaseCompletionResultDto>.Ok(
                new PurchaseCompletionResultDto(po.Id, po.Code, supplier.Name, po.TotalPayable, po.PaidAmount, po.RemainingDebt));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<PurchaseCompletionResultDto>(ex);
        }
    }

    public async Task<DomainResult<bool>> DeleteDraftAsync(long purchaseOrderId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var po = await db.PurchaseOrders
            .FromSqlInterpolated($"SELECT * FROM purchase_orders WHERE id = {purchaseOrderId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (po is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy phiếu nhập.");

        if (po.Status != DocumentStatuses.Draft)
            return DomainResult<bool>.Fail(DomainErrorCodes.ImmutableDocument, "Chỉ được xóa phiếu nhập đang ở trạng thái Nháp.");

        try
        {
            db.PurchaseOrders.Remove(po);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return DomainResult<bool>.Ok(true);
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<bool>(ex);
        }
    }

    public async Task<DomainResult<bool>> CancelAsync(long purchaseOrderId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var po = await db.PurchaseOrders
            .FromSqlInterpolated($"SELECT * FROM purchase_orders WHERE id = {purchaseOrderId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (po is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy phiếu nhập.");

        if (po.Status != DocumentStatuses.Draft)
            return DomainResult<bool>.Fail(DomainErrorCodes.ImmutableDocument, "Phiếu nhập đã hoàn thành không thể hủy; vui lòng lập Phiếu trả hàng Nhà cung cấp.");

        try
        {
            po.Status = DocumentStatuses.Cancelled;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return DomainResult<bool>.Ok(true);
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<bool>(ex);
        }
    }

    private static string? ValidateItemDiscounts(SavePurchaseOrderRequest req, Dictionary<long, ProductUom> uomsById)
    {
        foreach (var it in req.Items)
        {
            var qty = MoneyMath.RoundQty(it.Qty);
            if (qty <= 0m)
                return "Số lượng nhập của từng dòng hàng phải lớn hơn 0.";

            var gross = MoneyMath.RoundVnd(qty * MoneyMath.RoundVnd(it.VendorCost));
            var disc = it.ItemDiscountType == DiscountTypes.Percent
                ? MoneyMath.RoundVnd(gross * it.ItemDiscountValue / 100m)
                : MoneyMath.RoundVnd(it.ItemDiscountValue);
            if (disc > gross)
                return "Chiết khấu dòng hàng không được vượt quá thành tiền dòng hàng.";
        }
        return null;
    }

    private static string? ValidateOrderDiscount(SavePurchaseOrderRequest req, decimal subtotalAfterItemCk)
    {
        var orderDisc = req.OrderDiscountType == DiscountTypes.Percent
            ? MoneyMath.RoundVnd(subtotalAfterItemCk * req.OrderDiscountValue / 100m)
            : MoneyMath.RoundVnd(req.OrderDiscountValue);
        if (orderDisc > subtotalAfterItemCk)
            return "Chiết khấu tổng phiếu nhập không được vượt quá tổng tiền hàng sau chiết khấu dòng.";
        return null;
    }

    private static async Task<DomainResult<(Dictionary<long, Product> Products, Dictionary<long, ProductUom> Uoms)>> LoadAndValidateReferencesAsync(
        AppDbContext db,
        SavePurchaseOrderRequest req,
        CancellationToken ct)
    {
        var prodIds = req.Items.Select(i => i.ProductId).Distinct().ToArray();
        var products = await db.Products.AsNoTracking().Where(p => prodIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != prodIds.Length)
            return DomainResult<(Dictionary<long, Product>, Dictionary<long, ProductUom>)>.Fail(DomainErrorCodes.NotFound, "Có sản phẩm trong phiếu nhập không tồn tại.");

        var uomIds = req.Items.Select(i => i.UomId).Distinct().ToArray();
        var uoms = await db.ProductUoms.AsNoTracking().Where(u => uomIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);
        foreach (var it in req.Items)
        {
            if (!uoms.TryGetValue(it.UomId, out var uom) || uom.ProductId != it.ProductId)
                return DomainResult<(Dictionary<long, Product>, Dictionary<long, ProductUom>)>.Fail(DomainErrorCodes.ValidationError, "Đơn vị tính không khớp sản phẩm.");
        }

        return DomainResult<(Dictionary<long, Product>, Dictionary<long, ProductUom>)>.Ok((products, uoms));
    }

    private static void AddItemsAndCosts(
        AppDbContext db,
        long poId,
        SavePurchaseOrderRequest req,
        PurchaseCalcResult calc,
        Dictionary<long, ProductUom> uomsById)
    {
        for (var i = 0; i < req.Items.Count; i++)
        {
            var it = req.Items[i];
            var uom = uomsById[it.UomId];
            var lineCalc = calc.Lines[i];

            db.PurchaseOrderItems.Add(new PurchaseOrderItem
            {
                PurchaseOrderId = poId,
                ProductId = it.ProductId,
                UomId = uom.Id,
                UomNameSnapshot = uom.UomName,
                UomFactor = uom.Factor,
                Qty = MoneyMath.RoundQty(it.Qty),
                BaseQty = lineCalc.BaseQty,
                VendorCost = MoneyMath.RoundVnd(it.VendorCost),
                ItemDiscountType = it.ItemDiscountType == DiscountTypes.Percent ? DiscountTypes.Percent : DiscountTypes.Amount,
                ItemDiscountValue = Math.Round(it.ItemDiscountValue, 2, MidpointRounding.AwayFromZero),
                ItemDiscountAmount = lineCalc.ItemDiscountAmount,
                AllocOrderDiscount = lineCalc.AllocOrderDiscount,
                NetGoodsAmount = lineCalc.NetGoodsAmount,
                AllocPurchaseCost = lineCalc.AllocPurchaseCost,
                ActualUnitCost = lineCalc.ActualUnitCost
            });
        }

        foreach (var c in req.Costs)
        {
            db.PurchaseOrderCosts.Add(new PurchaseOrderCost
            {
                PurchaseOrderId = poId,
                CostType = c.CostType.Trim(),
                Description = string.IsNullOrWhiteSpace(c.Description) ? null : c.Description.Trim(),
                Amount = MoneyMath.RoundVnd(c.Amount),
                PaidTo = c.PaidTo == PurchaseCostPaidTo.Supplier ? PurchaseCostPaidTo.Supplier : PurchaseCostPaidTo.Carrier,
                FundAccountId = c.PaidTo == PurchaseCostPaidTo.Carrier ? c.FundAccountId : null
            });
        }
    }

    private static async Task RemoveOrderChildrenAsync(AppDbContext db, long poId, CancellationToken ct)
    {
        var oldItems = await db.PurchaseOrderItems.Where(i => i.PurchaseOrderId == poId).ToListAsync(ct);
        var oldCosts = await db.PurchaseOrderCosts.Where(c => c.PurchaseOrderId == poId).ToListAsync(ct);
        db.PurchaseOrderItems.RemoveRange(oldItems);
        db.PurchaseOrderCosts.RemoveRange(oldCosts);
        await db.SaveChangesAsync(ct);
    }

    private static void ApplyOrderTotals(
        PurchaseOrder po,
        SavePurchaseOrderRequest req,
        PurchaseCalcResult calc,
        DateOnly dueDate,
        DateTimeOffset orderTimestamp,
        string status,
        string paymentStatus,
        decimal paidAmount,
        decimal remainingDebt,
        DateTimeOffset? completedAt)
    {
        po.SupplierId = req.SupplierId;
        po.OrderDate = orderTimestamp;
        po.DueDate = dueDate;
        po.Status = status;
        po.PaymentStatus = paymentStatus;
        po.AllocationMethod = req.AllocationMethod;
        po.SubtotalAfterItemCk = calc.SubtotalAfterItemCk;
        po.OrderDiscountType = req.OrderDiscountType;
        po.OrderDiscountValue = Math.Round(req.OrderDiscountValue, 2, MidpointRounding.AwayFromZero);
        po.OrderDiscountAmount = calc.OrderDiscountAmount;
        po.NetGoodsTotal = calc.NetGoodsTotal;
        po.SupplierCostTotal = calc.SupplierCostTotal;
        po.CarrierCostTotal = calc.CarrierCostTotal;
        po.TotalPayable = calc.TotalPayable;
        po.PaidAmount = paidAmount;
        po.RemainingDebt = remainingDebt;
        po.Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
        po.CompletedAt = completedAt;
    }

    private static Task ApplyStockAndLedgerEffectsAsync(
        AppDbContext db,
        PurchaseOrder po,
        IReadOnlyList<PurchaseOrderItemInput> items,
        PurchaseCalcResult calc,
        Dictionary<long, Product> lockedProducts)
    {
        for (var i = 0; i < items.Count; i++)
        {
            var it = items[i];
            var lineCalc = calc.Lines[i];
            var prod = lockedProducts[it.ProductId];

            var oldHand = prod.OnHandQty;
            var oldAvg = prod.AvgCostPrice;
            var newHand = MoneyMath.RoundQty(oldHand + lineCalc.BaseQty);
            var newAvg = oldHand > 0m && newHand > 0m
                ? MoneyMath.RoundUnitCost(((oldHand * oldAvg) + lineCalc.NetGoodsAmount + lineCalc.AllocPurchaseCost) / newHand)
                : lineCalc.ActualUnitCost;

            prod.OnHandQty = newHand;
            prod.AvgCostPrice = newAvg;

            db.InventoryLedger.Add(new InventoryLedger
            {
                ProductId = prod.Id,
                ChangeType = InventoryChangeTypes.PurchaseIn,
                QtyDelta = lineCalc.BaseQty,
                BalanceAfter = newHand,
                UnitCost = lineCalc.ActualUnitCost,
                RefType = "PURCHASE_ORDER",
                RefId = po.Id,
                RefCode = po.Code,
                CreatedAt = po.OrderDate
            });
        }

        return Task.CompletedTask;
    }

    private static async Task RecordCarrierCostsAsync(
        AppDbContext db,
        PurchaseOrder po,
        IReadOnlyList<PurchaseOrderCostInput> costs,
        Dictionary<long, FundAccount> lockedWallets,
        DateOnly vnDocDate,
        DateTimeOffset orderTimestamp,
        CancellationToken ct)
    {
        foreach (var cost in costs)
        {
            var amt = MoneyMath.RoundVnd(cost.Amount);
            if (cost.PaidTo != PurchaseCostPaidTo.Carrier || amt <= 0m)
                continue;

            var wallet = lockedWallets[cost.FundAccountId!.Value];
            wallet.CurrentBalance = MoneyMath.RoundVnd(wallet.CurrentBalance - amt);
            var txCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashExpense, vnDocDate, ct);

            db.CashTransactions.Add(new CashTransaction
            {
                Code = txCode,
                FundAccountId = wallet.Id,
                TxType = CashTxTypes.Expense,
                Amount = amt,
                BalanceAfter = wallet.CurrentBalance,
                TxDate = orderTimestamp,
                IncludeInPnl = false,
                SegmentScope = SegmentScopes.Shared,
                SourceType = CashSourceTypes.AutoPurchase,
                RefType = "PURCHASE_ORDER",
                RefId = po.Id,
                RefCode = po.Code,
                Note = $"Trả riêng nhà xe ({cost.CostType.Trim()}) cho phiếu {po.Code}"
            });
        }
    }

    private static async Task RecordSupplierPaymentsAsync(
        AppDbContext db,
        PurchaseOrder po,
        string supplierName,
        IReadOnlyList<WalletPaymentInput> payments,
        Dictionary<long, FundAccount> lockedWallets,
        DateOnly vnDocDate,
        DateTimeOffset orderTimestamp,
        CancellationToken ct)
    {
        foreach (var pay in payments)
        {
            var amt = MoneyMath.RoundVnd(pay.Amount);
            if (amt <= 0m) continue;

            var wallet = lockedWallets[pay.FundAccountId];
            wallet.CurrentBalance = MoneyMath.RoundVnd(wallet.CurrentBalance - amt);
            var txCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashExpense, vnDocDate, ct);

            var cashTx = new CashTransaction
            {
                Code = txCode,
                FundAccountId = wallet.Id,
                TxType = CashTxTypes.Expense,
                Amount = amt,
                BalanceAfter = wallet.CurrentBalance,
                TxDate = orderTimestamp,
                IncludeInPnl = false,
                SegmentScope = SegmentScopes.Shared,
                SourceType = CashSourceTypes.AutoPurchase,
                RefType = "PURCHASE_ORDER",
                RefId = po.Id,
                RefCode = po.Code,
                Note = $"Thanh toán nhập hàng {supplierName} ({po.Code})"
            };
            db.CashTransactions.Add(cashTx);
            await db.SaveChangesAsync(ct);

            db.OrderPayments.Add(new OrderPayment
            {
                RefType = "PURCHASE_ORDER",
                RefId = po.Id,
                PaymentPhase = PaymentPhases.Checkout,
                FundAccountId = wallet.Id,
                Amount = amt,
                CashTendered = pay.CashTendered.HasValue ? MoneyMath.RoundVnd(pay.CashTendered.Value) : null,
                PaymentDate = orderTimestamp,
                CashTransactionId = cashTx.Id
            });
        }
    }
}
