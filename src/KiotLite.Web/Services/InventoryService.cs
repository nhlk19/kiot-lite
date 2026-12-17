using FluentValidation;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Validators;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KiotLite.Web.Services;

public sealed record ProductFilterQuery(
    string? Search = null,
    long? CategoryId = null,
    string StockFilter = "ALL",
    string StatusFilter = "ACTIVE");

public sealed record ProductListUomDto(long Id, string UomName, decimal Factor, bool IsBase);

public sealed record ProductListItemDto(
    long Id,
    string Sku,
    string Name,
    string CategoryName,
    string StorageLocation,
    string BaseUomName,
    decimal AvgCostPrice,
    decimal RetailPrice,
    decimal MechanicPrice,
    decimal DealerPrice,
    decimal OnHandQty,
    decimal ReservedQty,
    decimal AvailableQty,
    decimal MinStock,
    decimal? MaxStock,
    bool IsActive,
    string? PrimaryThumbKey,
    string? PrimaryObjectKey,
    IReadOnlyList<ProductListUomDto> Uoms);

public sealed record ReservedOrderRefDto(long OrderId, string OrderCode, string CustomerName, decimal ReservedBaseQty);

public sealed record ProductUomInput(
    long? Id,
    string UomName,
    decimal Factor,
    bool IsBase,
    string? Barcode,
    bool AllowSale,
    bool IsDefaultPurchase,
    Dictionary<long, decimal> GroupPrices);

public sealed record ProductTierInput(
    string UomName,
    decimal MinQty,
    string? TierName,
    string DiscountType,
    decimal DiscountValue,
    long? TargetGroupId);

public sealed record ProductImageInput(
    long? Id,
    string ObjectKey,
    string ThumbnailKey,
    bool IsPrimary,
    int SortOrder);

public sealed record SaveProductRequest(
    long? Id,
    string? Sku,
    string Name,
    long? CategoryId,
    string? StorageLocation,
    string BaseUomName,
    decimal MinStock,
    decimal? MaxStock,
    string? Description,
    IReadOnlyList<ProductUomInput> Uoms,
    IReadOnlyList<ProductTierInput> Tiers,
    IReadOnlyList<ProductImageInput> Images);

public sealed record ProductDetailDto(
    long Id,
    string Sku,
    string Name,
    long? CategoryId,
    string? StorageLocation,
    string BaseUomName,
    decimal OnHandQty,
    decimal ReservedQty,
    decimal AvgCostPrice,
    decimal MinStock,
    decimal? MaxStock,
    string? Description,
    bool IsActive,
    bool HasTransactions,
    IReadOnlyList<ProductUomInput> Uoms,
    IReadOnlyList<ProductTierInput> Tiers,
    IReadOnlyList<ProductImageInput> Images);

public sealed record GlobalSearchProductHit(long Id, string Sku, string Name, string Location, decimal RetailPrice, decimal AvailableQty, string BaseUom);
public sealed record GlobalSearchCustomerHit(long Id, string Code, string Name, string? Phone, decimal CurrentDebt);
public sealed record GlobalSearchOrderHit(long Id, string Code, string CustomerName, decimal OrderTotal);
public sealed record GlobalSearchResult(
    IReadOnlyList<GlobalSearchProductHit> Products,
    IReadOnlyList<GlobalSearchCustomerHit> Customers,
    IReadOnlyList<GlobalSearchOrderHit> Orders);

