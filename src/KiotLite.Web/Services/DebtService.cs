using System.Globalization;
using FluentValidation;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Validators;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Services;

#region DTOs

public sealed record CustomerGroupOptionDto(
    long Id,
    string Code,
    string Name,
    decimal DefaultCreditLimit,
    int DefaultPaymentDays);

public sealed record CustomerListItemDto(
    long Id,
    string Code,
    string Name,
    string? Phone,
    long GroupId,
    string GroupCode,
    string GroupName,
    decimal FixedDiscountPct,
    int CustomPriceCount,
    decimal CreditLimit,
    int DefaultPaymentDays,
    decimal CurrentDebt,
    decimal OverdueDebt,
    int OverdueDays,
    decimal CreditBalance,
    bool IsActive);

public sealed record CustomerCustomPriceDto(
    long Id,
    long ProductId,
    string ProductSku,
    string ProductName,
    long UomId,
    string UomName,
    decimal CustomPrice);

public sealed record CustomerOrderDebtDto(
    long OrderId,
    string Code,
    DateTimeOffset OrderDate,
    DateOnly? DueDate,
    string Status,
    string PaymentStatus,
    decimal OrderTotal,
    decimal PaidAmount,
    decimal RemainingDebt,
    bool IsOverdue,
    int OverdueDays);

public sealed record DebtAllocationLineDto(
    long TargetId,
    string TargetCode,
    decimal AllocatedAmount);

public sealed record DebtPaymentHistoryDto(
    long Id,
    string Code,
    DateTimeOffset PaymentDate,
    string Mode,
    decimal TotalAmount,
    string WalletsSummary,
    string? Note,
    IReadOnlyList<DebtAllocationLineDto> Allocations);

public sealed record CustomerReturnHistoryDto(
    long Id,
    string Code,
    DateTimeOffset ReturnDate,
    string OrderCode,
    string RefundMode,
    decimal TotalReturnAmount);

public sealed record CustomerDetailDto(
    long Id,
    string Code,
    string Name,
    string? Phone,
    string? Address,
    long GroupId,
    string GroupCode,
    string GroupName,
    decimal FixedDiscountPct,
    decimal CreditLimit,
    int DefaultPaymentDays,
    decimal CurrentDebt,
    decimal OverdueDebt,
    int OverdueDays,
    decimal CreditBalance,
    bool IsActive,
    bool IsRetailSystem,
    IReadOnlyList<CustomerCustomPriceDto> CustomPrices,
    IReadOnlyList<CustomerOrderDebtDto> CompletedOrders,
    IReadOnlyList<CustomerOrderDebtDto> OpenDebtOrdersFifo,
    IReadOnlyList<DebtPaymentHistoryDto> PaymentHistory,
    IReadOnlyList<CustomerReturnHistoryDto> ReturnHistory);

public sealed record SaveCustomerRequest(
    string Name,
    string? Phone,
    long GroupId,
    string? Address,
    decimal FixedDiscountPct,
    decimal CreditLimit,
    int DefaultPaymentDays);

public sealed record ManualOrderAllocationInput(long OrderId, decimal Amount);

public sealed record CollectCustomerDebtRequest(
    long CustomerId,
    string Mode,
    IReadOnlyList<WalletPaymentInput> Payments,
    IReadOnlyList<ManualOrderAllocationInput> Allocations,
    string? Note);

public sealed record CollectCustomerDebtResultDto(
    long DebtPaymentId,
    string Code,
    decimal CollectedAmount,
    decimal RemainingCustomerDebt);

public sealed record SupplierListItemDto(
    long Id,
    string Code,
    string Name,
    string? Phone,
    string? Address,
    string? BankInfo,
    int DefaultPaymentDays,
    decimal TotalPurchased,
    decimal CurrentDebt,
    int DueSoonCount,
    int OverdueCount,
    bool IsActive);

public sealed record SupplierPurchaseDebtDto(
    long PurchaseOrderId,
    string Code,
    DateTimeOffset OrderDate,
    DateOnly? DueDate,
    decimal TotalPayable,
    decimal PaidAmount,
    decimal RemainingDebt,
    bool IsOverdue,
    bool IsDueSoon,
    string DueBadge);

public sealed record SupplierDetailDto(
    long Id,
    string Code,
    string Name,
    string? Phone,
    string? Address,
    string? BankInfo,
    int DefaultPaymentDays,
    decimal CurrentDebt,
    bool IsActive,
    IReadOnlyList<SupplierPurchaseDebtDto> OpenDebtOrders,
    IReadOnlyList<DebtPaymentHistoryDto> PaymentHistory);

public sealed record SaveSupplierRequest(
    string Name,
    string? Phone,
    string? Address,
    string? BankInfo,
    int DefaultPaymentDays);

public sealed record ManualPurchaseAllocationInput(long PurchaseOrderId, decimal Amount);

public sealed record PaySupplierDebtRequest(
    long SupplierId,
    IReadOnlyList<ManualPurchaseAllocationInput> Allocations,
    IReadOnlyList<WalletPaymentInput> Payments,
    string? Note);

public sealed record PaySupplierDebtResultDto(
    long DebtPaymentId,
    string Code,
    decimal PaidAmount,
    decimal RemainingSupplierDebt);

public sealed record CustomPriceProductOptionDto(
    long ProductId,
    string Sku,
    string Name,
    IReadOnlyList<CustomPriceUomOptionDto> Uoms);

public sealed record CustomPriceUomOptionDto(
    long UomId,
    string UomName,
    decimal RetailPrice);

#endregion

