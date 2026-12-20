using FluentValidation;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Services;

public static class StockTakeScopeTypes
{
    public const string All = "ALL";
    public const string Location = "LOCATION";
    public const string Custom = "CUSTOM";
}

public sealed record StockTakeSummaryDto(
    long Id,
    string Code,
    string ScopeType,
    string? ScopeLocation,
    DateTimeOffset TakeDate,
    string Status,
    decimal TotalDiffQty,
    decimal TotalDiffValue,
    string? Note);

public sealed record StockTakeProductDto(
    long ProductId,
    string Sku,
    string Name,
    string StorageLocation,
    string BaseUomName,
    decimal OnHandQty,
    decimal ReservedQty,
    decimal AvgCostPrice,
    IReadOnlyList<PurchaseUomOptionDto> Uoms);

public sealed record StockTakeDetailItemDto(
    long ProductId,
    string Sku,
    string Name,
    string StorageLocation,
    string BaseUomName,
    decimal SystemOnHandQty,
    decimal ReservedQty,
    decimal AvgCostPrice,
    long CountedUomId,
    decimal CountedQty,
    decimal ActualBaseQty,
    decimal DiffBaseQty,
    decimal DiffValue,
    string? ReasonNote,
    IReadOnlyList<PurchaseUomOptionDto> Uoms);

public sealed record StockTakeDetailDto(
    long Id,
    string Code,
    string ScopeType,
    string? ScopeLocation,
    DateTimeOffset TakeDate,
    string Status,
    decimal TotalDiffQty,
    decimal TotalDiffValue,
    string? Note,
    IReadOnlyList<StockTakeDetailItemDto> Items);

public sealed record StockTakeItemInput(
    long ProductId,
    long CountedUomId,
    decimal CountedQty,
    string? ReasonNote = null);

public sealed record SaveStockTakeRequest(
    long? Id,
    string ScopeType,
    string? ScopeLocation,
    string? Note,
    IReadOnlyList<StockTakeItemInput> Items);

public sealed record HoldingOrderHintDto(long OrderId, string OrderCode, decimal BaseQty);

public sealed record StockReservedViolationDto(
    long ProductId,
    string ProductSku,
    string ProductName,
    string BaseUomName,
    decimal ActualBaseQty,
    decimal ReservedQty,
    IReadOnlyList<HoldingOrderHintDto> HoldingOrders);

public sealed record StockTakeResultDto(
    long Id,
    string Code,
    string Status,
    decimal TotalDiffQty,
    decimal TotalDiffValue);