public sealed class InventoryService(
    IDbContextFactory<AppDbContext> dbFactory,
    IValidator<SaveProductRequest> validator,
    MediaService mediaService)
{
    public async Task<IReadOnlyList<ProductListItemDto>> SearchProductsAsync(
        ProductFilterQuery query,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var trimmed = query.Search?.Trim();

        IQueryable<Product> baseQuery;
        if (!string.IsNullOrEmpty(trimmed))
        {
            var escaped = DbTransactionHelpers.EscapeLikePattern(trimmed);
            baseQuery = db.Products.FromSqlInterpolated($"""
                SELECT p.*
                FROM products p
                WHERE (
                    (public.normalize_search_text({escaped}) <> ''
                     AND p.search_text LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!')
                    OR EXISTS (
                        SELECT 1 FROM product_uoms u
                        WHERE u.product_id = p.id AND u.barcode = {trimmed}
                    )
                )
                ORDER BY p.id DESC
                """);
        }
        else
        {
            baseQuery = db.Products.OrderByDescending(p => p.Id);
        }

        var products = await baseQuery
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Uoms)
            .Include(p => p.Images)
            .ToListAsync(ct);

        var productIds = products.Select(p => p.Id).ToArray();
        var groups = await db.CustomerGroups.AsNoTracking().ToListAsync(ct);
        var retailId = groups.FirstOrDefault(g => g.Code == "RETAIL")?.Id;
        var mechanicId = groups.FirstOrDefault(g => g.Code == "MECHANIC_GARAGE")?.Id;
        var dealerId = groups.FirstOrDefault(g => g.Code == "DEALER_L1")?.Id;

        var groupPrices = productIds.Length == 0
            ? []
            : await db.ProductGroupPrices
                .AsNoTracking()
                .Where(gp => productIds.Contains(gp.ProductId))
                .ToListAsync(ct);

        var list = new List<ProductListItemDto>(products.Count);
        foreach (var p in products)
        {
            if (query.CategoryId.HasValue && p.CategoryId != query.CategoryId.Value) continue;
            if (query.StatusFilter == "ACTIVE" && !p.IsActive) continue;
            if (query.StatusFilter == "INACTIVE" && p.IsActive) continue;

            var avail = p.OnHandQty - p.ReservedQty;
            if (query.StockFilter == "LOW" && avail > p.MinStock) continue;
            if (query.StockFilter == "OVER" && (!p.MaxStock.HasValue || p.OnHandQty < p.MaxStock.Value)) continue;
            if (query.StockFilter == "ZERO" && avail > 0m) continue;
            if (query.StockFilter == "RESERVED" && p.ReservedQty <= 0m) continue;

            var orderedUoms = p.Uoms.OrderByDescending(u => u.IsBase).ThenBy(u => u.Factor).ToList();
            var baseUom = orderedUoms.FirstOrDefault(u => u.IsBase) ?? orderedUoms.FirstOrDefault();

            decimal GetGroupPrice(long? gId) =>
                baseUom is null || !gId.HasValue
                    ? 0m
                    : groupPrices.FirstOrDefault(x => x.ProductId == p.Id && x.UomId == baseUom.Id && x.CustomerGroupId == gId.Value)?.Price ?? 0m;

            var primaryImg = p.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).FirstOrDefault();

            list.Add(new ProductListItemDto(
                p.Id,
                p.Sku,
                p.Name,
                p.Category?.Name ?? "Chưa phân nhóm",
                string.IsNullOrWhiteSpace(p.StorageLocation) ? "Chưa xếp kệ" : p.StorageLocation!,
                p.BaseUomName,
                p.AvgCostPrice,
                GetGroupPrice(retailId),
                GetGroupPrice(mechanicId),
                GetGroupPrice(dealerId),
                p.OnHandQty,
                p.ReservedQty,
                avail,
                p.MinStock,
                p.MaxStock,
                p.IsActive,
                primaryImg?.ThumbnailKey,
                primaryImg?.ObjectKey,
                orderedUoms.Select(u => new ProductListUomDto(u.Id, u.UomName, u.Factor, u.IsBase)).ToList()));
        }

        return list;
    }

    public async Task<GlobalSearchResult> SearchGlobalAsync(string? rawQuery, CancellationToken ct = default)
    {
        var trimmed = rawQuery?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return new GlobalSearchResult([], [], []);

        var escaped = DbTransactionHelpers.EscapeLikePattern(trimmed);
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var matchedProducts = await db.Products
            .FromSqlInterpolated($"""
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
                ORDER BY p.name ASC
                LIMIT 4
                """)
            .AsNoTracking()
            .Include(p => p.Uoms)
            .ToListAsync(ct);

        var retailGroupId = await db.CustomerGroups.AsNoTracking()
            .Where(g => g.Code == "RETAIL")
            .Select(g => (long?)g.Id)
            .FirstOrDefaultAsync(ct);

        var prodIds = matchedProducts.Select(p => p.Id).ToArray();
        var retailPrices = prodIds.Length == 0 || !retailGroupId.HasValue
            ? new Dictionary<long, decimal>()
            : await db.ProductGroupPrices
                .AsNoTracking()
                .Include(gp => gp.Uom)
                .Where(gp => prodIds.Contains(gp.ProductId) && gp.CustomerGroupId == retailGroupId.Value && gp.Uom.IsBase)
                .ToDictionaryAsync(gp => gp.ProductId, gp => gp.Price, ct);

        var productHits = matchedProducts.Select(p => new GlobalSearchProductHit(
            p.Id,
            p.Sku,
            p.Name,
            string.IsNullOrWhiteSpace(p.StorageLocation) ? "Chưa xếp kệ" : p.StorageLocation!,
            retailPrices.GetValueOrDefault(p.Id, 0m),
            p.OnHandQty - p.ReservedQty,
            p.BaseUomName)).ToList();

        var matchedCustomers = await db.Customers
            .FromSqlInterpolated($"""
                SELECT c.*
                FROM customers c
                WHERE c.is_active = TRUE
                  AND public.normalize_search_text({escaped}) <> ''
                  AND c.search_text LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!'
                ORDER BY c.name ASC
                LIMIT 3
                """)
            .AsNoTracking()
            .ToListAsync(ct);

        var customerHits = matchedCustomers.Select(c =>
            new GlobalSearchCustomerHit(c.Id, c.Code, c.Name, c.Phone, c.CurrentDebt)).ToList();

        var matchedOrders = await db.SalesOrders
            .FromSqlInterpolated($"""
                SELECT o.*
                FROM sales_orders o
                JOIN customers c ON c.id = o.customer_id
                WHERE public.normalize_search_text({escaped}) <> ''
                  AND (
                    c.search_text LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!'
                    OR lower(o.code) LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!'
                  )
                ORDER BY o.order_date DESC
                LIMIT 3
                """)
            .AsNoTracking()
            .Include(o => o.Customer)
            .ToListAsync(ct);

        var orderHits = matchedOrders.Select(o =>
            new GlobalSearchOrderHit(o.Id, o.Code, o.Customer.Name, o.OrderTotal)).ToList();

        return new GlobalSearchResult(productHits, customerHits, orderHits);
    }

    public async Task<ProductDetailDto?> GetProductDetailAsync(long id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var p = await db.Products
            .AsNoTracking()
            .Include(x => x.Uoms)
            .Include(x => x.Images)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (p is null)
            return null;

        var hasTx = await HasProductTransactionsInternalAsync(db, id, ct);
        var gpList = await db.ProductGroupPrices.AsNoTracking().Where(x => x.ProductId == id).ToListAsync(ct);
        var tierList = await db.ProductTieredPrices.AsNoTracking().Where(x => x.ProductId == id).OrderBy(x => x.MinQty).ToListAsync(ct);

        var uomLookup = p.Uoms.ToDictionary(u => u.Id, u => u.UomName);

        var uomInputs = p.Uoms
            .OrderByDescending(u => u.IsBase)
            .ThenBy(u => u.Factor)
            .Select(u => new ProductUomInput(
                u.Id,
                u.UomName,
                u.Factor,
                u.IsBase,
                u.Barcode,
                u.AllowSale,
                u.IsDefaultPurchase,
                gpList.Where(g => g.UomId == u.Id).ToDictionary(g => g.CustomerGroupId, g => g.Price)))
            .ToList();

        var tierInputs = tierList
            .Select(t => new ProductTierInput(
                uomLookup.GetValueOrDefault(t.UomId, p.BaseUomName),
                t.MinQty,
                t.TierName,
                t.DiscountType,
                t.DiscountValue,
                t.TargetGroupId))
            .ToList();

        var imageInputs = p.Images
            .OrderByDescending(i => i.IsPrimary)
            .ThenBy(i => i.SortOrder)
            .Select(i => new ProductImageInput(i.Id, i.ObjectKey, i.ThumbnailKey, i.IsPrimary, i.SortOrder))
            .ToList();

        return new ProductDetailDto(
            p.Id,
            p.Sku,
            p.Name,
            p.CategoryId,
            p.StorageLocation,
            p.BaseUomName,
            p.OnHandQty,
            p.ReservedQty,
            p.AvgCostPrice,
            p.MinStock,
            p.MaxStock,
            p.Description,
            p.IsActive,
            hasTx,
            uomInputs,
            tierInputs,
            imageInputs);
    }

    public async Task<IReadOnlyList<ReservedOrderRefDto>> GetReservedOrdersForProductAsync(long productId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.SalesOrderItems
            .AsNoTracking()
            .Where(i => i.ProductId == productId && i.SalesOrder.Status == DocumentStatuses.Confirmed)
            .GroupBy(i => new { i.SalesOrderId, i.SalesOrder.Code, CustomerName = i.SalesOrder.Customer.Name })
            .Select(g => new ReservedOrderRefDto(
                g.Key.SalesOrderId,
                g.Key.Code,
                g.Key.CustomerName,
                g.Sum(x => x.BaseQty)))
            .ToListAsync(ct);
    }

    public async Task<DomainResult<long>> SaveProductAsync(SaveProductRequest req, CancellationToken ct = default)
    {
        var val = await validator.ValidateAsync(req, ct);
        if (!val.IsValid)
            return DomainResult<long>.Fail(DomainErrorCodes.ValidationError, val.Errors[0].ErrorMessage);

        var cleanBaseUom = req.BaseUomName.Trim();
        var effectiveNames = req.Uoms
            .Select(u => (u.IsBase ? cleanBaseUom : u.UomName.Trim()).ToLowerInvariant())
            .ToList();
        if (effectiveNames.Distinct().Count() != effectiveNames.Count)
            return DomainResult<long>.Fail(DomainErrorCodes.ValidationError, "Tên các đơn vị tính trên cùng sản phẩm không được trùng nhau.");

        if (req.Uoms.Count(u => u.IsDefaultPurchase) > 1)
            return DomainResult<long>.Fail(DomainErrorCodes.ValidationError, "Chỉ được chọn tối đa 1 đơn vị nhập mặc định.");

        foreach (var uIn in req.Uoms)
        {
            foreach (var (gId, price) in uIn.GroupPrices)
            {
                if (price < 0m || price > ValidationLimits.MaxVnd)
                    return DomainResult<long>.Fail(DomainErrorCodes.ValidationError, "Giá bán theo nhóm khách không hợp lệ.");
            }
        }

        foreach (var im in req.Images)
        {
            if (!MediaService.IsSafeObjectKey(im.ObjectKey) || !MediaService.IsSafeObjectKey(im.ThumbnailKey))
                return DomainResult<long>.Fail(DomainErrorCodes.ValidationError, "Đường dẫn ảnh sản phẩm không hợp lệ.");
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var attemptResult = await SaveProductOnceAsync(req, cleanBaseUom, ct);
            if (attemptResult.Success)
                return attemptResult;

            if (attemptResult.Error?.Code == DomainErrorCodes.Conflict
                && string.IsNullOrWhiteSpace(req.Sku)
                && !req.Id.HasValue
                && attemptResult.Error.Message.Contains("SKU", StringComparison.OrdinalIgnoreCase)
                && attempt < 2)
            {
                continue;
            }

            return attemptResult;
        }

        return DomainResult<long>.Fail(DomainErrorCodes.Conflict, "Không thể tạo mã SKU tự động. Vui lòng thử lại.");
    }

    private async Task<DomainResult<long>> SaveProductOnceAsync(
        SaveProductRequest req,
        string cleanBaseUom,
        CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        if (req.CategoryId.HasValue)
        {
            var catExists = await db.Categories.AnyAsync(c => c.Id == req.CategoryId.Value, ct);
            if (!catExists)
                return DomainResult<long>.Fail(DomainErrorCodes.NotFound, "Nhóm hàng được chọn không tồn tại.");
        }

        var referencedGroupIds = req.Uoms.SelectMany(u => u.GroupPrices.Keys)
            .Concat(req.Tiers.Where(t => t.TargetGroupId.HasValue).Select(t => t.TargetGroupId!.Value))
            .Distinct()
            .ToArray();
        if (referencedGroupIds.Length > 0)
        {
            var existingGroupCount = await db.CustomerGroups.CountAsync(g => referencedGroupIds.Contains(g.Id), ct);
            if (existingGroupCount != referencedGroupIds.Length)
                return DomainResult<long>.Fail(DomainErrorCodes.ValidationError, "Có nhóm khách hàng trong bảng giá không tồn tại.");
        }

        var requestedSku = req.Sku?.Trim();
        if (!string.IsNullOrWhiteSpace(requestedSku))
        {
            var dupSku = await db.Products.AnyAsync(
                p => p.Sku.ToLower() == requestedSku.ToLower() && (!req.Id.HasValue || p.Id != req.Id.Value),
                ct);
            if (dupSku)
                return DomainResult<long>.Fail(DomainErrorCodes.Conflict, $"Mã SKU \"{requestedSku}\" đã tồn tại!");
        }

        // Validate unique barcodes across all products
        var barcodes = req.Uoms
            .Select(u => u.Barcode?.Trim())
            .Where(b => !string.IsNullOrWhiteSpace(b))
            .Select(b => b!)
            .ToList();

        if (barcodes.Count != barcodes.Distinct(StringComparer.OrdinalIgnoreCase).Count())
            return DomainResult<long>.Fail(DomainErrorCodes.ValidationError, "Mã vạch giữa các ĐVT trên cùng sản phẩm không được trùng.");

        if (barcodes.Count > 0)
        {
            var conflictBarcode = await db.ProductUoms
                .Where(u => u.Barcode != null && barcodes.Contains(u.Barcode) && (!req.Id.HasValue || u.ProductId != req.Id.Value))
                .Select(u => u.Barcode)
                .FirstOrDefaultAsync(ct);
            if (conflictBarcode is not null)
                return DomainResult<long>.Fail(DomainErrorCodes.Conflict, $"Mã vạch \"{conflictBarcode}\" đã được gán cho sản phẩm khác.");
        }

        // Validate no duplicate tier (uomName, targetGroupId, minQty) & valid DiscountType
        var tierKeys = new HashSet<(string Uom, long Group, decimal MinQty)>();
        foreach (var t in req.Tiers)
        {
            if (t.DiscountType is not (TierDiscountTypes.FixedPrice or TierDiscountTypes.PercentOff))
                return DomainResult<long>.Fail(DomainErrorCodes.ValidationError, "Loại giảm giá bậc thang không hợp lệ.");

            var key = (t.UomName.Trim().ToLowerInvariant(), t.TargetGroupId ?? 0L, MoneyMath.RoundQty(t.MinQty));
            if (!tierKeys.Add(key))
                return DomainResult<long>.Fail(DomainErrorCodes.ValidationError, $"Trùng mốc bậc thang SL {t.MinQty:0.##} cho ĐVT {t.UomName}.");
        }

        try
        {
            Product product;
            var isNew = !req.Id.HasValue;

            if (isNew)
            {
                var sku = string.IsNullOrWhiteSpace(requestedSku) ? await GenerateNextSkuAsync(db, ct) : requestedSku;
                product = new Product
                {
                    Sku = sku,
                    Name = req.Name.Trim(),
                    CategoryId = req.CategoryId,
                    StorageLocation = string.IsNullOrWhiteSpace(req.StorageLocation) ? null : req.StorageLocation.Trim(),
                    BaseUomName = cleanBaseUom,
                    OnHandQty = 0m,
                    ReservedQty = 0m,
                    AvgCostPrice = 0m,
                    MinStock = MoneyMath.RoundQty(req.MinStock),
                    MaxStock = req.MaxStock.HasValue ? MoneyMath.RoundQty(req.MaxStock.Value) : null,
                    Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim(),
                    IsActive = true
                };
                db.Products.Add(product);
                await db.SaveChangesAsync(ct);
            }
            else
            {
                var foundProd = await db.Products
                    .FromSqlInterpolated($"SELECT * FROM products WHERE id = {req.Id!.Value} FOR UPDATE")
                    .FirstOrDefaultAsync(ct);
                if (foundProd is null)
                    return DomainResult<long>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy sản phẩm.");

                product = foundProd;
                var hasTx = await HasProductTransactionsInternalAsync(db, product.Id, ct);
                if (hasTx && !string.Equals(product.BaseUomName, cleanBaseUom, StringComparison.Ordinal))
                {
                    return DomainResult<long>.Fail(
                        DomainErrorCodes.ImmutableDocument,
                        "Sản phẩm đã phát sinh giao dịch nên không thể đổi Đơn vị tính cơ sở.");
                }

                if (!string.IsNullOrWhiteSpace(requestedSku))
                    product.Sku = requestedSku;

                product.Name = req.Name.Trim();
                product.CategoryId = req.CategoryId;
                product.StorageLocation = string.IsNullOrWhiteSpace(req.StorageLocation) ? null : req.StorageLocation.Trim();
                if (!hasTx) product.BaseUomName = cleanBaseUom;
                product.MinStock = MoneyMath.RoundQty(req.MinStock);
                product.MaxStock = req.MaxStock.HasValue ? MoneyMath.RoundQty(req.MaxStock.Value) : null;
                product.Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim();
                await db.SaveChangesAsync(ct);
            }

            // Sync UOMs cleanly
            var existingUoms = await db.ProductUoms.Where(u => u.ProductId == product.Id).ToListAsync(ct);
            var existingBaseUom = existingUoms.FirstOrDefault(u => u.IsBase);
            var hasTxExisting = !isNew && existingBaseUom is not null && await HasProductTransactionsInternalAsync(db, product.Id, ct);
            if (hasTxExisting)
            {
                var incomingBase = req.Uoms.First(u => u.IsBase);
                if (incomingBase.Id != existingBaseUom!.Id || !string.Equals(existingBaseUom.UomName, cleanBaseUom, StringComparison.Ordinal))
                {
                    return DomainResult<long>.Fail(
                        DomainErrorCodes.ImmutableDocument,
                        "Sản phẩm đã phát sinh giao dịch nên không thể thay đổi ĐVT cơ sở.");
                }
            }

            var incomingIds = req.Uoms.Where(u => u.Id.HasValue).Select(u => u.Id!.Value).ToHashSet();

            foreach (var oldUom in existingUoms.Where(u => !incomingIds.Contains(u.Id)))
            {
                var uomUsed = await db.SalesOrderItems.AnyAsync(i => i.UomId == oldUom.Id, ct)
                              || await db.PurchaseOrderItems.AnyAsync(i => i.UomId == oldUom.Id, ct)
                              || await db.SalesReturnItems.AnyAsync(i => i.UomId == oldUom.Id, ct)
                              || await db.PurchaseReturnItems.AnyAsync(i => i.UomId == oldUom.Id, ct)
                              || await db.StockTakeItems.AnyAsync(i => i.CountedUomId == oldUom.Id, ct);
                if (uomUsed)
                {
                    return DomainResult<long>.Fail(
                        DomainErrorCodes.ImmutableDocument,
                        $"ĐVT \"{oldUom.UomName}\" đã phát sinh giao dịch, không thể xóa.");
                }
                db.ProductUoms.Remove(oldUom);
            }

            // Temporarily clear unique fields & names on kept rows so UOM swaps never collide with partial/unique indexes
            foreach (var ex in existingUoms.Where(u => incomingIds.Contains(u.Id)))
            {
                ex.Barcode = null;
                ex.IsDefaultPurchase = false;
                if (hasTxExisting && ex.Id == existingBaseUom!.Id)
                    continue;

                ex.IsBase = false;
                var tmpName = $"__tmp_{ex.Id}_{Guid.NewGuid():N}";
                ex.UomName = tmpName.Length > 50 ? tmpName[..50] : tmpName;
            }
            await db.SaveChangesAsync(ct);

            var hasDefaultPurchase = req.Uoms.Any(u => u.IsDefaultPurchase);
            var uomEntityByName = new Dictionary<string, ProductUom>(StringComparer.OrdinalIgnoreCase);

            for (var i = 0; i < req.Uoms.Count; i++)
            {
                var uIn = req.Uoms[i];
                var uName = uIn.IsBase ? cleanBaseUom : uIn.UomName.Trim();
                var isDefPurch = uIn.IsDefaultPurchase || (!hasDefaultPurchase && uIn.IsBase);

                ProductUom uEntity;
                if (uIn.Id.HasValue && existingUoms.FirstOrDefault(x => x.Id == uIn.Id.Value) is { } found)
                {
                    found.UomName = uName;
                    found.Factor = uIn.IsBase ? 1m : MoneyMath.RoundQty(uIn.Factor);
                    found.IsBase = uIn.IsBase;
                    found.Barcode = string.IsNullOrWhiteSpace(uIn.Barcode) ? null : uIn.Barcode.Trim();
                    found.AllowSale = uIn.AllowSale;
                    found.IsDefaultPurchase = isDefPurch;
                    uEntity = found;
                }
                else
                {
                    uEntity = new ProductUom
                    {
                        ProductId = product.Id,
                        UomName = uName,
                        Factor = uIn.IsBase ? 1m : MoneyMath.RoundQty(uIn.Factor),
                        IsBase = uIn.IsBase,
                        Barcode = string.IsNullOrWhiteSpace(uIn.Barcode) ? null : uIn.Barcode.Trim(),
                        AllowSale = uIn.AllowSale,
                        IsDefaultPurchase = isDefPurch
                    };
                    db.ProductUoms.Add(uEntity);
                }

                uomEntityByName[uName] = uEntity;
            }

            await db.SaveChangesAsync(ct);

            // Replace Group Prices & Tiered Prices cleanly
            var oldGroupPrices = await db.ProductGroupPrices.Where(g => g.ProductId == product.Id).ToListAsync(ct);
            db.ProductGroupPrices.RemoveRange(oldGroupPrices);

            var oldTiers = await db.ProductTieredPrices.Where(t => t.ProductId == product.Id).ToListAsync(ct);
            db.ProductTieredPrices.RemoveRange(oldTiers);
            await db.SaveChangesAsync(ct);

            foreach (var uIn in req.Uoms)
            {
                var uName = uIn.IsBase ? cleanBaseUom : uIn.UomName.Trim();
                var uEntity = uomEntityByName[uName];
                foreach (var (groupId, rawPrice) in uIn.GroupPrices)
                {
                    if (rawPrice <= 0m) continue;
                    db.ProductGroupPrices.Add(new ProductGroupPrice
                    {
                        ProductId = product.Id,
                        UomId = uEntity.Id,
                        CustomerGroupId = groupId,
                        Price = MoneyMath.RoundVnd(rawPrice)
                    });
                }
            }

            foreach (var t in req.Tiers)
            {
                if (!uomEntityByName.TryGetValue(t.UomName.Trim(), out var targetUom))
                {
                    return DomainResult<long>.Fail(
                        DomainErrorCodes.ValidationError,
                        $"Đơn vị tính \"{t.UomName}\" trong bảng giá bậc thang không tồn tại trên sản phẩm.");
                }

                db.ProductTieredPrices.Add(new ProductTieredPrice
                {
                    ProductId = product.Id,
                    UomId = targetUom.Id,
                    TargetGroupId = t.TargetGroupId,
                    MinQty = MoneyMath.RoundQty(t.MinQty),
                    TierName = string.IsNullOrWhiteSpace(t.TierName) ? null : t.TierName.Trim(),
                    DiscountType = t.DiscountType == TierDiscountTypes.PercentOff
                        ? TierDiscountTypes.PercentOff
                        : TierDiscountTypes.FixedPrice,
                    DiscountValue = Math.Round(t.DiscountValue, 2, MidpointRounding.AwayFromZero)
                });
            }

            // Sync product images & collect removed keys to clean from MinIO after commit
            var existingImages = await db.ProductImages.Where(im => im.ProductId == product.Id).ToListAsync(ct);
            var keepKeys = req.Images.Select(im => im.ObjectKey).ToHashSet(StringComparer.Ordinal);
            var removedKeys = existingImages
                .Where(ex => !keepKeys.Contains(ex.ObjectKey))
                .SelectMany(ex => new[] { ex.ObjectKey, ex.ThumbnailKey })
                .ToList();

            db.ProductImages.RemoveRange(existingImages);
            await db.SaveChangesAsync(ct);

            var hasPrimary = req.Images.Any(im => im.IsPrimary);
            var primaryAssigned = false;
            for (var idx = 0; idx < req.Images.Count; idx++)
            {
                var im = req.Images[idx];
                var isPrimary = false;
                if (!primaryAssigned && (im.IsPrimary || (!hasPrimary && idx == 0)))
                {
                    isPrimary = true;
                    primaryAssigned = true;
                }

                db.ProductImages.Add(new ProductImage
                {
                    ProductId = product.Id,
                    ObjectKey = im.ObjectKey,
                    ThumbnailKey = im.ThumbnailKey,
                    IsPrimary = isPrimary,
                    SortOrder = idx
                });
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            foreach (var k in removedKeys)
                await mediaService.RemoveObjectQuietlyAsync(k, ct);

            return DomainResult<long>.Ok(product.Id);
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<long>(ex);
        }
    }

    public async Task<DomainResult<bool>> ToggleProductActiveAsync(long productId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, ct);
        if (product is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy sản phẩm.");

        product.IsActive = !product.IsActive;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            return DbExceptionMapper.FailResult<bool>(ex);
        }
        return DomainResult<bool>.Ok(product.IsActive);
    }

    public async Task<IReadOnlyList<string>> GetStorageLocationSuggestionsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var fromCatalog = await db.StorageLocations.AsNoTracking()
            .Where(l => l.IsActive)
            .Select(l => l.Name)
            .ToListAsync(ct);
        var fromProducts = await db.Products.AsNoTracking()
            .Where(p => p.StorageLocation != null && p.StorageLocation != "")
            .Select(p => p.StorageLocation!)
            .Distinct()
            .ToListAsync(ct);

        return fromCatalog.Concat(fromProducts)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x)
            .ToList();
    }

    private static async Task<bool> HasProductTransactionsInternalAsync(AppDbContext db, long productId, CancellationToken ct) =>
        await db.InventoryLedger.AnyAsync(l => l.ProductId == productId, ct)
        || await db.SalesOrderItems.AnyAsync(i => i.ProductId == productId, ct)
        || await db.PurchaseOrderItems.AnyAsync(i => i.ProductId == productId, ct)
        || await db.SalesReturnItems.AnyAsync(i => i.ProductId == productId, ct)
        || await db.PurchaseReturnItems.AnyAsync(i => i.ProductId == productId, ct)
        || await db.StockTakeItems.AnyAsync(i => i.ProductId == productId, ct);

    private static async Task<string> GenerateNextSkuAsync(AppDbContext db, CancellationToken ct)
    {
        var count = await db.Products.CountAsync(ct) + 1;
        while (true)
        {
            var candidate = $"SP-{count:D4}";
            var exists = await db.Products.AnyAsync(p => p.Sku == candidate, ct);
            if (!exists) return candidate;
            count++;
        }
    }
}