public sealed class DebtService(
    IDbContextFactory<AppDbContext> dbFactory,
    IValidator<SaveCustomerRequest> saveCustomerValidator,
    IValidator<CollectCustomerDebtRequest> collectDebtValidator,
    IValidator<SaveSupplierRequest> saveSupplierValidator,
    IValidator<PaySupplierDebtRequest> paySupplierValidator)
{
    public async Task<IReadOnlyList<CustomerGroupOptionDto>> GetCustomerGroupsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.CustomerGroups
            .AsNoTracking()
            .Where(g => g.IsActive)
            .OrderBy(g => g.SortOrder)
            .ThenBy(g => g.Id)
            .Select(g => new CustomerGroupOptionDto(g.Id, g.Code, g.Name, g.DefaultCreditLimit, g.DefaultPaymentDays))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CustomPriceProductOptionDto>> GetActiveProductsForCustomPriceAsync(CancellationToken ct = default)
        => await SearchProductsForCustomPriceInternalAsync(null, null, ct);

    public async Task<IReadOnlyList<CustomPriceProductOptionDto>> SearchProductsForCustomPriceAsync(
        string? query,
        int limit = 25,
        CancellationToken ct = default)
        => await SearchProductsForCustomPriceInternalAsync(query, Math.Clamp(limit, 1, 50), ct);

    private async Task<IReadOnlyList<CustomPriceProductOptionDto>> SearchProductsForCustomPriceInternalAsync(
        string? query,
        int? limit,
        CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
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

        IQueryable<Product> orderedQuery = baseQuery
            .AsNoTracking()
            .Include(p => p.Uoms)
            .OrderBy(p => p.Name);

        if (limit.HasValue)
            orderedQuery = orderedQuery.Take(limit.Value);

        var products = await orderedQuery.ToListAsync(ct);
        if (products.Count == 0)
            return [];

        var productIds = products.Select(p => p.Id).ToArray();
        var retailGroupId = await db.CustomerGroups
            .AsNoTracking()
            .Where(g => g.Code == "RETAIL")
            .Select(g => g.Id)
            .FirstOrDefaultAsync(ct);

        var retailPrices = await db.ProductGroupPrices
            .AsNoTracking()
            .Where(gp => gp.CustomerGroupId == retailGroupId && productIds.Contains(gp.ProductId))
            .ToListAsync(ct);

        var priceMap = retailPrices.ToDictionary(gp => (gp.ProductId, gp.UomId), gp => gp.Price);

        return products.Select(p => new CustomPriceProductOptionDto(
            p.Id,
            p.Sku,
            p.Name,
            p.Uoms
                .OrderBy(u => !u.IsBase)
                .ThenBy(u => u.Factor)
                .Select(u => new CustomPriceUomOptionDto(
                    u.Id,
                    u.UomName,
                    priceMap.TryGetValue((p.Id, u.Id), out var rp) ? rp : 0m))
                .ToList()))
            .ToList();
    }

    public async Task<IReadOnlyList<CustomerListItemDto>> ListCustomersAsync(
        string? search = null,
        long? groupId = null,
        string debtFilter = "ALL",
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var trimmed = search?.Trim();

        IQueryable<Customer> query;
        if (!string.IsNullOrEmpty(trimmed))
        {
            var escaped = DbTransactionHelpers.EscapeLikePattern(trimmed);
            query = db.Customers.FromSqlInterpolated($"""
                SELECT c.*
                FROM customers c
                WHERE public.normalize_search_text({escaped}) <> ''
                  AND c.search_text LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!'
                """);
        }
        else
        {
            query = db.Customers;
        }

        query = query
            .AsNoTracking()
            .Include(c => c.Group)
            .Where(c => c.IsActive);

        if (groupId.HasValue)
            query = query.Where(c => c.GroupId == groupId.Value);

        var customers = await query
            .OrderBy(c => c.Id)
            .ToListAsync(ct);

        var customerIds = customers.Select(c => c.Id).ToArray();
        var customPriceCounts = customerIds.Length == 0
            ? new Dictionary<long, int>()
            : await db.CustomerCustomPrices
                .AsNoTracking()
                .Where(cp => customerIds.Contains(cp.CustomerId))
                .GroupBy(cp => cp.CustomerId)
                .Select(g => new { CustomerId = g.Key, Cnt = g.Count() })
                .ToDictionaryAsync(x => x.CustomerId, x => x.Cnt, ct);

        var vnToday = VietnamClock.TodayDate();
        var overdueByCust = customerIds.Length == 0
            ? new Dictionary<long, (decimal OverdueDebt, int MaxDays)>()
            : (await db.SalesOrders
                .AsNoTracking()
                .Where(o => customerIds.Contains(o.CustomerId)
                            && o.Status == DocumentStatuses.Completed
                            && o.RemainingDebt > 0m
                            && o.DueDate != null
                            && o.DueDate < vnToday)
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    CustomerId = g.Key,
                    OverdueDebt = g.Sum(x => x.RemainingDebt),
                    MinDueDate = g.Min(x => x.DueDate!.Value)
                })
                .ToListAsync(ct))
            .ToDictionary(
                x => x.CustomerId,
                x => (x.OverdueDebt, MaxDays: vnToday.DayNumber - x.MinDueDate.DayNumber));

        var list = new List<CustomerListItemDto>(customers.Count);
        foreach (var c in customers)
        {
            var overdueInfo = overdueByCust.TryGetValue(c.Id, out var od)
                ? od
                : (OverdueDebt: 0m, MaxDays: 0);

            if (debtFilter == "DEBT" && c.CurrentDebt <= 0m) continue;
            if (debtFilter == "OVERDUE" && overdueInfo.OverdueDebt <= 0m) continue;
            if (debtFilter == "NEAR_LIMIT" && !(c.CreditLimit > 0m && c.CurrentDebt >= c.CreditLimit * 0.85m)) continue;

            list.Add(new CustomerListItemDto(
                c.Id,
                c.Code,
                c.Name,
                c.Phone,
                c.GroupId,
                c.Group.Code,
                c.Group.Name,
                c.FixedDiscountPct,
                customPriceCounts.GetValueOrDefault(c.Id, 0),
                c.CreditLimit,
                c.DefaultPaymentDays,
                c.CurrentDebt,
                overdueInfo.OverdueDebt,
                overdueInfo.MaxDays,
                c.CreditBalance,
                c.IsActive));
        }

        return list;
    }

    public async Task<CustomerDetailDto?> GetCustomerDetailAsync(long customerId, CancellationToken ct = default)
    {
        const int historyLimit = 50;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var c = await db.Customers
            .AsNoTracking()
            .Include(x => x.Group)
            .Include(x => x.CustomPrices).ThenInclude(cp => cp.Product)
            .Include(x => x.CustomPrices).ThenInclude(cp => cp.Uom)
            .FirstOrDefaultAsync(x => x.Id == customerId, ct);

        if (c is null)
            return null;

        var vnToday = VietnamClock.TodayDate();

        var completedOrders = await db.SalesOrders
            .AsNoTracking()
            .Where(o => o.CustomerId == customerId && o.Status == DocumentStatuses.Completed)
            .OrderByDescending(o => o.OrderDate)
            .ThenByDescending(o => o.Id)
            .Take(historyLimit)
            .Select(o => new
            {
                o.Id,
                o.Code,
                o.OrderDate,
                o.DueDate,
                o.Status,
                o.PaymentStatus,
                o.OrderTotal,
                o.PaidAmount,
                o.RemainingDebt
            })
            .ToListAsync(ct);

        var completedDtos = completedOrders.Select(o =>
        {
            var isOverdue = o.RemainingDebt > 0m && o.DueDate.HasValue && o.DueDate.Value < vnToday;
            var overdueDays = isOverdue ? vnToday.DayNumber - o.DueDate!.Value.DayNumber : 0;
            return new CustomerOrderDebtDto(
                o.Id,
                o.Code,
                o.OrderDate,
                o.DueDate,
                o.Status,
                o.PaymentStatus,
                o.OrderTotal,
                o.PaidAmount,
                o.RemainingDebt,
                isOverdue,
                overdueDays);
        }).ToList();

        // Keep open FIFO debt orders untruncated so FIFO debt collection and overdue KPIs are always 100% exact
        var openDebtRows = await db.SalesOrders
            .AsNoTracking()
            .Where(o => o.CustomerId == customerId && o.Status == DocumentStatuses.Completed && o.RemainingDebt > 0m)
            .OrderBy(o => o.OrderDate)
            .ThenBy(o => o.CreatedAt)
            .ThenBy(o => o.Id)
            .Select(o => new
            {
                o.Id,
                o.Code,
                o.OrderDate,
                o.DueDate,
                o.Status,
                o.PaymentStatus,
                o.OrderTotal,
                o.PaidAmount,
                o.RemainingDebt
            })
            .ToListAsync(ct);

        var openFifo = openDebtRows.Select(o =>
        {
            var isOverdue = o.DueDate.HasValue && o.DueDate.Value < vnToday;
            var overdueDays = isOverdue ? vnToday.DayNumber - o.DueDate!.Value.DayNumber : 0;
            return new CustomerOrderDebtDto(
                o.Id,
                o.Code,
                o.OrderDate,
                o.DueDate,
                o.Status,
                o.PaymentStatus,
                o.OrderTotal,
                o.PaidAmount,
                o.RemainingDebt,
                isOverdue,
                overdueDays);
        }).ToList();

        var overdueDebt = openFifo.Where(x => x.IsOverdue).Sum(x => x.RemainingDebt);
        var maxOverdueDays = openFifo.Where(x => x.IsOverdue).Select(x => x.OverdueDays).DefaultIfEmpty(0).Max();

        var debtPayments = await db.DebtPayments
            .AsNoTracking()
            .Where(dp => dp.PartyType == "CUSTOMER" && dp.PartyId == customerId)
            .Include(dp => dp.Allocations)
            .OrderByDescending(dp => dp.PaymentDate)
            .ThenByDescending(dp => dp.Id)
            .Take(historyLimit)
            .ToListAsync(ct);

        var paymentHistory = await BuildDebtPaymentHistoryAsync(db, debtPayments, isCustomer: true, ct);

        var returns = await db.SalesReturns
            .AsNoTracking()
            .Where(sr => sr.CustomerId == customerId && sr.Status == DocumentStatuses.Completed)
            .Include(sr => sr.SalesOrder)
            .OrderByDescending(sr => sr.ReturnDate)
            .ThenByDescending(sr => sr.Id)
            .Take(historyLimit)
            .Select(sr => new CustomerReturnHistoryDto(
                sr.Id,
                sr.Code,
                sr.ReturnDate,
                sr.SalesOrder.Code,
                sr.RefundMode,
                sr.TotalReturnAmount))
            .ToListAsync(ct);

        return new CustomerDetailDto(
            c.Id,
            c.Code,
            c.Name,
            c.Phone,
            c.Address,
            c.GroupId,
            c.Group.Code,
            c.Group.Name,
            c.FixedDiscountPct,
            c.CreditLimit,
            c.DefaultPaymentDays,
            c.CurrentDebt,
            overdueDebt,
            maxOverdueDays,
            c.CreditBalance,
            c.IsActive,
            c.Code == "KH-LE",
            c.CustomPrices
                .OrderBy(cp => cp.Product.Name)
                .ThenBy(cp => cp.Uom.Factor)
                .Select(cp => new CustomerCustomPriceDto(
                    cp.Id,
                    cp.ProductId,
                    cp.Product.Sku,
                    cp.Product.Name,
                    cp.UomId,
                    cp.Uom.UomName,
                    cp.CustomPrice))
                .ToList(),
            completedDtos,
            openFifo,
            paymentHistory,
            returns);
    }

    public async Task<DomainResult<CustomerListItemDto>> CreateCustomerAsync(
        SaveCustomerRequest req,
        CancellationToken ct = default)
    {
        var vr = await saveCustomerValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<CustomerListItemDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var group = await db.CustomerGroups.FirstOrDefaultAsync(g => g.Id == req.GroupId && g.IsActive, ct);
        if (group is null)
            return DomainResult<CustomerListItemDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy nhóm khách hàng.");

        var isRetail = group.Code == "RETAIL";
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var nextIdHint = (await db.Customers.MaxAsync(c => (long?)c.Id, ct) ?? 0L) + 1L + attempt;
            var code = $"KH-{nextIdHint.ToString("0000", CultureInfo.InvariantCulture)}";
            while (await db.Customers.AnyAsync(c => c.Code == code, ct))
            {
                nextIdHint++;
                code = $"KH-{nextIdHint.ToString("0000", CultureInfo.InvariantCulture)}";
            }

            var customer = new Customer
            {
                Code = code,
                Name = req.Name.Trim(),
                Phone = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim(),
                GroupId = group.Id,
                Address = string.IsNullOrWhiteSpace(req.Address) ? null : req.Address.Trim(),
                FixedDiscountPct = isRetail ? 0m : Math.Round(req.FixedDiscountPct, 2, MidpointRounding.AwayFromZero),
                CreditLimit = isRetail ? 0m : MoneyMath.RoundVnd(req.CreditLimit),
                DefaultPaymentDays = isRetail ? 0 : req.DefaultPaymentDays,
                CurrentDebt = 0m,
                CreditBalance = 0m,
                IsActive = true
            };

            db.Customers.Add(customer);
            try
            {
                await db.SaveChangesAsync(ct);
                return DomainResult<CustomerListItemDto>.Ok(new CustomerListItemDto(
                    customer.Id,
                    customer.Code,
                    customer.Name,
                    customer.Phone,
                    group.Id,
                    group.Code,
                    group.Name,
                    customer.FixedDiscountPct,
                    0,
                    customer.CreditLimit,
                    customer.DefaultPaymentDays,
                    0m,
                    0m,
                    0,
                    0m,
                    true));
            }
            catch (DbUpdateException ex)
            {
                db.Entry(customer).State = EntityState.Detached;
                if (attempt < 2 && ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
                    continue;
                return DbExceptionMapper.FailResult<CustomerListItemDto>(ex);
            }
        }

        return DomainResult<CustomerListItemDto>.Fail(DomainErrorCodes.Conflict, "Không thể tạo mã khách hàng tự động. Vui lòng thử lại.");
    }

    public async Task<DomainResult<bool>> UpdateCustomerAsync(
        long customerId,
        SaveCustomerRequest req,
        CancellationToken ct = default)
    {
        var vr = await saveCustomerValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var customer = await db.Customers
            .FromSqlInterpolated($"SELECT * FROM customers WHERE id = {customerId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);

        if (customer is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy khách hàng.");

        var targetGroup = await db.CustomerGroups.FirstOrDefaultAsync(g => g.Id == req.GroupId && g.IsActive, ct);
        if (targetGroup is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy nhóm khách hàng.");

        if (customer.Code == "KH-LE" && targetGroup.Code != "RETAIL")
        {
            return DomainResult<bool>.Fail(
                DomainErrorCodes.ValidationError,
                "Không thể đổi nhóm của Khách lẻ mặc định.");
        }

        var isRetail = targetGroup.Code == "RETAIL";
        if (isRetail && (customer.CurrentDebt > 0m || customer.CreditBalance > 0m))
        {
            return DomainResult<bool>.Fail(
                DomainErrorCodes.Conflict,
                "Khách hàng đang còn nợ hoặc tiền hàng trả chưa dùng hết, không thể chuyển sang Khách lẻ.");
        }

        customer.Name = req.Name.Trim();
        customer.Phone = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim();
        customer.Address = string.IsNullOrWhiteSpace(req.Address) ? null : req.Address.Trim();
        customer.GroupId = targetGroup.Id;
        customer.FixedDiscountPct = isRetail ? 0m : Math.Round(req.FixedDiscountPct, 2, MidpointRounding.AwayFromZero);
        customer.CreditLimit = isRetail ? 0m : MoneyMath.RoundVnd(req.CreditLimit);
        customer.DefaultPaymentDays = isRetail ? 0 : req.DefaultPaymentDays;

        try
        {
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

    public async Task<DomainResult<bool>> UpdateFixedDiscountAsync(
        long customerId,
        decimal fixedDiscountPct,
        CancellationToken ct = default)
    {
        if (fixedDiscountPct < 0m || fixedDiscountPct > 100m)
            return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "% giảm giá cố định phải trong khoảng 0–100%.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var customer = await db.Customers.Include(c => c.Group).FirstOrDefaultAsync(c => c.Id == customerId, ct);
        if (customer is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy khách hàng.");

        customer.FixedDiscountPct = customer.Group.Code == "RETAIL"
            ? 0m
            : Math.Round(fixedDiscountPct, 2, MidpointRounding.AwayFromZero);
        try
        {
            await db.SaveChangesAsync(ct);
            return DomainResult<bool>.Ok(true);
        }
        catch (DbUpdateException ex)
        {
            return DbExceptionMapper.FailResult<bool>(ex);
        }
    }

    public async Task<DomainResult<bool>> UpsertCustomerCustomPriceAsync(
        long customerId,
        long productId,
        long uomId,
        decimal customPrice,
        CancellationToken ct = default)
    {
        if (customPrice <= 0m || customPrice > ValidationLimits.MaxVnd)
            return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Đơn giá riêng không hợp lệ.");

        var rounded = MoneyMath.RoundVnd(customPrice);
        if (rounded <= 0m)
            return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Đơn giá riêng phải lớn hơn 0đ.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var customer = await db.Customers.Include(c => c.Group).FirstOrDefaultAsync(c => c.Id == customerId, ct);
        if (customer is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy khách hàng.");

        if (customer.Group.Code == "RETAIL")
            return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Khách lẻ không áp dụng bảng giá riêng.");

        var uomValid = await db.ProductUoms
            .AnyAsync(u => u.Id == uomId && u.ProductId == productId && u.AllowSale && u.Product.IsActive, ct);
        if (!uomValid)
            return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Sản phẩm hoặc đơn vị không tồn tại, đã ngừng bán hoặc không cho phép bán.");

        var existing = await db.CustomerCustomPrices
            .FirstOrDefaultAsync(x => x.CustomerId == customerId && x.ProductId == productId && x.UomId == uomId, ct);

        if (existing is null)
        {
            db.CustomerCustomPrices.Add(new CustomerCustomPrice
            {
                CustomerId = customerId,
                ProductId = productId,
                UomId = uomId,
                CustomPrice = rounded
            });
        }
        else
        {
            existing.CustomPrice = rounded;
        }

        try
        {
            await db.SaveChangesAsync(ct);
            return DomainResult<bool>.Ok(true);
        }
        catch (DbUpdateException ex)
        {
            return DbExceptionMapper.FailResult<bool>(ex);
        }
    }

    public async Task<DomainResult<bool>> DeleteCustomerCustomPriceAsync(
        long customerId,
        long customPriceId,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = await db.CustomerCustomPrices
            .FirstOrDefaultAsync(x => x.Id == customPriceId && x.CustomerId == customerId, ct);
        if (row is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy đơn giá riêng.");

        db.CustomerCustomPrices.Remove(row);
        try
        {
            await db.SaveChangesAsync(ct);
            return DomainResult<bool>.Ok(true);
        }
        catch (DbUpdateException ex)
        {
            return DbExceptionMapper.FailResult<bool>(ex);
        }
    }

    public async Task<DomainResult<CollectCustomerDebtResultDto>> CollectCustomerDebtAsync(
        CollectCustomerDebtRequest req,
        CancellationToken ct = default)
    {
        var vr = await collectDebtValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<CollectCustomerDebtResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        var totalCollected = MoneyMath.RoundVnd(req.Payments.Sum(p => MoneyMath.RoundVnd(p.Amount)));
        if (totalCollected <= 0m)
            return DomainResult<CollectCustomerDebtResultDto>.Fail(DomainErrorCodes.ValidationError, "Tổng số tiền thực thu phải lớn hơn 0.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var customer = await db.Customers
            .FromSqlInterpolated($"SELECT * FROM customers WHERE id = {req.CustomerId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);

        if (customer is null)
            return DomainResult<CollectCustomerDebtResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy khách hàng.");

        var openOrders = await db.SalesOrders
            .FromSqlInterpolated($"""
                SELECT * FROM sales_orders
                WHERE customer_id = {req.CustomerId}
                  AND status = 'COMPLETED'
                  AND remaining_debt > 0
                ORDER BY id ASC
                FOR UPDATE
                """)
            .ToListAsync(ct);

        var totalOpenDebt = openOrders.Sum(o => o.RemainingDebt);
        if (totalOpenDebt <= 0m || customer.CurrentDebt <= 0m)
        {
            return DomainResult<CollectCustomerDebtResultDto>.Fail(
                DomainErrorCodes.ValidationError,
                $"Khách hàng {customer.Name} hiện không có đơn nào còn nợ.");
        }

        if (totalCollected > totalOpenDebt || totalCollected > customer.CurrentDebt)
        {
            return DomainResult<CollectCustomerDebtResultDto>.Fail(
                DomainErrorCodes.ValidationError,
                $"Số tiền thu ({FormatHelpers.Vnd(totalCollected)}) không được vượt quá tổng nợ hiện tại ({FormatHelpers.Vnd(Math.Min(totalOpenDebt, customer.CurrentDebt))}).");
        }

        var allocations = new List<(SalesOrder Order, decimal Amount)>();
        if (req.Mode == "FIFO")
        {
            var ordered = openOrders
                .OrderBy(o => o.OrderDate)
                .ThenBy(o => o.CreatedAt)
                .ThenBy(o => o.Id);

            var left = totalCollected;
            foreach (var ord in ordered)
            {
                if (left <= 0m) break;
                var alloc = Math.Min(left, ord.RemainingDebt);
                if (alloc > 0m)
                {
                    allocations.Add((ord, alloc));
                    left -= alloc;
                }
            }
        }
        else
        {
            var orderMap = openOrders.ToDictionary(o => o.Id);
            var seenOrderIds = new HashSet<long>();
            decimal manualSum = 0m;

            foreach (var a in req.Allocations)
            {
                var allocAmt = MoneyMath.RoundVnd(a.Amount);
                if (allocAmt <= 0m) continue;

                if (!seenOrderIds.Add(a.OrderId))
                {
                    return DomainResult<CollectCustomerDebtResultDto>.Fail(
                        DomainErrorCodes.ValidationError,
                        "Không được chọn trùng cùng một đơn hàng khi chia tiền trừ nợ.");
                }

                if (!orderMap.TryGetValue(a.OrderId, out var ord))
                {
                    return DomainResult<CollectCustomerDebtResultDto>.Fail(
                        DomainErrorCodes.ValidationError,
                        "Có đơn hàng không thuộc danh sách đơn đang nợ của khách.");
                }

                if (allocAmt > ord.RemainingDebt)
                {
                    return DomainResult<CollectCustomerDebtResultDto>.Fail(
                        DomainErrorCodes.ValidationError,
                        $"Số tiền trừ nợ cho đơn {ord.Code} ({FormatHelpers.Vnd(allocAmt)}) vượt quá nợ còn lại ({FormatHelpers.Vnd(ord.RemainingDebt)}).");
                }

                allocations.Add((ord, allocAmt));
                manualSum += allocAmt;
            }

            if (manualSum != totalCollected)
            {
                return DomainResult<CollectCustomerDebtResultDto>.Fail(
                    DomainErrorCodes.ValidationError,
                    $"Tổng tiền chia vào các đơn ({FormatHelpers.Vnd(manualSum)}) phải bằng tổng tiền thu ({FormatHelpers.Vnd(totalCollected)}).");
            }
        }

        var wallets = await DbTransactionHelpers.LockFundAccountsAscAsync(
            db, req.Payments.Select(p => p.FundAccountId), ct);

        foreach (var pay in req.Payments)
        {
            if (!wallets.TryGetValue(pay.FundAccountId, out var w) || !w.IsActive)
            {
                return DomainResult<CollectCustomerDebtResultDto>.Fail(
                    DomainErrorCodes.ValidationError,
                    "Ví nhận tiền không tồn tại hoặc đã ngừng sử dụng.");
            }
        }

        var vnToday = VietnamClock.TodayDate();
        var nowUtc = VietnamClock.UtcNow;

        foreach (var pay in req.Payments)
        {
            var amt = MoneyMath.RoundVnd(pay.Amount);
            if (amt <= 0m)
                return DomainResult<CollectCustomerDebtResultDto>.Fail(DomainErrorCodes.ValidationError, "Số tiền thu vào mỗi ví phải lớn hơn 0.");

            if (pay.CashTendered.HasValue && MoneyMath.RoundVnd(pay.CashTendered.Value) < amt)
            {
                return DomainResult<CollectCustomerDebtResultDto>.Fail(
                    DomainErrorCodes.ValidationError,
                    "Tiền khách đưa không được nhỏ hơn số tiền thanh toán.");
            }
        }

        try
        {
            var debtCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.DebtPayment, vnToday, ct);

            var debtPayment = new DebtPayment
            {
                Code = debtCode,
                PartyType = "CUSTOMER",
                PartyId = customer.Id,
                Mode = req.Mode,
                TotalAmount = totalCollected,
                PaymentDate = nowUtc,
                Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()
            };
            db.DebtPayments.Add(debtPayment);
            await db.SaveChangesAsync(ct);

            foreach (var (ord, alloc) in allocations)
            {
                ord.PaidAmount += alloc;
                ord.RemainingDebt = Math.Max(0m, ord.RemainingDebt - alloc);
                ord.PaymentStatus = ord.RemainingDebt == 0m ? PaymentStatuses.Paid : PaymentStatuses.Partial;

                db.DebtPaymentAllocations.Add(new DebtPaymentAllocation
                {
                    DebtPaymentId = debtPayment.Id,
                    TargetType = "SALES_ORDER",
                    TargetId = ord.Id,
                    AllocatedAmount = alloc
                });
            }

            customer.CurrentDebt = Math.Max(0m, customer.CurrentDebt - totalCollected);

            foreach (var pay in req.Payments)
            {
                var amt = MoneyMath.RoundVnd(pay.Amount);
                var wallet = wallets[pay.FundAccountId];
                wallet.CurrentBalance += amt;

                var ptCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashIncome, vnToday, ct);
                var cashTx = new CashTransaction
                {
                    Code = ptCode,
                    FundAccountId = wallet.Id,
                    TxType = CashTxTypes.Income,
                    Amount = amt,
                    BalanceAfter = wallet.CurrentBalance,
                    TxDate = nowUtc,
                    IncludeInPnl = false,
                    SegmentScope = SegmentScopes.Wholesale,
                    SourceType = CashSourceTypes.AutoDebt,
                    RefType = "DEBT_PAYMENT",
                    RefId = debtPayment.Id,
                    RefCode = debtCode,
                    Note = string.IsNullOrWhiteSpace(req.Note)
                        ? $"Thu nợ ({UiTextHelpers.DebtModeLabel(req.Mode)}) {customer.Name} ({customer.Code})"
                        : $"{req.Note.Trim()} — {customer.Name}"
                };
                db.CashTransactions.Add(cashTx);
                await db.SaveChangesAsync(ct);

                db.OrderPayments.Add(new OrderPayment
                {
                    RefType = "DEBT_PAYMENT",
                    RefId = debtPayment.Id,
                    PaymentPhase = PaymentPhases.Checkout,
                    FundAccountId = wallet.Id,
                    Amount = amt,
                    CashTendered = pay.CashTendered.HasValue ? MoneyMath.RoundVnd(pay.CashTendered.Value) : null,
                    PaymentDate = nowUtc,
                    CashTransactionId = cashTx.Id
                });
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<CollectCustomerDebtResultDto>.Ok(new CollectCustomerDebtResultDto(
                debtPayment.Id,
                debtCode,
                totalCollected,
                customer.CurrentDebt));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<CollectCustomerDebtResultDto>(ex);
        }
    }

    public async Task<IReadOnlyList<SupplierListItemDto>> ListSuppliersAsync(
        string? search = null,
        string filter = "ALL",
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var trimmed = search?.Trim();

        IQueryable<Supplier> query;
        if (!string.IsNullOrEmpty(trimmed))
        {
            var escaped = DbTransactionHelpers.EscapeLikePattern(trimmed);
            query = db.Suppliers.FromSqlInterpolated($"""
                SELECT s.*
                FROM suppliers s
                WHERE public.normalize_search_text({escaped}) <> ''
                  AND s.search_text LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!'
                """);
        }
        else
        {
            query = db.Suppliers;
        }

        var suppliers = await query
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Id)
            .ToListAsync(ct);

        var dueSoonDays = await db.StoreSettings
            .AsNoTracking()
            .Where(s => s.Id == 1)
            .Select(s => (int)s.ApDueSoonDays)
            .FirstOrDefaultAsync(ct);
        if (dueSoonDays < 0) dueSoonDays = 2;

        var vnToday = VietnamClock.TodayDate();
        var soonCutoff = vnToday.AddDays(dueSoonDays);

        var supplierIds = suppliers.Select(s => s.Id).ToArray();
        var poStatsBySupplier = supplierIds.Length == 0
            ? new Dictionary<long, (decimal TotalPurchased, int OverdueCount, int DueSoonCount)>()
            : await db.PurchaseOrders
                .AsNoTracking()
                .Where(p => p.Status == DocumentStatuses.Completed && supplierIds.Contains(p.SupplierId))
                .GroupBy(p => p.SupplierId)
                .Select(g => new
                {
                    SupplierId = g.Key,
                    TotalPurchased = g.Sum(x => x.TotalPayable),
                    OverdueCount = g.Sum(x => x.RemainingDebt > 0m && x.DueDate != null && x.DueDate < vnToday ? 1 : 0),
                    DueSoonCount = g.Sum(x => x.RemainingDebt > 0m && x.DueDate != null && x.DueDate >= vnToday && x.DueDate <= soonCutoff ? 1 : 0)
                })
                .ToDictionaryAsync(
                    x => x.SupplierId,
                    x => (x.TotalPurchased, x.OverdueCount, x.DueSoonCount),
                    ct);

        var result = new List<SupplierListItemDto>(suppliers.Count);
        foreach (var s in suppliers)
        {
            var (totalPurchased, overdueCount, dueSoonCount) = poStatsBySupplier.TryGetValue(s.Id, out var st)
                ? st
                : (0m, 0, 0);

            if (filter == "DEBT" && s.CurrentDebt <= 0m) continue;
            if (filter == "DUE_SOON" && dueSoonCount <= 0) continue;
            if (filter == "OVERDUE" && overdueCount <= 0) continue;

            result.Add(new SupplierListItemDto(
                s.Id,
                s.Code,
                s.Name,
                s.Phone,
                s.Address,
                s.BankInfo,
                s.DefaultPaymentDays,
                totalPurchased,
                s.CurrentDebt,
                dueSoonCount,
                overdueCount,
                s.IsActive));
        }

        return result;
    }

    public async Task<SupplierDetailDto?> GetSupplierDetailAsync(long supplierId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var s = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == supplierId, ct);
        if (s is null)
            return null;

        var dueSoonDays = await db.StoreSettings
            .AsNoTracking()
            .Where(st => st.Id == 1)
            .Select(st => (int)st.ApDueSoonDays)
            .FirstOrDefaultAsync(ct);
        if (dueSoonDays < 0) dueSoonDays = 2;

        var vnToday = VietnamClock.TodayDate();
        var soonCutoff = vnToday.AddDays(dueSoonDays);

        var openPos = await db.PurchaseOrders
            .AsNoTracking()
            .Where(p => p.SupplierId == supplierId && p.Status == DocumentStatuses.Completed && p.RemainingDebt > 0m)
            .OrderBy(p => p.DueDate ?? DateOnly.MaxValue)
            .ThenBy(p => p.OrderDate)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);

        var openDtos = openPos.Select(p =>
        {
            var isOverdue = p.DueDate.HasValue && p.DueDate.Value < vnToday;
            var isDueSoon = p.DueDate.HasValue && p.DueDate.Value >= vnToday && p.DueDate.Value <= soonCutoff;
            var badge = isOverdue
                ? $"Quá hạn {vnToday.DayNumber - p.DueDate!.Value.DayNumber} ngày"
                : isDueSoon
                    ? (p.DueDate!.Value == vnToday
                        ? "Đến hạn hôm nay"
                        : $"Sắp đến hạn ({p.DueDate.Value.DayNumber - vnToday.DayNumber} ngày)")
                    : "Trong hạn";

            return new SupplierPurchaseDebtDto(
                p.Id,
                p.Code,
                p.OrderDate,
                p.DueDate,
                p.TotalPayable,
                p.PaidAmount,
                p.RemainingDebt,
                isOverdue,
                isDueSoon,
                badge);
        }).ToList();

        var debtPayments = await db.DebtPayments
            .AsNoTracking()
            .Where(dp => dp.PartyType == "SUPPLIER" && dp.PartyId == supplierId)
            .Include(dp => dp.Allocations)
            .OrderByDescending(dp => dp.PaymentDate)
            .ThenByDescending(dp => dp.Id)
            .Take(50)
            .ToListAsync(ct);

        var history = await BuildDebtPaymentHistoryAsync(db, debtPayments, isCustomer: false, ct);

        return new SupplierDetailDto(
            s.Id,
            s.Code,
            s.Name,
            s.Phone,
            s.Address,
            s.BankInfo,
            s.DefaultPaymentDays,
            s.CurrentDebt,
            s.IsActive,
            openDtos,
            history);
    }

    public async Task<DomainResult<SupplierListItemDto>> CreateSupplierAsync(
        SaveSupplierRequest req,
        CancellationToken ct = default)
    {
        var vr = await saveSupplierValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<SupplierListItemDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var nextIdHint = (await db.Suppliers.MaxAsync(s => (long?)s.Id, ct) ?? 0L) + 1L + attempt;
            var code = $"NCC-{nextIdHint.ToString("000", CultureInfo.InvariantCulture)}";
            while (await db.Suppliers.AnyAsync(s => s.Code == code, ct))
            {
                nextIdHint++;
                code = $"NCC-{nextIdHint.ToString("000", CultureInfo.InvariantCulture)}";
            }

            var sup = new Supplier
            {
                Code = code,
                Name = req.Name.Trim(),
                Phone = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim(),
                Address = string.IsNullOrWhiteSpace(req.Address) ? null : req.Address.Trim(),
                BankInfo = string.IsNullOrWhiteSpace(req.BankInfo) ? null : req.BankInfo.Trim(),
                DefaultPaymentDays = req.DefaultPaymentDays,
                CurrentDebt = 0m,
                IsActive = true
            };

            db.Suppliers.Add(sup);
            try
            {
                await db.SaveChangesAsync(ct);
                return DomainResult<SupplierListItemDto>.Ok(new SupplierListItemDto(
                    sup.Id,
                    sup.Code,
                    sup.Name,
                    sup.Phone,
                    sup.Address,
                    sup.BankInfo,
                    sup.DefaultPaymentDays,
                    0m,
                    0m,
                    0,
                    0,
                    true));
            }
            catch (DbUpdateException ex)
            {
                db.Entry(sup).State = EntityState.Detached;
                if (attempt < 2 && ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
                    continue;
                return DbExceptionMapper.FailResult<SupplierListItemDto>(ex);
            }
        }

        return DomainResult<SupplierListItemDto>.Fail(DomainErrorCodes.Conflict, "Không thể tạo mã nhà cung cấp tự động. Vui lòng thử lại.");
    }

    public async Task<DomainResult<bool>> UpdateSupplierAsync(
        long supplierId,
        SaveSupplierRequest req,
        CancellationToken ct = default)
    {
        var vr = await saveSupplierValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var sup = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == supplierId, ct);
        if (sup is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy nhà cung cấp.");

        sup.Name = req.Name.Trim();
        sup.Phone = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim();
        sup.Address = string.IsNullOrWhiteSpace(req.Address) ? null : req.Address.Trim();
        sup.BankInfo = string.IsNullOrWhiteSpace(req.BankInfo) ? null : req.BankInfo.Trim();
        sup.DefaultPaymentDays = req.DefaultPaymentDays;

        try
        {
            await db.SaveChangesAsync(ct);
            return DomainResult<bool>.Ok(true);
        }
        catch (DbUpdateException ex)
        {
            return DbExceptionMapper.FailResult<bool>(ex);
        }
    }

    public async Task<DomainResult<PaySupplierDebtResultDto>> PaySupplierDebtAsync(
        PaySupplierDebtRequest req,
        CancellationToken ct = default)
    {
        var vr = await paySupplierValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<PaySupplierDebtResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        var totalAllocated = MoneyMath.RoundVnd(req.Allocations.Sum(a => MoneyMath.RoundVnd(a.Amount)));
        var totalPaid = MoneyMath.RoundVnd(req.Payments.Sum(p => MoneyMath.RoundVnd(p.Amount)));
        if (totalAllocated <= 0m || totalPaid <= 0m || totalAllocated != totalPaid)
        {
            return DomainResult<PaySupplierDebtResultDto>.Fail(
                DomainErrorCodes.ValidationError,
                $"Tổng tiền chi qua các ví ({FormatHelpers.Vnd(totalPaid)}) phải bằng tổng tiền trả cho các phiếu nhập ({FormatHelpers.Vnd(totalAllocated)}).");
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var supplier = await db.Suppliers
            .FromSqlInterpolated($"SELECT * FROM suppliers WHERE id = {req.SupplierId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (supplier is null)
            return DomainResult<PaySupplierDebtResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy nhà cung cấp.");

        var openPos = await db.PurchaseOrders
            .FromSqlInterpolated($"""
                SELECT * FROM purchase_orders
                WHERE supplier_id = {req.SupplierId}
                  AND status = 'COMPLETED'
                  AND remaining_debt > 0
                ORDER BY id ASC
                FOR UPDATE
                """)
            .ToListAsync(ct);

        var poMap = openPos.ToDictionary(p => p.Id);
        var seenPoIds = new HashSet<long>();
        var allocations = new List<(PurchaseOrder Po, decimal Amount)>();

        foreach (var item in req.Allocations)
        {
            var amt = MoneyMath.RoundVnd(item.Amount);
            if (amt <= 0m) continue;

            if (!seenPoIds.Add(item.PurchaseOrderId))
            {
                return DomainResult<PaySupplierDebtResultDto>.Fail(
                    DomainErrorCodes.ValidationError,
                    "Không được trùng lặp phiếu nhập trong cùng đợt trả nợ.");
            }

            if (!poMap.TryGetValue(item.PurchaseOrderId, out var po))
            {
                return DomainResult<PaySupplierDebtResultDto>.Fail(
                    DomainErrorCodes.ValidationError,
                    "Có phiếu nhập không hợp lệ hoặc đã hết nợ.");
            }

            if (amt > po.RemainingDebt)
            {
                return DomainResult<PaySupplierDebtResultDto>.Fail(
                    DomainErrorCodes.ValidationError,
                    $"Số tiền trả cho phiếu {po.Code} ({FormatHelpers.Vnd(amt)}) vượt quá nợ còn lại ({FormatHelpers.Vnd(po.RemainingDebt)}).");
            }

            allocations.Add((po, amt));
        }

        if (allocations.Count == 0 || totalPaid > supplier.CurrentDebt)
        {
            return DomainResult<PaySupplierDebtResultDto>.Fail(
                DomainErrorCodes.ValidationError,
                $"Số tiền trả ({FormatHelpers.Vnd(totalPaid)}) không hợp lệ hoặc vượt quá nợ Nhà cung cấp ({FormatHelpers.Vnd(supplier.CurrentDebt)}).");
        }

        var wallets = await DbTransactionHelpers.LockFundAccountsAscAsync(
            db, req.Payments.Select(p => p.FundAccountId), ct);

        foreach (var pay in req.Payments)
        {
            if (!wallets.TryGetValue(pay.FundAccountId, out var w) || !w.IsActive)
            {
                return DomainResult<PaySupplierDebtResultDto>.Fail(
                    DomainErrorCodes.ValidationError,
                    "Ví chi tiền không tồn tại hoặc đã ngừng sử dụng.");
            }
        }

        var vnToday = VietnamClock.TodayDate();
        var nowUtc = VietnamClock.UtcNow;
        try
        {
            var debtCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.DebtPayment, vnToday, ct);

            var debtPayment = new DebtPayment
            {
                Code = debtCode,
                PartyType = "SUPPLIER",
                PartyId = supplier.Id,
                Mode = "MANUAL",
                TotalAmount = totalPaid,
                PaymentDate = nowUtc,
                Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()
            };
            db.DebtPayments.Add(debtPayment);
            await db.SaveChangesAsync(ct);

            foreach (var (po, amt) in allocations)
            {
                po.PaidAmount += amt;
                po.RemainingDebt = Math.Max(0m, po.RemainingDebt - amt);
                po.PaymentStatus = po.RemainingDebt == 0m ? PaymentStatuses.Paid : PaymentStatuses.Partial;

                db.DebtPaymentAllocations.Add(new DebtPaymentAllocation
                {
                    DebtPaymentId = debtPayment.Id,
                    TargetType = "PURCHASE_ORDER",
                    TargetId = po.Id,
                    AllocatedAmount = amt
                });
            }

            supplier.CurrentDebt = Math.Max(0m, supplier.CurrentDebt - totalPaid);

            foreach (var pay in req.Payments)
            {
                var amt = MoneyMath.RoundVnd(pay.Amount);
                if (amt <= 0m) continue;

                var wallet = wallets[pay.FundAccountId];
                wallet.CurrentBalance -= amt;

                var pcCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashExpense, vnToday, ct);
                var cashTx = new CashTransaction
                {
                    Code = pcCode,
                    FundAccountId = wallet.Id,
                    TxType = CashTxTypes.Expense,
                    Amount = amt,
                    BalanceAfter = wallet.CurrentBalance,
                    TxDate = nowUtc,
                    IncludeInPnl = false,
                    SegmentScope = SegmentScopes.Shared,
                    SourceType = CashSourceTypes.AutoDebt,
                    RefType = "DEBT_PAYMENT",
                    RefId = debtPayment.Id,
                    RefCode = debtCode,
                    Note = string.IsNullOrWhiteSpace(req.Note)
                        ? $"Trả nợ Nhà cung cấp {supplier.Name} ({supplier.Code})"
                        : $"{req.Note.Trim()} — {supplier.Name}"
                };
                db.CashTransactions.Add(cashTx);
                await db.SaveChangesAsync(ct);

                db.OrderPayments.Add(new OrderPayment
                {
                    RefType = "DEBT_PAYMENT",
                    RefId = debtPayment.Id,
                    PaymentPhase = PaymentPhases.Checkout,
                    FundAccountId = wallet.Id,
                    Amount = amt,
                    PaymentDate = nowUtc,
                    CashTransactionId = cashTx.Id
                });
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<PaySupplierDebtResultDto>.Ok(new PaySupplierDebtResultDto(
                debtPayment.Id,
                debtCode,
                totalPaid,
                supplier.CurrentDebt));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<PaySupplierDebtResultDto>(ex);
        }
    }

    private static async Task<IReadOnlyList<DebtPaymentHistoryDto>> BuildDebtPaymentHistoryAsync(
        AppDbContext db,
        IReadOnlyList<DebtPayment> debtPayments,
        bool isCustomer,
        CancellationToken ct)
    {
        if (debtPayments.Count == 0)
            return [];

        var dpIds = debtPayments.Select(d => d.Id).ToArray();
        var orderPayments = await db.OrderPayments
            .AsNoTracking()
            .Include(op => op.FundAccount)
            .Where(op => op.RefType == "DEBT_PAYMENT" && dpIds.Contains(op.RefId))
            .ToListAsync(ct);

        var targetIds = debtPayments.SelectMany(d => d.Allocations).Select(a => a.TargetId).Distinct().ToArray();
        Dictionary<long, string> targetCodeMap;
        if (targetIds.Length == 0)
        {
            targetCodeMap = [];
        }
        else if (isCustomer)
        {
            targetCodeMap = await db.SalesOrders
                .AsNoTracking()
                .Where(o => targetIds.Contains(o.Id))
                .ToDictionaryAsync(o => o.Id, o => o.Code, ct);
        }
        else
        {
            targetCodeMap = await db.PurchaseOrders
                .AsNoTracking()
                .Where(p => targetIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.Code, ct);
        }

        var paymentsByDp = orderPayments.GroupBy(op => op.RefId).ToDictionary(g => g.Key, g => g.ToList());

        return debtPayments.Select(dp =>
        {
            var walletsSummary = paymentsByDp.TryGetValue(dp.Id, out var ops) && ops.Count > 0
                ? string.Join(" + ", ops.Select(op => $"{op.FundAccount.Name}: {FormatHelpers.Vnd(op.Amount)}"))
                : "—";

            var allocDtos = dp.Allocations.Select(a => new DebtAllocationLineDto(
                a.TargetId,
                targetCodeMap.TryGetValue(a.TargetId, out var code) ? code : $"#{a.TargetId}",
                a.AllocatedAmount)).ToList();

            return new DebtPaymentHistoryDto(
                dp.Id,
                dp.Code,
                dp.PaymentDate,
                dp.Mode,
                dp.TotalAmount,
                walletsSummary,
                dp.Note,
                allocDtos);
        }).ToList();
    }
}