public sealed class StockTakeService(
    IDbContextFactory<AppDbContext> dbFactory,
    IValidator<SaveStockTakeRequest> validator)
{
    public async Task<IReadOnlyList<StockTakeSummaryDto>> GetListAsync(int limit = 50, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.StockTakes
            .AsNoTracking()
            .OrderByDescending(s => s.TakeDate)
            .ThenByDescending(s => s.Id)
            .Take(limit)
            .Select(s => new StockTakeSummaryDto(
                s.Id,
                s.Code,
                s.ScopeType,
                s.ScopeLocation,
                s.TakeDate,
                s.Status,
                s.TotalDiffQty,
                s.TotalDiffValue,
                s.Note))
            .ToListAsync(ct);
    }

    public async Task<StockTakeDetailDto?> GetDetailAsync(long id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var st = await db.StockTakes
            .AsNoTracking()
            .Include(s => s.Items).ThenInclude(i => i.Product).ThenInclude(p => p.Uoms)
            .FirstOrDefaultAsync(s => s.Id == id, ct);

        if (st is null)
            return null;

        var isDraft = st.Status == DocumentStatuses.Draft;
        var items = st.Items.OrderBy(i => i.Product.Name).Select(i =>
        {
            var uoms = i.Product.Uoms
                .OrderByDescending(u => u.IsBase)
                .ThenBy(u => u.Factor)
                .Select(u => new PurchaseUomOptionDto(u.Id, u.UomName, u.Factor, u.IsBase, u.IsDefaultPurchase))
                .ToList();
            var baseUomId = uoms.FirstOrDefault(u => u.IsBase)?.Id ?? i.CountedUomId ?? 0L;
            var countedUomId = i.CountedUomId ?? baseUomId;
            var factor = uoms.FirstOrDefault(u => u.Id == countedUomId)?.Factor ?? 1m;
            var sysOnHand = isDraft ? i.Product.OnHandQty : i.SystemOnHandQty;
            var avgCost = isDraft ? i.Product.AvgCostPrice : i.AvgCostSnapshot;
            var actualBase = isDraft ? MoneyMath.RoundQty(i.CountedQty * factor) : i.ActualBaseQty;
            var diffBase = isDraft ? actualBase - sysOnHand : i.DiffBaseQty;
            var diffVal = isDraft ? MoneyMath.RoundVnd(diffBase * avgCost) : i.DiffValue;

            return new StockTakeDetailItemDto(
                i.ProductId,
                i.Product.Sku,
                i.Product.Name,
                string.IsNullOrWhiteSpace(i.Product.StorageLocation) ? "Chưa xếp kệ" : i.Product.StorageLocation!,
                i.Product.BaseUomName,
                sysOnHand,
                i.Product.ReservedQty,
                avgCost,
                countedUomId,
                i.CountedQty,
                actualBase,
                diffBase,
                diffVal,
                i.ReasonNote,
                uoms);
        }).ToList();

        return new StockTakeDetailDto(
            st.Id,
            st.Code,
            st.ScopeType,
            st.ScopeLocation,
            st.TakeDate,
            st.Status,
            isDraft ? items.Sum(x => x.DiffBaseQty) : st.TotalDiffQty,
            isDraft ? items.Sum(x => x.DiffValue) : st.TotalDiffValue,
            st.Note,
            items);
    }

    public async Task<IReadOnlyList<StockTakeProductDto>> LoadProductsForScopeAsync(
        string scopeType,
        string? scopeLocation,
        IReadOnlyList<long>? customProductIds = null,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var query = db.Products
            .AsNoTracking()
            .Where(p => p.IsActive)
            .Include(p => p.Uoms)
            .AsQueryable();

        if (scopeType == StockTakeScopeTypes.Location)
        {
            if (string.IsNullOrWhiteSpace(scopeLocation))
                return [];

            var trimmedLoc = scopeLocation.Trim();
            query = query.Where(p => p.StorageLocation == trimmedLoc);
        }
        else if (scopeType == StockTakeScopeTypes.Custom)
        {
            var ids = (customProductIds ?? []).Distinct().ToArray();
            if (ids.Length == 0)
                return [];
            query = query.Where(p => ids.Contains(p.Id));
        }

        var products = await query.OrderBy(p => p.Name).ToListAsync(ct);
        return MapStockTakeProducts(products);
    }

    public async Task<IReadOnlyList<StockTakeProductDto>> SearchActiveProductsAsync(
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

        return MapStockTakeProducts(products);
    }

    private static List<StockTakeProductDto> MapStockTakeProducts(IReadOnlyList<Product> products) =>
        products.Select(p => new StockTakeProductDto(
            p.Id,
            p.Sku,
            p.Name,
            string.IsNullOrWhiteSpace(p.StorageLocation) ? "Chưa xếp kệ" : p.StorageLocation!,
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

    public async Task<DomainResult<StockTakeResultDto>> SaveDraftAsync(
        SaveStockTakeRequest req,
        CancellationToken ct = default)
    {
        var vr = await validator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<StockTakeResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var prodIds = req.Items.Select(i => i.ProductId).Distinct().ToArray();
        var products = await db.Products.AsNoTracking().Where(p => prodIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != prodIds.Length)
            return DomainResult<StockTakeResultDto>.Fail(DomainErrorCodes.NotFound, "Có sản phẩm trong phiếu kiểm không tồn tại.");

        var uomIds = req.Items.Select(i => i.CountedUomId).Distinct().ToArray();
        var uoms = await db.ProductUoms.AsNoTracking().Where(u => uomIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);
        foreach (var it in req.Items)
        {
            if (!uoms.TryGetValue(it.CountedUomId, out var uom) || uom.ProductId != it.ProductId)
                return DomainResult<StockTakeResultDto>.Fail(DomainErrorCodes.ValidationError, "Đơn vị tính đếm không khớp sản phẩm.");
        }

        var vnToday = VietnamClock.TodayDate();
        var nowUtc = VietnamClock.UtcNow;

        StockTake st;
        if (req.Id.HasValue)
        {
            var foundSt = await db.StockTakes
                .FromSqlInterpolated($"SELECT * FROM stock_takes WHERE id = {req.Id.Value} FOR UPDATE")
                .FirstOrDefaultAsync(ct);
            if (foundSt is null)
                return DomainResult<StockTakeResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy phiếu kiểm kho.");

            st = foundSt;
            if (st.Status != DocumentStatuses.Draft)
            {
                return DomainResult<StockTakeResultDto>.Fail(
                    DomainErrorCodes.ImmutableDocument,
                    $"Phiếu kiểm {st.Code} đang ở trạng thái {UiTextHelpers.DocumentStatusLabel(st.Status)}, không thể sửa.");
            }

            var oldItems = await db.StockTakeItems.Where(i => i.StockTakeId == st.Id).ToListAsync(ct);
            db.StockTakeItems.RemoveRange(oldItems);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.StockTake, vnToday, ct);
            st = new StockTake
            {
                Code = code,
                TakeDate = nowUtc,
                Status = DocumentStatuses.Draft
            };
            db.StockTakes.Add(st);
        }

        decimal totalDiffQty = 0m;
        decimal totalDiffVal = 0m;
        var itemEntities = new List<StockTakeItem>(req.Items.Count);
        foreach (var it in req.Items)
        {
            var prod = products[it.ProductId];
            var uom = uoms[it.CountedUomId];
            var countedQty = MoneyMath.RoundQty(it.CountedQty);
            var actualBase = MoneyMath.RoundQty(countedQty * uom.Factor);
            var diffBase = actualBase - prod.OnHandQty;
            var diffVal = MoneyMath.RoundVnd(diffBase * prod.AvgCostPrice);

            totalDiffQty += diffBase;
            totalDiffVal += diffVal;

            itemEntities.Add(new StockTakeItem
            {
                ProductId = prod.Id,
                CountedUomId = uom.Id,
                CountedQty = countedQty,
                SystemOnHandQty = prod.OnHandQty,
                ActualBaseQty = actualBase,
                DiffBaseQty = diffBase,
                AvgCostSnapshot = prod.AvgCostPrice,
                DiffValue = diffVal,
                ReasonNote = string.IsNullOrWhiteSpace(it.ReasonNote) ? null : it.ReasonNote.Trim()
            });
        }

        st.ScopeType = req.ScopeType;
        st.ScopeLocation = req.ScopeType == StockTakeScopeTypes.Location && !string.IsNullOrWhiteSpace(req.ScopeLocation)
            ? req.ScopeLocation.Trim()
            : null;
        st.TotalDiffQty = totalDiffQty;
        st.TotalDiffValue = totalDiffVal;
        st.Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
        st.Status = DocumentStatuses.Draft;
        try
        {
            await db.SaveChangesAsync(ct);

            foreach (var entity in itemEntities)
            {
                entity.StockTakeId = st.Id;
                db.StockTakeItems.Add(entity);
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<StockTakeResultDto>.Ok(
                new StockTakeResultDto(st.Id, st.Code, st.Status, st.TotalDiffQty, st.TotalDiffValue));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<StockTakeResultDto>(ex);
        }
    }

    public async Task<DomainResult<StockTakeResultDto>> BalanceAsync(
        SaveStockTakeRequest req,
        CancellationToken ct = default)
    {
        var vr = await validator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<StockTakeResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        StockTake st;
        if (req.Id.HasValue)
        {
            var foundSt = await db.StockTakes
                .FromSqlInterpolated($"SELECT * FROM stock_takes WHERE id = {req.Id.Value} FOR UPDATE")
                .FirstOrDefaultAsync(ct);
            if (foundSt is null)
                return DomainResult<StockTakeResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy phiếu kiểm kho.");

            st = foundSt;
            if (st.Status != DocumentStatuses.Draft)
            {
                return DomainResult<StockTakeResultDto>.Fail(
                    DomainErrorCodes.ImmutableDocument,
                    $"Phiếu kiểm {st.Code} đang ở trạng thái {UiTextHelpers.DocumentStatusLabel(st.Status)}, không thể chốt lại.");
            }
        }
        else
        {
            var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.StockTake, VietnamClock.TodayDate(), ct);
            st = new StockTake
            {
                Code = code,
                TakeDate = VietnamClock.UtcNow,
                Status = DocumentStatuses.Draft
            };
            db.StockTakes.Add(st);
        }

        // Lock products ASC (SDD 3.3.3)
        var prodIds = req.Items.Select(i => i.ProductId).Distinct().OrderBy(id => id).ToArray();
        var lockedProducts = await DbTransactionHelpers.LockProductsAscAsync(db, prodIds, ct);
        if (lockedProducts.Count != prodIds.Length)
            return DomainResult<StockTakeResultDto>.Fail(DomainErrorCodes.NotFound, "Có sản phẩm trong phiếu kiểm không tồn tại.");

        var uomIds = req.Items.Select(i => i.CountedUomId).Distinct().ToArray();
        var uoms = await db.ProductUoms.Where(u => uomIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);
        foreach (var it in req.Items)
        {
            if (!uoms.TryGetValue(it.CountedUomId, out var uom) || uom.ProductId != it.ProductId)
                return DomainResult<StockTakeResultDto>.Fail(DomainErrorCodes.ValidationError, "Đơn vị tính đếm không khớp sản phẩm.");
        }

        // Check actual_base_qty >= reserved_qty across ALL lines before updating inventory
        var computed = new List<(StockTakeItemInput Input, Product Prod, ProductUom Uom, decimal ActualBase, decimal DiffBase, decimal DiffVal)>(req.Items.Count);
        var violatedProductIds = new List<long>();

        foreach (var it in req.Items)
        {
            var prod = lockedProducts[it.ProductId];
            var uom = uoms[it.CountedUomId];
            var countedQty = MoneyMath.RoundQty(it.CountedQty);
            var actualBase = MoneyMath.RoundQty(countedQty * uom.Factor);

            if (actualBase < prod.ReservedQty)
                violatedProductIds.Add(prod.Id);

            var diffBase = actualBase - prod.OnHandQty;
            var diffVal = MoneyMath.RoundVnd(diffBase * prod.AvgCostPrice);
            computed.Add((it with { CountedQty = countedQty }, prod, uom, actualBase, diffBase, diffVal));
        }

        if (violatedProductIds.Count > 0)
        {
            var holdingRows = await db.SalesOrderItems
                .AsNoTracking()
                .Where(soi => violatedProductIds.Contains(soi.ProductId) && soi.SalesOrder.Status == DocumentStatuses.Confirmed)
                .Select(soi => new
                {
                    soi.ProductId,
                    soi.SalesOrderId,
                    soi.SalesOrder.Code,
                    soi.BaseQty
                })
                .ToListAsync(ct);

            var violations = computed
                .Where(c => violatedProductIds.Contains(c.Prod.Id))
                .Select(c =>
                {
                    var holds = holdingRows
                        .Where(h => h.ProductId == c.Prod.Id)
                        .GroupBy(h => new { h.SalesOrderId, h.Code })
                        .Select(g => new HoldingOrderHintDto(g.Key.SalesOrderId, g.Key.Code, g.Sum(x => x.BaseQty)))
                        .OrderBy(h => h.OrderCode)
                        .ToList();

                    return new StockReservedViolationDto(
                        c.Prod.Id,
                        c.Prod.Sku,
                        c.Prod.Name,
                        c.Prod.BaseUomName,
                        c.ActualBase,
                        c.Prod.ReservedQty,
                        holds);
                })
                .ToList();

            var first = violations[0];
            var firstHoldText = first.HoldingOrders.Count > 0
                ? $" tại đơn {string.Join(", ", first.HoldingOrders.Select(h => h.OrderCode))}"
                : string.Empty;

            var msg = $"Không thể cân bằng kho: {first.ProductName} có số lượng đếm ({FormatHelpers.Qty(first.ActualBaseQty)} {first.BaseUomName}) thấp hơn hàng đang giữ chỗ ({FormatHelpers.Qty(first.ReservedQty)} {first.BaseUomName}{firstHoldText}). Hãy hủy giữ hàng trước khi cân bằng!";
            return DomainResult<StockTakeResultDto>.Fail(DomainErrorCodes.StockBelowReserved, msg, violations);
        }

        try
        {
            if (st.Id > 0)
            {
                var oldItems = await db.StockTakeItems.Where(i => i.StockTakeId == st.Id).ToListAsync(ct);
                db.StockTakeItems.RemoveRange(oldItems);
                await db.SaveChangesAsync(ct);
            }

            var nowUtc = VietnamClock.UtcNow;
            st.ScopeType = req.ScopeType;
            st.ScopeLocation = req.ScopeType == StockTakeScopeTypes.Location && !string.IsNullOrWhiteSpace(req.ScopeLocation)
                ? req.ScopeLocation.Trim()
                : null;
            st.TotalDiffQty = computed.Sum(c => c.DiffBase);
            st.TotalDiffValue = computed.Sum(c => c.DiffVal);
            st.Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
            st.Status = DocumentStatuses.Balanced;
            st.BalancedAt = nowUtc;
            await db.SaveChangesAsync(ct);

            foreach (var row in computed)
            {
                db.StockTakeItems.Add(new StockTakeItem
                {
                    StockTakeId = st.Id,
                    ProductId = row.Prod.Id,
                    CountedUomId = row.Uom.Id,
                    CountedQty = row.Input.CountedQty,
                    SystemOnHandQty = row.Prod.OnHandQty,
                    ActualBaseQty = row.ActualBase,
                    DiffBaseQty = row.DiffBase,
                    AvgCostSnapshot = row.Prod.AvgCostPrice,
                    DiffValue = row.DiffVal,
                    ReasonNote = string.IsNullOrWhiteSpace(row.Input.ReasonNote) ? null : row.Input.ReasonNote.Trim()
                });

                if (row.DiffBase != 0m)
                {
                    row.Prod.OnHandQty = row.ActualBase;
                    db.InventoryLedger.Add(new InventoryLedger
                    {
                        ProductId = row.Prod.Id,
                        ChangeType = row.DiffBase > 0m ? InventoryChangeTypes.AdjustIn : InventoryChangeTypes.AdjustOut,
                        QtyDelta = row.DiffBase,
                        BalanceAfter = row.ActualBase,
                        UnitCost = row.Prod.AvgCostPrice,
                        RefType = "STOCK_TAKE",
                        RefId = st.Id,
                        RefCode = st.Code
                    });
                }
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<StockTakeResultDto>.Ok(
                new StockTakeResultDto(st.Id, st.Code, st.Status, st.TotalDiffQty, st.TotalDiffValue));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<StockTakeResultDto>(ex);
        }
    }

    public async Task<DomainResult<bool>> CancelAsync(long stockTakeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var st = await db.StockTakes
            .FromSqlInterpolated($"SELECT * FROM stock_takes WHERE id = {stockTakeId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (st is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy phiếu kiểm kho.");

        if (st.Status != DocumentStatuses.Draft)
            return DomainResult<bool>.Fail(DomainErrorCodes.ImmutableDocument, "Chỉ có thể hủy phiếu kiểm kho đang ở trạng thái Đang kiểm.");

        try
        {
            st.Status = DocumentStatuses.Cancelled;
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
}
