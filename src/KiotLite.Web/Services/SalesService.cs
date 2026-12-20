using FluentValidation;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Validators;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Services;

#region DTOs

public sealed record PosUomOptionDto(
    long Id,
    string UomName,
    decimal Factor,
    bool IsBase,
    string? Barcode,
    bool AllowSale);

public sealed record PosProductHitDto(
    long Id,
    string Sku,
    string Name,
    string StorageLocation,
    string BaseUomName,
    decimal OnHandQty,
    decimal ReservedQty,
    decimal AvailableQty,
    string? PrimaryThumbKey,
    long DefaultSaleUomId,
    decimal ResolvedUnitPrice,
    string PriceRuleType,
    string RuleLabel,
    IReadOnlyList<PosUomOptionDto> SaleUoms);

public sealed record PosCustomerDto(
    long Id,
    string Code,
    string Name,
    string? Phone,
    long GroupId,
    string GroupCode,
    string GroupName,
    decimal FixedDiscountPct,
    decimal CreditLimit,
    int DefaultPaymentDays,
    decimal CurrentDebt,
    decimal CreditBalance,
    decimal OverdueDebt,
    int OverdueDays,
    bool IsRetail);

public sealed record PosCustomerGroupDto(
    long Id,
    string Code,
    string Name,
    decimal DefaultCreditLimit,
    int DefaultPaymentDays);

public sealed record PosWalletOptionDto(
    long Id,
    string Code,
    string Name,
    string AccountType,
    decimal CurrentBalance);

public sealed record PosDraftLineDto(
    long ProductId,
    string ProductSku,
    string ProductName,
    string StorageLocation,
    string BaseUomName,
    string? PrimaryThumbKey,
    decimal OnHandQty,
    decimal ReservedQty,
    decimal AvailableQty,
    long UomId,
    decimal Qty,
    decimal UnitPrice,
    string PriceRuleType,
    string RuleLabel,
    bool IsManualPrice,
    string LineDiscountType,
    decimal LineDiscountValue,
    IReadOnlyList<PosUomOptionDto> SaleUoms);

public sealed record PosLoadedOrderDto(
    long Id,
    string Code,
    string Status,
    long CustomerId,
    DateOnly OrderDate,
    DateOnly? DueDate,
    string OrderDiscountType,
    decimal OrderDiscountValue,
    bool UseCreditBalance,
    string? Note,
    IReadOnlyList<PosDraftLineDto> Lines);

public sealed record PosInitDataDto(
    IReadOnlyList<PosCustomerDto> Customers,
    IReadOnlyList<PosCustomerGroupDto> CustomerGroups,
    IReadOnlyList<PosWalletOptionDto> Wallets,
    IReadOnlyList<PosProductHitDto> QuickProducts,
    string DefaultPrintSize,
    PosLoadedOrderDto? LoadedOrder);

public sealed record SalesOrderItemInput(
    long ProductId,
    long UomId,
    decimal Qty,
    decimal UnitPrice,
    bool IsManualPrice,
    string LineDiscountType = DiscountTypes.Amount,
    decimal LineDiscountValue = 0m);

public sealed record SaveSalesOrderRequest(
    long? Id,
    long CustomerId,
    DateOnly? DueDate,
    string OrderDiscountType,
    decimal OrderDiscountValue,
    bool UseCreditBalance,
    bool IsCreditOverride,
    string? CreditOverrideNote,
    string? Note,
    IReadOnlyList<SalesOrderItemInput> Items,
    IReadOnlyList<WalletPaymentInput> Payments);

public sealed record QuickCreateCustomerRequest(
    string Name,
    string Phone,
    long GroupId,
    string? Address = null);

public sealed record AddOrderDepositRequest(
    long OrderId,
    IReadOnlyList<WalletPaymentInput> Payments);

public sealed record CompleteExistingOrderRequest(
    long OrderId,
    DateOnly? DueDate,
    bool IsCreditOverride,
    string? CreditOverrideNote,
    IReadOnlyList<WalletPaymentInput> Payments);

public sealed record CancelSalesOrderRequest(
    long OrderId,
    long? RefundFundAccountId = null);

public sealed record SalesOrderActionResultDto(
    long Id,
    string Code,
    string Status,
    string PaymentStatus,
    decimal OrderTotal,
    decimal PaidAmount,
    decimal RemainingDebt,
    decimal CreditUsedAmount);

public sealed record CreditViolationDetailsDto(
    decimal CurrentDebt,
    decimal CreditLimit,
    decimal NewDebt,
    decimal ProjectedDebt,
    int OverdueOrderCount,
    decimal OverdueDebt,
    int MaxOverdueDays,
    string ReasonSummary);

public sealed record OrderListFilter(
    string? Search = null,
    long? CustomerGroupId = null,
    string Status = "ALL",
    string PaymentStatus = "ALL",
    DateOnly? FromDate = null,
    DateOnly? ToDate = null);

public sealed record OrderListItemDto(
    long Id,
    string Code,
    long CustomerId,
    string CustomerName,
    string CustomerGroupCode,
    string CustomerGroupName,
    DateTimeOffset OrderDate,
    DateOnly? DueDate,
    string Status,
    string PaymentStatus,
    decimal OrderTotal,
    decimal CreditUsedAmount,
    decimal PaidAmount,
    decimal RemainingDebt,
    bool IsCreditOverride,
    bool HasReturn,
    bool IsOverdue,
    int OverdueDays);

public sealed record OrderListResultDto(
    IReadOnlyList<OrderListItemDto> Orders,
    int TotalCount,
    decimal TotalOrderAmount,
    decimal TotalPaidAmount,
    decimal TotalRemainingDebt);

public sealed record OrderDetailItemDto(
    long Id,
    long ProductId,
    string ProductSku,
    string ProductName,
    long UomId,
    string UomName,
    decimal UomFactor,
    decimal Qty,
    decimal BaseQty,
    decimal UnitPrice,
    string PriceRuleType,
    string RuleLabel,
    bool IsManualPrice,
    string LineDiscountType,
    decimal LineDiscountValue,
    decimal LineDiscountAmount,
    decimal LineTotal,
    decimal CostPriceSnapshot,
    decimal ReturnedBaseQty);

public sealed record OrderDetailPaymentDto(
    long Id,
    string PaymentPhase,
    long FundAccountId,
    string FundAccountName,
    decimal Amount,
    decimal? CashTendered,
    DateTimeOffset PaymentDate);

public sealed record OrderDetailDto(
    long Id,
    string Code,
    long CustomerId,
    string CustomerName,
    string? CustomerPhone,
    string CustomerGroupCode,
    string CustomerGroupName,
    bool IsRetail,
    DateTimeOffset OrderDate,
    DateOnly? DueDate,
    string Status,
    string PaymentStatus,
    decimal SubtotalAmount,
    string OrderDiscountType,
    decimal OrderDiscountValue,
    decimal OrderDiscountAmount,
    decimal CreditUsedAmount,
    decimal OrderTotal,
    decimal PaidAmount,
    decimal RemainingDebt,
    decimal CogsTotal,
    decimal GrossProfit,
    bool IsCreditOverride,
    string? CreditOverrideNote,
    string? Note,
    bool IsOverdue,
    int OverdueDays,
    IReadOnlyList<OrderDetailItemDto> Items,
    IReadOnlyList<OrderDetailPaymentDto> Payments);

public sealed record SalesOrderPrintItemDto(
    int Index,
    string ProductName,
    string UomName,
    decimal Qty,
    decimal UnitPrice,
    decimal LineDiscountAmount,
    decimal LineTotal);

public sealed record SalesOrderPrintPaymentDto(
    string PaymentPhase,
    string FundAccountName,
    decimal Amount);

public sealed record SalesOrderPrintDto(
    long OrderId,
    string Code,
    DateTimeOffset OrderDate,
    string Status,
    string PaymentStatus,
    string CustomerName,
    string? CustomerPhone,
    string? CustomerAddress,
    bool IsRetail,
    decimal SubtotalAmount,
    decimal OrderDiscountAmount,
    decimal CreditUsedAmount,
    decimal OrderTotal,
    decimal PaidAmount,
    decimal RemainingDebt,
    decimal OldDebtSnapshot,
    decimal TotalDebtNow,
    string StoreName,
    string? StorePhone,
    string? StoreAddress,
    string? StoreLogoKey,
    string DefaultPrintSize,
    string? FooterNote,
    string? VietQrBankBin,
    string? VietQrBankName,
    string? VietQrAccountNo,
    string? VietQrAccountName,
    IReadOnlyList<SalesOrderPrintItemDto> Items,
    IReadOnlyList<SalesOrderPrintPaymentDto> Payments);

#endregion

public sealed class SalesService(
    IDbContextFactory<AppDbContext> dbFactory,
    IValidator<SaveSalesOrderRequest> saveValidator,
    IValidator<QuickCreateCustomerRequest> quickCustomerValidator)
{
    public async Task<PosInitDataDto> GetPosInitDataAsync(long? orderId = null, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var vnToday = VietnamClock.TodayDate();

        var settings = await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == 1, ct);
        var groups = await db.CustomerGroups
            .AsNoTracking()
            .Where(g => g.IsActive)
            .OrderBy(g => g.SortOrder)
            .ThenBy(g => g.Id)
            .Select(g => new PosCustomerGroupDto(g.Id, g.Code, g.Name, g.DefaultCreditLimit, g.DefaultPaymentDays))
            .ToListAsync(ct);

        var wallets = await db.FundAccounts
            .AsNoTracking()
            .Where(f => f.IsActive)
            .OrderBy(f => f.AccountType == FundAccountTypes.Cash ? 0 : 1)
            .ThenBy(f => f.Id)
            .Select(f => new PosWalletOptionDto(f.Id, f.Code, f.Name, f.AccountType, f.CurrentBalance))
            .ToListAsync(ct);

        var customers = await LoadPosCustomersAsync(db, null, 60, vnToday, ct);
        var defaultCustId = customers.FirstOrDefault(c => c.Code == "KH-LE")?.Id
                            ?? customers.FirstOrDefault()?.Id
                            ?? 0L;

        PosLoadedOrderDto? loadedOrder = null;
        if (orderId.HasValue && orderId.Value > 0)
        {
            loadedOrder = await LoadPosOrderForEditAsync(db, orderId.Value, ct);
            if (loadedOrder is not null)
            {
                defaultCustId = loadedOrder.CustomerId;
                if (customers.All(c => c.Id != loadedOrder.CustomerId))
                {
                    var extraCust = await LoadPosCustomersByIdsAsync(db, [loadedOrder.CustomerId], vnToday, ct);
                    if (extraCust.Count > 0)
                        customers = [extraCust[0], .. customers];
                }
            }
        }

        var quickProducts = defaultCustId > 0
            ? await SearchPosProductsInternalAsync(db, null, defaultCustId, 4, true, ct)
            : [];

        return new PosInitDataDto(
            Customers: customers,
            CustomerGroups: groups,
            Wallets: wallets,
            QuickProducts: quickProducts,
            DefaultPrintSize: settings?.DefaultPrintSize ?? PrintSizes.A5,
            LoadedOrder: loadedOrder);
    }

    public async Task<IReadOnlyList<PosCustomerDto>> SearchPosCustomersAsync(string? query, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var vnToday = VietnamClock.TodayDate();
        return await LoadPosCustomersAsync(db, query, 30, vnToday, ct);
    }

    public async Task<PosCustomerDto?> GetPosCustomerByIdAsync(long customerId, CancellationToken ct = default)
    {
        if (customerId <= 0)
            return null;

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var vnToday = VietnamClock.TodayDate();
        var entity = await db.Customers
            .AsNoTracking()
            .Where(c => c.Id == customerId && c.IsActive)
            .Include(c => c.Group)
            .FirstOrDefaultAsync(ct);
        if (entity is null)
            return null;

        var mapped = await MapCustomersWithOverdueAsync(db, [entity], vnToday, ct);
        return mapped.FirstOrDefault();
    }

    public async Task<IReadOnlyList<PosProductHitDto>> SearchPosProductsAsync(
        string? query,
        long customerId,
        int limit = 25,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await SearchPosProductsInternalAsync(db, query, customerId, limit, onlyInStock: false, ct);
    }

    public async Task<PosProductHitDto?> FindPosProductByExactCodeAsync(
        string codeOrBarcode,
        long customerId,
        CancellationToken ct = default)
    {
        var trimmed = codeOrBarcode?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var exactProduct = await db.Products
            .AsNoTracking()
            .Where(p => p.IsActive && (
                EF.Functions.ILike(p.Sku, trimmed)
                || p.Uoms.Any(u => u.Barcode == trimmed)))
            .Select(p => p.Id)
            .FirstOrDefaultAsync(ct);

        if (exactProduct == 0)
        {
            var hits = await SearchPosProductsInternalAsync(db, trimmed, customerId, 1, onlyInStock: false, ct);
            return hits.FirstOrDefault();
        }

        var items = await BuildPosProductHitsAsync(db, [exactProduct], customerId, ct);
        return items.FirstOrDefault();
    }

    public async Task<IReadOnlyList<PosDraftLineDto>> RepriceLinesForCustomerAsync(
        long customerId,
        IReadOnlyList<(long ProductId, long UomId, decimal Qty, decimal CurrentPrice, bool IsManualPrice, string DiscountType, decimal DiscountValue)> lines,
        CancellationToken ct = default)
    {
        if (lines.Count == 0)
            return [];

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var productIds = lines.Select(l => l.ProductId).Distinct().ToArray();

        var products = await db.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id) && p.IsActive)
            .Include(p => p.Uoms)
            .Include(p => p.Images)
            .ToDictionaryAsync(p => p.Id, ct);

        var priceMap = await BatchLoadPricingContextAsync(db, customerId, productIds, ct);
        var result = new List<PosDraftLineDto>(lines.Count);

        foreach (var ln in lines)
        {
            if (!products.TryGetValue(ln.ProductId, out var prod))
                continue;

            var saleUoms = prod.Uoms
                .Where(u => u.AllowSale)
                .OrderByDescending(u => u.IsBase)
                .ThenBy(u => u.Factor)
                .Select(u => new PosUomOptionDto(u.Id, u.UomName, u.Factor, u.IsBase, u.Barcode, u.AllowSale))
                .ToList();

            var uomId = saleUoms.Any(u => u.Id == ln.UomId)
                ? ln.UomId
                : (saleUoms.FirstOrDefault()?.Id ?? prod.Uoms.First().Id);

            var resolved = EvaluateFromContext(priceMap, prod.Id, uomId, ln.Qty);
            var unitPrice = ln.IsManualPrice ? MoneyMath.RoundVnd(ln.CurrentPrice) : resolved.UnitPrice;
            var ruleType = ln.IsManualPrice ? PriceRuleTypes.ManualOverride : resolved.PriceRuleType;
            var ruleLabel = ln.IsManualPrice ? "Giá sửa tay" : resolved.RuleLabel;

            var thumbKey = prod.Images
                .OrderByDescending(i => i.IsPrimary)
                .ThenBy(i => i.SortOrder)
                .Select(i => i.ThumbnailKey)
                .FirstOrDefault();

            result.Add(new PosDraftLineDto(
                ProductId: prod.Id,
                ProductSku: prod.Sku,
                ProductName: prod.Name,
                StorageLocation: prod.StorageLocation ?? string.Empty,
                BaseUomName: prod.BaseUomName,
                PrimaryThumbKey: thumbKey,
                OnHandQty: prod.OnHandQty,
                ReservedQty: prod.ReservedQty,
                AvailableQty: Math.Max(0m, prod.OnHandQty - prod.ReservedQty),
                UomId: uomId,
                Qty: ln.Qty,
                UnitPrice: unitPrice,
                PriceRuleType: ruleType,
                RuleLabel: ruleLabel,
                IsManualPrice: ln.IsManualPrice,
                LineDiscountType: ln.DiscountType,
                LineDiscountValue: ln.DiscountValue,
                SaleUoms: saleUoms));
        }

        return result;
    }

    public async Task<DomainResult<PosCustomerDto>> QuickCreateCustomerAsync(
        QuickCreateCustomerRequest req,
        CancellationToken ct = default)
    {
        var vr = await quickCustomerValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<PosCustomerDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var group = await db.CustomerGroups
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == req.GroupId && g.IsActive, ct);
        if (group is null)
            return DomainResult<PosCustomerDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy nhóm khách hàng.");

        var cleanPhone = req.Phone.Trim();
        var duplicatePhone = await db.Customers
            .AsNoTracking()
            .AnyAsync(c => c.Phone == cleanPhone, ct);
        if (duplicatePhone)
            return DomainResult<PosCustomerDto>.Fail(DomainErrorCodes.Conflict, $"Số điện thoại {cleanPhone} đã tồn tại.");

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var nextIdSeed = (await db.Customers.MaxAsync(c => (long?)c.Id, ct) ?? 0L) + 1L + attempt;
            var code = $"KH-{nextIdSeed:D4}";
            while (await db.Customers.AnyAsync(c => c.Code == code, ct))
            {
                nextIdSeed++;
                code = $"KH-{nextIdSeed:D4}";
            }

            var customer = new Customer
            {
                Code = code,
                Name = req.Name.Trim(),
                Phone = cleanPhone,
                GroupId = group.Id,
                Address = string.IsNullOrWhiteSpace(req.Address) ? null : req.Address.Trim(),
                FixedDiscountPct = 0m,
                CreditLimit = group.DefaultCreditLimit,
                DefaultPaymentDays = group.DefaultPaymentDays,
                CurrentDebt = 0m,
                CreditBalance = 0m,
                IsActive = true
            };

            db.Customers.Add(customer);
            try
            {
                await db.SaveChangesAsync(ct);

                return DomainResult<PosCustomerDto>.Ok(new PosCustomerDto(
                    customer.Id,
                    customer.Code,
                    customer.Name,
                    customer.Phone,
                    group.Id,
                    group.Code,
                    group.Name,
                    customer.FixedDiscountPct,
                    customer.CreditLimit,
                    customer.DefaultPaymentDays,
                    0m,
                    0m,
                    0m,
                    0,
                    group.Code == "RETAIL"));
            }
            catch (DbUpdateException ex)
            {
                db.Entry(customer).State = EntityState.Detached;
                if (attempt < 2 && ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
                    continue;
                return DbExceptionMapper.FailResult<PosCustomerDto>(ex);
            }
        }

        return DomainResult<PosCustomerDto>.Fail(DomainErrorCodes.Conflict, "Không thể tạo mã khách hàng tự động. Vui lòng thử lại.");
    }

    public async Task<DomainResult<SalesOrderActionResultDto>> SaveDraftAsync(
        SaveSalesOrderRequest req,
        CancellationToken ct = default)
    {
        var vr = await saveValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var customer = await db.Customers
            .Include(c => c.Group)
            .FirstOrDefaultAsync(c => c.Id == req.CustomerId && c.IsActive, ct);
        if (customer is null)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy khách hàng.");

        var prepared = await PrepareOrderCalculationAsync(db, customer, req, ct);
        if (!prepared.Success)
            return DomainResult<SalesOrderActionResultDto>.Fail(prepared.Error!.Code, prepared.Error.Message, prepared.Error.Details);

        var calc = prepared.Data!;
        var vnToday = VietnamClock.TodayDate();
        var nowUtc = DateTimeOffset.UtcNow;

        SalesOrder order;
        if (req.Id.HasValue)
        {
            var existing = await db.SalesOrders
                .FromSqlInterpolated($"SELECT * FROM sales_orders WHERE id = {req.Id.Value} FOR UPDATE")
                .FirstOrDefaultAsync(ct);
            if (existing is null)
                return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy đơn hàng.");

            if (existing.Status != DocumentStatuses.Draft)
            {
                return DomainResult<SalesOrderActionResultDto>.Fail(
                    DomainErrorCodes.ImmutableDocument,
                    $"Đơn {existing.Code} không ở trạng thái Nháp nên không thể lưu nháp.");
            }

            order = existing;
            await db.SalesOrderItems.Where(i => i.SalesOrderId == order.Id).ExecuteDeleteAsync(ct);
        }
        else
        {
            var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.SalesOrder, vnToday, ct);
            order = new SalesOrder
            {
                Code = code,
                OrderDate = nowUtc
            };
            db.SalesOrders.Add(order);
        }

        var isRetail = customer.Group.Code == "RETAIL";
        var creditUsed = (!isRetail && req.UseCreditBalance && customer.CreditBalance > 0m)
            ? Math.Min(calc.OrderTotal, customer.CreditBalance)
            : 0m;

        order.CustomerId = customer.Id;
        order.CustomerGroupIdSnapshot = customer.GroupId;
        order.DueDate = isRetail ? null : (req.DueDate ?? vnToday.AddDays(customer.DefaultPaymentDays));
        order.Status = DocumentStatuses.Draft;
        order.PaymentStatus = PaymentStatuses.Unpaid;
        order.SubtotalAmount = calc.Subtotal;
        order.OrderDiscountType = req.OrderDiscountType;
        order.OrderDiscountValue = Math.Round(req.OrderDiscountValue, 2, MidpointRounding.AwayFromZero);
        order.OrderDiscountAmount = calc.OrderDiscountAmount;
        order.CreditUsedAmount = creditUsed;
        order.OrderTotal = calc.OrderTotal;
        order.PaidAmount = 0m;
        order.RemainingDebt = Math.Max(0m, calc.OrderTotal - creditUsed);
        order.IsCreditOverride = false;
        order.CreditOverrideNote = null;
        order.Note = NormalizeNote(req.Note);

        try
        {
            await db.SaveChangesAsync(ct);
            InsertOrderItems(db, order.Id, calc.Lines);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<SalesOrderActionResultDto>.Ok(ToActionResult(order));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<SalesOrderActionResultDto>(ex);
        }
    }

    public async Task<DomainResult<SalesOrderActionResultDto>> ConfirmAsync(
        SaveSalesOrderRequest req,
        CancellationToken ct = default)
    {
        var vr = await saveValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var vnToday = VietnamClock.TodayDate();
        var nowUtc = DateTimeOffset.UtcNow;

        var customer = await LockCustomerAsync(db, req.CustomerId, ct);
        if (customer is null || !customer.IsActive)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy khách hàng đang hoạt động.");

        SalesOrder order;
        if (req.Id.HasValue)
        {
            var existing = await db.SalesOrders
                .FromSqlInterpolated($"SELECT * FROM sales_orders WHERE id = {req.Id.Value} FOR UPDATE")
                .FirstOrDefaultAsync(ct);
            if (existing is null)
                return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy đơn hàng.");

            if (existing.Status != DocumentStatuses.Draft)
            {
                return DomainResult<SalesOrderActionResultDto>.Fail(
                    DomainErrorCodes.ImmutableDocument,
                    $"Chỉ đơn Nháp mới được chuyển sang Giữ hàng (hiện tại: {UiTextHelpers.DocumentStatusLabel(existing.Status)}).");
            }

            order = existing;
            await db.SalesOrderItems.Where(i => i.SalesOrderId == order.Id).ExecuteDeleteAsync(ct);
        }
        else
        {
            var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.SalesOrder, vnToday, ct);
            order = new SalesOrder
            {
                Code = code,
                OrderDate = nowUtc
            };
            db.SalesOrders.Add(order);
        }

        var prepared = await PrepareOrderCalculationAsync(db, customer, req, ct);
        if (!prepared.Success)
            return DomainResult<SalesOrderActionResultDto>.Fail(prepared.Error!.Code, prepared.Error.Message, prepared.Error.Details);

        var calc = prepared.Data!;
        var productIds = calc.Lines.Select(l => l.ProductId).Distinct().OrderBy(id => id).ToArray();
        var lockedProducts = await DbTransactionHelpers.LockProductsAscAsync(db, productIds, ct);

        var stockCheck = ValidateAndReserveProducts(calc.Lines, lockedProducts);
        if (!stockCheck.Success)
            return DomainResult<SalesOrderActionResultDto>.Fail(stockCheck.Error!.Code, stockCheck.Error.Message, stockCheck.Error.Details);

        var isRetail = customer.Group.Code == "RETAIL";
        var creditUsed = (!isRetail && req.UseCreditBalance && customer.CreditBalance > 0m)
            ? Math.Min(calc.OrderTotal, customer.CreditBalance)
            : 0m;

        var depositPaid = req.Payments.Sum(p => MoneyMath.RoundVnd(p.Amount));
        var netPayableAfterCredit = Math.Max(0m, calc.OrderTotal - creditUsed);
        if (depositPaid > netPayableAfterCredit)
        {
            return DomainResult<SalesOrderActionResultDto>.Fail(
                DomainErrorCodes.ValidationError,
                $"Tiền đặt cọc ({FormatHelpers.Vnd(depositPaid)}) không được vượt quá số tiền cần thanh toán ({FormatHelpers.Vnd(netPayableAfterCredit)}).");
        }

        var newDebtOnOrder = Math.Max(0m, netPayableAfterCredit - depositPaid);
        if (!isRetail && newDebtOnOrder > 0m)
        {
            var creditViolation = await CheckWholesaleCreditAsync(db, customer, newDebtOnOrder, vnToday, ct);
            if (creditViolation is not null && !req.IsCreditOverride)
            {
                return DomainResult<SalesOrderActionResultDto>.Fail(
                    DomainErrorCodes.CreditLimitOrOverdue,
                    creditViolation.ReasonSummary,
                    creditViolation);
            }
        }

        order.CustomerId = customer.Id;
        order.CustomerGroupIdSnapshot = customer.GroupId;
        order.DueDate = isRetail ? null : (req.DueDate ?? vnToday.AddDays(customer.DefaultPaymentDays));
        order.Status = DocumentStatuses.Confirmed;
        order.ConfirmedAt = nowUtc;
        order.SubtotalAmount = calc.Subtotal;
        order.OrderDiscountType = req.OrderDiscountType;
        order.OrderDiscountValue = Math.Round(req.OrderDiscountValue, 2, MidpointRounding.AwayFromZero);
        order.OrderDiscountAmount = calc.OrderDiscountAmount;
        order.CreditUsedAmount = creditUsed;
        order.OrderTotal = calc.OrderTotal;
        order.PaidAmount = depositPaid;
        order.RemainingDebt = newDebtOnOrder;
        order.PaymentStatus = ResolvePaymentStatus(depositPaid, newDebtOnOrder);
        order.IsCreditOverride = req.IsCreditOverride;
        order.CreditOverrideNote = req.IsCreditOverride ? NormalizeNote(req.CreditOverrideNote) : null;
        order.Note = NormalizeNote(req.Note);

        try
        {
            await db.SaveChangesAsync(ct);
            InsertOrderItems(db, order.Id, calc.Lines);

            if (depositPaid > 0m)
            {
                var payResult = await RecordOrderPaymentsAsync(
                    db,
                    order,
                    req.Payments,
                    PaymentPhases.Deposit,
                    isRetail ? SegmentScopes.Retail : SegmentScopes.Wholesale,
                    customer.Name,
                    vnToday,
                    nowUtc,
                    ct);
                if (!payResult.Success)
                    return DomainResult<SalesOrderActionResultDto>.Fail(payResult.Error!.Code, payResult.Error.Message);
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<SalesOrderActionResultDto>.Ok(ToActionResult(order));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<SalesOrderActionResultDto>(ex);
        }
    }

    public async Task<DomainResult<SalesOrderActionResultDto>> AddDepositAsync(
        AddOrderDepositRequest req,
        CancellationToken ct = default)
    {
        if (req.Payments.Count == 0)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, "Vui lòng nhập số tiền đặt cọc lớn hơn 0.");

        foreach (var p in req.Payments)
        {
            var amt = MoneyMath.RoundVnd(p.Amount);
            if (p.FundAccountId <= 0 || amt <= 0m || amt > ValidationLimits.MaxVnd)
                return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, "Vui lòng nhập số tiền đặt cọc lớn hơn 0.");
            if (p.CashTendered.HasValue && MoneyMath.RoundVnd(p.CashTendered.Value) < amt)
                return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, "Tiền khách đưa không được nhỏ hơn tiền thu.");
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var order = await db.SalesOrders
            .FromSqlInterpolated($"SELECT * FROM sales_orders WHERE id = {req.OrderId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (order is null)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy đơn hàng.");

        if (order.Status != DocumentStatuses.Confirmed)
        {
            return DomainResult<SalesOrderActionResultDto>.Fail(
                DomainErrorCodes.ImmutableDocument,
                "Chỉ đơn đang Giữ hàng mới được thu thêm tiền đặt cọc.");
        }

        var customer = await db.Customers
            .AsNoTracking()
            .Include(c => c.Group)
            .FirstAsync(c => c.Id == order.CustomerId, ct);

        var addTotal = req.Payments.Sum(p => MoneyMath.RoundVnd(p.Amount));
        if (addTotal <= 0m)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, "Tổng tiền đặt cọc phải lớn hơn 0.");

        if (addTotal > order.RemainingDebt)
        {
            return DomainResult<SalesOrderActionResultDto>.Fail(
                DomainErrorCodes.ValidationError,
                $"Số tiền cọc thu thêm ({FormatHelpers.Vnd(addTotal)}) vượt quá số còn thiếu ({FormatHelpers.Vnd(order.RemainingDebt)}).");
        }

        var vnToday = VietnamClock.TodayDate();
        var nowUtc = DateTimeOffset.UtcNow;

        order.PaidAmount = MoneyMath.RoundVnd(order.PaidAmount + addTotal);
        order.RemainingDebt = Math.Max(0m, MoneyMath.RoundVnd(order.OrderTotal - order.CreditUsedAmount - order.PaidAmount));
        order.PaymentStatus = ResolvePaymentStatus(order.PaidAmount, order.RemainingDebt);

        try
        {
            var payResult = await RecordOrderPaymentsAsync(
                db,
                order,
                req.Payments,
                PaymentPhases.Deposit,
                customer.Group.Code == "RETAIL" ? SegmentScopes.Retail : SegmentScopes.Wholesale,
                customer.Name,
                vnToday,
                nowUtc,
                ct);
            if (!payResult.Success)
                return DomainResult<SalesOrderActionResultDto>.Fail(payResult.Error!.Code, payResult.Error.Message);

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<SalesOrderActionResultDto>.Ok(ToActionResult(order));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<SalesOrderActionResultDto>(ex);
        }
    }

    public async Task<DomainResult<SalesOrderActionResultDto>> CompleteAsync(
        SaveSalesOrderRequest req,
        CancellationToken ct = default)
    {
        var vr = await saveValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var vnToday = VietnamClock.TodayDate();
        var nowUtc = DateTimeOffset.UtcNow;

        var customer = await LockCustomerAsync(db, req.CustomerId, ct);
        if (customer is null || !customer.IsActive)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy khách hàng đang hoạt động.");

        SalesOrder order;
        var wasConfirmed = false;
        if (req.Id.HasValue)
        {
            var existing = await db.SalesOrders
                .FromSqlInterpolated($"SELECT * FROM sales_orders WHERE id = {req.Id.Value} FOR UPDATE")
                .FirstOrDefaultAsync(ct);
            if (existing is null)
                return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy đơn hàng.");

            if (existing.Status != DocumentStatuses.Draft)
            {
                return DomainResult<SalesOrderActionResultDto>.Fail(
                    DomainErrorCodes.ImmutableDocument,
                    $"Đơn {existing.Code} không ở trạng thái Nháp để chỉnh sửa tại quầy.");
            }

            order = existing;
            await db.SalesOrderItems.Where(i => i.SalesOrderId == order.Id).ExecuteDeleteAsync(ct);
        }
        else
        {
            var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.SalesOrder, vnToday, ct);
            order = new SalesOrder
            {
                Code = code,
                OrderDate = nowUtc
            };
            db.SalesOrders.Add(order);
        }

        var prepared = await PrepareOrderCalculationAsync(db, customer, req, ct);
        if (!prepared.Success)
            return DomainResult<SalesOrderActionResultDto>.Fail(prepared.Error!.Code, prepared.Error.Message, prepared.Error.Details);

        var calc = prepared.Data!;
        var productIds = calc.Lines.Select(l => l.ProductId).Distinct().OrderBy(id => id).ToArray();
        var lockedProducts = await DbTransactionHelpers.LockProductsAscAsync(db, productIds, ct);

        var isRetail = customer.Group.Code == "RETAIL";
        var creditUsed = (!isRetail && req.UseCreditBalance && customer.CreditBalance > 0m)
            ? Math.Min(calc.OrderTotal, customer.CreditBalance)
            : 0m;

        order.CustomerId = customer.Id;
        order.CustomerGroupIdSnapshot = customer.GroupId;
        order.DueDate = req.DueDate;
        order.SubtotalAmount = calc.Subtotal;
        order.OrderDiscountType = req.OrderDiscountType;
        order.OrderDiscountValue = Math.Round(req.OrderDiscountValue, 2, MidpointRounding.AwayFromZero);
        order.OrderDiscountAmount = calc.OrderDiscountAmount;
        order.CreditUsedAmount = creditUsed;
        order.OrderTotal = calc.OrderTotal;
        order.Note = NormalizeNote(req.Note);

        try
        {
            await db.SaveChangesAsync(ct);
            var insertedItems = InsertOrderItems(db, order.Id, calc.Lines);

            var finalizeResult = await FinalizeOrderCompletionAsync(
                db,
                order,
                insertedItems,
                customer,
                lockedProducts,
                wasConfirmed,
                req.Payments,
                req.DueDate,
                req.IsCreditOverride,
                req.CreditOverrideNote,
                vnToday,
                nowUtc,
                ct);

            if (!finalizeResult.Success)
                return DomainResult<SalesOrderActionResultDto>.Fail(finalizeResult.Error!.Code, finalizeResult.Error.Message, finalizeResult.Error.Details);

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<SalesOrderActionResultDto>.Ok(ToActionResult(order));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<SalesOrderActionResultDto>(ex);
        }
    }

    public async Task<DomainResult<SalesOrderActionResultDto>> CompleteExistingOrderAsync(
        CompleteExistingOrderRequest req,
        CancellationToken ct = default)
    {
        foreach (var p in req.Payments)
        {
            var amt = MoneyMath.RoundVnd(p.Amount);
            if (p.FundAccountId <= 0 || amt <= 0m || amt > ValidationLimits.MaxVnd)
                return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, "Thông tin ví thanh toán không hợp lệ.");
            if (p.CashTendered.HasValue && MoneyMath.RoundVnd(p.CashTendered.Value) < amt)
                return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, "Tiền khách đưa không được nhỏ hơn tiền thu.");
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var customerIdRef = await db.SalesOrders
            .AsNoTracking()
            .Where(o => o.Id == req.OrderId)
            .Select(o => (long?)o.CustomerId)
            .FirstOrDefaultAsync(ct);
        if (!customerIdRef.HasValue)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy đơn hàng.");

        // Lock customer before sales_order to maintain consistent lock ordering across sales workflows
        var customer = await LockCustomerAsync(db, customerIdRef.Value, ct);
        if (customer is null)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy khách hàng của đơn.");

        var order = await db.SalesOrders
            .FromSqlInterpolated($"SELECT * FROM sales_orders WHERE id = {req.OrderId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (order is null)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy đơn hàng.");

        if (order.CustomerId != customer.Id)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.Conflict, "Khách hàng của đơn vừa được cập nhật. Vui lòng thử lại.");

        if (order.Status is not (DocumentStatuses.Draft or DocumentStatuses.Confirmed))
        {
            return DomainResult<SalesOrderActionResultDto>.Fail(
                DomainErrorCodes.ImmutableDocument,
                $"Đơn {order.Code} đang ở trạng thái {UiTextHelpers.DocumentStatusLabel(order.Status)}, không thể xuất kho hoàn thành.");
        }

        var wasConfirmed = order.Status == DocumentStatuses.Confirmed;

        var items = await db.SalesOrderItems
            .Where(i => i.SalesOrderId == order.Id)
            .OrderBy(i => i.Id)
            .ToListAsync(ct);
        if (items.Count == 0)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, "Đơn hàng không có dòng sản phẩm nào.");

        var productIds = items.Select(i => i.ProductId).Distinct().OrderBy(id => id).ToArray();
        var lockedProducts = await DbTransactionHelpers.LockProductsAscAsync(db, productIds, ct);

        var vnToday = VietnamClock.TodayDate();
        var nowUtc = DateTimeOffset.UtcNow;

        try
        {
            var finalizeResult = await FinalizeOrderCompletionAsync(
                db,
                order,
                items,
                customer,
                lockedProducts,
                wasConfirmed,
                req.Payments,
                req.DueDate,
                req.IsCreditOverride,
                req.CreditOverrideNote,
                vnToday,
                nowUtc,
                ct);

            if (!finalizeResult.Success)
                return DomainResult<SalesOrderActionResultDto>.Fail(finalizeResult.Error!.Code, finalizeResult.Error.Message, finalizeResult.Error.Details);

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return DomainResult<SalesOrderActionResultDto>.Ok(ToActionResult(order));
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<SalesOrderActionResultDto>(ex);
        }
    }

    public async Task<DomainResult<SalesOrderActionResultDto>> CancelAsync(
        CancelSalesOrderRequest req,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var order = await db.SalesOrders
            .FromSqlInterpolated($"SELECT * FROM sales_orders WHERE id = {req.OrderId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (order is null)
            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy đơn hàng.");

        if (order.Status is not (DocumentStatuses.Draft or DocumentStatuses.Confirmed))
        {
            return DomainResult<SalesOrderActionResultDto>.Fail(
                DomainErrorCodes.ImmutableDocument,
                $"Đơn {order.Code} đang ở trạng thái {UiTextHelpers.DocumentStatusLabel(order.Status)}, không thể hủy.");
        }

        var vnToday = VietnamClock.TodayDate();
        var nowUtc = DateTimeOffset.UtcNow;
        var wasConfirmed = order.Status == DocumentStatuses.Confirmed;

        if (wasConfirmed)
        {
            var items = await db.SalesOrderItems
                .Where(i => i.SalesOrderId == order.Id)
                .ToListAsync(ct);

            var productIds = items.Select(i => i.ProductId).Distinct().OrderBy(id => id).ToArray();
            var lockedProducts = await DbTransactionHelpers.LockProductsAscAsync(db, productIds, ct);

            foreach (var it in items)
            {
                if (lockedProducts.TryGetValue(it.ProductId, out var prod))
                {
                    prod.ReservedQty = Math.Max(0m, MoneyMath.RoundQty(prod.ReservedQty - it.BaseQty));
                }
            }

            if (order.PaidAmount > 0m)
            {
                var customer = await db.Customers
                    .AsNoTracking()
                    .Include(c => c.Group)
                    .FirstAsync(c => c.Id == order.CustomerId, ct);
                var segment = customer.Group.Code == "RETAIL" ? SegmentScopes.Retail : SegmentScopes.Wholesale;

                List<(long FundAccountId, decimal Amount)> refundSplits;
                long fallbackWalletId = 0;
                if (req.RefundFundAccountId.HasValue && req.RefundFundAccountId.Value > 0)
                {
                    refundSplits = [(req.RefundFundAccountId.Value, order.PaidAmount)];
                }
                else
                {
                    fallbackWalletId = await db.FundAccounts
                        .AsNoTracking()
                        .Where(f => f.IsActive)
                        .OrderBy(f => f.AccountType == FundAccountTypes.Cash ? 0 : 1)
                        .Select(f => f.Id)
                        .FirstOrDefaultAsync(ct);

                    refundSplits = await db.OrderPayments
                        .Where(p => p.RefType == "SALES_ORDER"
                                    && p.RefId == order.Id
                                    && p.PaymentPhase == PaymentPhases.Deposit)
                        .GroupBy(p => p.FundAccountId)
                        .Select(g => new ValueTuple<long, decimal>(g.Key, g.Sum(x => x.Amount)))
                        .ToListAsync(ct);

                    if (refundSplits.Count == 0)
                    {
                        if (fallbackWalletId == 0)
                            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, "Không tìm thấy ví hoàn tiền cọc.");
                        refundSplits = [(fallbackWalletId, order.PaidAmount)];
                    }
                }

                var walletIdSet = refundSplits.Select(r => r.FundAccountId).ToHashSet();
                if (fallbackWalletId > 0)
                    walletIdSet.Add(fallbackWalletId);

                var walletIds = walletIdSet.OrderBy(id => id).ToArray();
                var lockedWallets = await DbTransactionHelpers.LockFundAccountsAscAsync(db, walletIds, ct);

                FundAccount? fallbackActiveWallet = null;
                if (fallbackWalletId > 0)
                {
                    lockedWallets.TryGetValue(fallbackWalletId, out fallbackActiveWallet);
                }

                foreach (var (walletId, rawAmt) in refundSplits)
                {
                    var amt = MoneyMath.RoundVnd(rawAmt);
                    if (amt <= 0m) continue;

                    if (!lockedWallets.TryGetValue(walletId, out var wallet))
                        return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, "Ví hoàn tiền cọc không tồn tại.");

                    if (!wallet.IsActive)
                    {
                        if (req.RefundFundAccountId.HasValue && req.RefundFundAccountId.Value > 0)
                            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, "Ví hoàn tiền cọc đã ngưng sử dụng.");

                        if (fallbackActiveWallet is { IsActive: true })
                            wallet = fallbackActiveWallet;
                        else
                            return DomainResult<SalesOrderActionResultDto>.Fail(DomainErrorCodes.ValidationError, "Ví thu cọc ban đầu đã ngừng sử dụng. Vui lòng chọn một ví đang hoạt động để hoàn cọc.");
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
                        SourceType = CashSourceTypes.AutoSales,
                        RefType = "SALES_ORDER",
                        RefId = order.Id,
                        RefCode = order.Code,
                        Note = $"Hoàn tiền cọc do hủy đơn giữ hàng {customer.Name} ({order.Code})"
                    };
                    db.CashTransactions.Add(cashTx);
                    await db.SaveChangesAsync(ct);

                    db.OrderPayments.Add(new OrderPayment
                    {
                        RefType = "SALES_ORDER",
                        RefId = order.Id,
                        PaymentPhase = PaymentPhases.Refund,
                        FundAccountId = wallet.Id,
                        Amount = amt,
                        PaymentDate = nowUtc,
                        CashTransactionId = cashTx.Id
                    });
                }
            }
        }

        order.Status = DocumentStatuses.Cancelled;
        order.CreditUsedAmount = 0m;
        order.PaidAmount = 0m;
        order.RemainingDebt = 0m;
        order.PaymentStatus = PaymentStatuses.Unpaid;

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<SalesOrderActionResultDto>(ex);
        }

        return DomainResult<SalesOrderActionResultDto>.Ok(ToActionResult(order));
    }

    public async Task<DomainResult<bool>> DeleteDraftAsync(long orderId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var order = await db.SalesOrders
            .FromSqlInterpolated($"SELECT * FROM sales_orders WHERE id = {orderId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (order is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy đơn nháp.");

        if (order.Status != DocumentStatuses.Draft)
            return DomainResult<bool>.Fail(DomainErrorCodes.ImmutableDocument, "Chỉ có thể xóa đơn ở trạng thái Nháp.");

        db.SalesOrders.Remove(order);
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<bool>(ex);
        }

        return DomainResult<bool>.Ok(true);
    }

    public async Task<OrderListResultDto> GetOrdersAsync(OrderListFilter filter, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var vnToday = VietnamClock.TodayDate();

        IQueryable<SalesOrder> query;
        var trimmed = filter.Search?.Trim();
        if (!string.IsNullOrEmpty(trimmed))
        {
            var escaped = DbTransactionHelpers.EscapeLikePattern(trimmed);
            query = db.SalesOrders.FromSqlInterpolated($"""
                SELECT o.*
                FROM sales_orders o
                JOIN customers c ON c.id = o.customer_id
                WHERE public.normalize_search_text({escaped}) <> ''
                  AND (
                    c.search_text LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!'
                    OR lower(o.code) LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!'
                  )
                """);
        }
        else
        {
            query = db.SalesOrders;
        }

        query = query.AsNoTracking();

        if (filter.CustomerGroupId.HasValue && filter.CustomerGroupId.Value > 0)
            query = query.Where(o => o.CustomerGroupIdSnapshot == filter.CustomerGroupId.Value);

        if (!string.IsNullOrWhiteSpace(filter.Status) && filter.Status != "ALL")
            query = query.Where(o => o.Status == filter.Status);

        var minFilter = new DateOnly(1900, 1, 1);
        var maxFilter = ValidationLimits.MaxValidDate;
        var normFrom = filter.FromDate.HasValue
            ? (filter.FromDate.Value < minFilter ? minFilter : (filter.FromDate.Value > maxFilter ? maxFilter : filter.FromDate.Value))
            : (DateOnly?)null;
        var normTo = filter.ToDate.HasValue
            ? (filter.ToDate.Value < minFilter ? minFilter : (filter.ToDate.Value > maxFilter ? maxFilter : filter.ToDate.Value))
            : (DateOnly?)null;
        if (normFrom.HasValue && normTo.HasValue && normFrom.Value > normTo.Value)
            (normFrom, normTo) = (normTo, normFrom);

        if (normFrom.HasValue)
        {
            var fromUtc = VietnamClock.ToUtcDayStart(normFrom.Value);
            query = query.Where(o => o.OrderDate >= fromUtc);
        }

        if (normTo.HasValue)
        {
            var toExclusiveUtc = VietnamClock.ToUtcDayStart(normTo.Value.AddDays(1));
            query = query.Where(o => o.OrderDate < toExclusiveUtc);
        }

        if (filter.PaymentStatus == "PAID")
            query = query.Where(o => o.RemainingDebt == 0m && o.Status != DocumentStatuses.Cancelled);
        else if (filter.PaymentStatus == "DEBT")
            query = query.Where(o => o.RemainingDebt > 0m && o.Status != DocumentStatuses.Cancelled);
        else if (filter.PaymentStatus == "OVERDUE")
            query = query.Where(o => o.Status == DocumentStatuses.Completed
                                     && o.PaymentStatus != PaymentStatuses.Paid
                                     && o.DueDate.HasValue
                                     && o.DueDate.Value < vnToday);

        var rawOrders = await query
            .Include(o => o.Customer)
            .Include(o => o.CustomerGroupSnapshot)
            .OrderByDescending(o => o.OrderDate)
            .ThenByDescending(o => o.Id)
            .Take(200)
            .ToListAsync(ct);

        var orderIds = rawOrders.Select(o => o.Id).ToArray();
        var ordersWithReturn = orderIds.Length > 0
            ? (await db.SalesReturns
                .AsNoTracking()
                .Where(r => orderIds.Contains(r.SalesOrderId) && r.Status == DocumentStatuses.Completed)
                .Select(r => r.SalesOrderId)
                .Distinct()
                .ToListAsync(ct)).ToHashSet()
            : [];

        var list = new List<OrderListItemDto>(rawOrders.Count);
        foreach (var o in rawOrders)
        {
            var isOverdue = o.Status == DocumentStatuses.Completed
                            && o.PaymentStatus != PaymentStatuses.Paid
                            && o.DueDate.HasValue
                            && o.DueDate.Value < vnToday;
            var overdueDays = isOverdue ? vnToday.DayNumber - o.DueDate!.Value.DayNumber : 0;

            list.Add(new OrderListItemDto(
                o.Id,
                o.Code,
                o.CustomerId,
                o.Customer.Name,
                o.CustomerGroupSnapshot.Code,
                o.CustomerGroupSnapshot.Name,
                o.OrderDate,
                o.DueDate,
                o.Status,
                o.PaymentStatus,
                o.OrderTotal,
                o.CreditUsedAmount,
                o.PaidAmount,
                o.RemainingDebt,
                o.IsCreditOverride,
                ordersWithReturn.Contains(o.Id),
                isOverdue,
                overdueDays));
        }

        var active = list.Where(o => o.Status != DocumentStatuses.Cancelled).ToList();
        return new OrderListResultDto(
            Orders: list,
            TotalCount: list.Count,
            TotalOrderAmount: active.Sum(o => o.OrderTotal),
            TotalPaidAmount: active.Sum(o => o.PaidAmount),
            TotalRemainingDebt: active.Sum(o => o.RemainingDebt));
    }

    public async Task<OrderDetailDto?> GetOrderDetailAsync(long orderId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var vnToday = VietnamClock.TodayDate();

        var order = await db.SalesOrders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.CustomerGroupSnapshot)
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct);

        if (order is null)
            return null;

        var itemIds = order.Items.Select(i => i.Id).ToArray();
        var returnedByItem = itemIds.Length > 0
            ? await db.SalesReturnItems
                .AsNoTracking()
                .Where(ri => itemIds.Contains(ri.SalesOrderItemId) && ri.SalesReturn.Status == DocumentStatuses.Completed)
                .GroupBy(ri => ri.SalesOrderItemId)
                .Select(g => new { ItemId = g.Key, BaseQty = g.Sum(x => x.BaseQty) })
                .ToDictionaryAsync(x => x.ItemId, x => x.BaseQty, ct)
            : [];

        var payments = await db.OrderPayments
            .AsNoTracking()
            .Where(p => p.RefType == "SALES_ORDER" && p.RefId == order.Id)
            .Include(p => p.FundAccount)
            .OrderBy(p => p.PaymentDate)
            .ThenBy(p => p.Id)
            .Select(p => new OrderDetailPaymentDto(
                p.Id,
                p.PaymentPhase,
                p.FundAccountId,
                p.FundAccount.Name,
                p.Amount,
                p.CashTendered,
                p.PaymentDate))
            .ToListAsync(ct);

        var items = order.Items
            .OrderBy(i => i.Id)
            .Select(i => new OrderDetailItemDto(
                i.Id,
                i.ProductId,
                i.Product.Sku,
                i.Product.Name,
                i.UomId,
                i.UomNameSnapshot,
                i.UomFactor,
                i.Qty,
                i.BaseQty,
                i.UnitPrice,
                i.PriceRuleType,
                FormatRuleLabel(i.PriceRuleType),
                i.IsManualPrice,
                i.LineDiscountType,
                i.LineDiscountValue,
                i.LineDiscountAmount,
                i.LineTotal,
                i.CostPriceSnapshot,
                returnedByItem.GetValueOrDefault(i.Id, 0m)))
            .ToList();

        var cogsTotal = items.Sum(i => MoneyMath.RoundVnd(i.BaseQty * i.CostPriceSnapshot));
        var grossProfit = order.OrderTotal - cogsTotal;
        var isOverdue = order.Status == DocumentStatuses.Completed
                        && order.PaymentStatus != PaymentStatuses.Paid
                        && order.DueDate.HasValue
                        && order.DueDate.Value < vnToday;
        var overdueDays = isOverdue ? vnToday.DayNumber - order.DueDate!.Value.DayNumber : 0;

        return new OrderDetailDto(
            order.Id,
            order.Code,
            order.CustomerId,
            order.Customer.Name,
            order.Customer.Phone,
            order.CustomerGroupSnapshot.Code,
            order.CustomerGroupSnapshot.Name,
            order.CustomerGroupSnapshot.Code == "RETAIL",
            order.OrderDate,
            order.DueDate,
            order.Status,
            order.PaymentStatus,
            order.SubtotalAmount,
            order.OrderDiscountType,
            order.OrderDiscountValue,
            order.OrderDiscountAmount,
            order.CreditUsedAmount,
            order.OrderTotal,
            order.PaidAmount,
            order.RemainingDebt,
            cogsTotal,
            grossProfit,
            order.IsCreditOverride,
            order.CreditOverrideNote,
            order.Note,
            isOverdue,
            overdueDays,
            items,
            payments);
    }

    public async Task<SalesOrderPrintDto?> GetPrintDataAsync(long orderId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var order = await db.SalesOrders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.CustomerGroupSnapshot)
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order is null)
            return null;

        var settings = await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == 1, ct);
        string? bankName = null;
        if (!string.IsNullOrWhiteSpace(settings?.VietQrBankBin))
        {
            bankName = await db.VietQrBanks
                .AsNoTracking()
                .Where(b => b.Bin == settings.VietQrBankBin)
                .Select(b => b.ShortName)
                .FirstOrDefaultAsync(ct);
        }

        var payments = await db.OrderPayments
            .AsNoTracking()
            .Where(p => p.RefType == "SALES_ORDER"
                        && p.RefId == order.Id
                        && p.PaymentPhase != PaymentPhases.Refund)
            .Include(p => p.FundAccount)
            .OrderBy(p => p.PaymentDate)
            .ThenBy(p => p.Id)
            .Select(p => new SalesOrderPrintPaymentDto(p.PaymentPhase, p.FundAccount.Name, p.Amount))
            .ToListAsync(ct);

        var items = order.Items
            .OrderBy(i => i.Id)
            .Select((i, idx) => new SalesOrderPrintItemDto(
                idx + 1,
                i.Product.Name,
                i.UomNameSnapshot,
                i.Qty,
                i.UnitPrice,
                i.LineDiscountAmount,
                i.LineTotal))
            .ToList();

        var totalDebtNow = order.Customer.CurrentDebt;
        var oldDebtSnapshot = order.Status == DocumentStatuses.Completed
            ? Math.Max(0m, totalDebtNow - order.RemainingDebt)
            : totalDebtNow;
        if (order.Status != DocumentStatuses.Completed)
            totalDebtNow = oldDebtSnapshot + order.RemainingDebt;

        return new SalesOrderPrintDto(
            order.Id,
            order.Code,
            order.OrderDate,
            order.Status,
            order.PaymentStatus,
            order.Customer.Name,
            order.Customer.Phone,
            order.Customer.Address,
            order.CustomerGroupSnapshot.Code == "RETAIL",
            order.SubtotalAmount,
            order.OrderDiscountAmount,
            order.CreditUsedAmount,
            order.OrderTotal,
            order.PaidAmount,
            order.RemainingDebt,
            oldDebtSnapshot,
            totalDebtNow,
            settings?.StoreName ?? "Kiot",
            settings?.Phone,
            settings?.Address,
            settings?.LogoObjectKey,
            settings?.DefaultPrintSize ?? PrintSizes.A5,
            settings?.FooterNote,
            settings?.VietQrBankBin,
            bankName,
            settings?.VietQrAccountNo,
            settings?.VietQrAccountName,
            items,
            payments);
    }

    #region Private Helpers

    private sealed record PreparedLine(
        long ProductId,
        long UomId,
        string UomName,
        decimal UomFactor,
        decimal Qty,
        decimal BaseQty,
        decimal UnitPrice,
        string PriceRuleType,
        bool IsManualPrice,
        string LineDiscountType,
        decimal LineDiscountValue,
        decimal LineDiscountAmount,
        decimal LineTotal);

    private sealed record PreparedOrderCalc(
        IReadOnlyList<PreparedLine> Lines,
        decimal Subtotal,
        decimal OrderDiscountAmount,
        decimal OrderTotal);

    private sealed record PricingContext(
        decimal FixedDiscountPct,
        long CustomerGroupId,
        bool IsRetailGroup,
        Dictionary<(long ProductId, long UomId), decimal> RetailPrices,
        Dictionary<(long ProductId, long UomId), decimal> GroupPrices,
        Dictionary<(long ProductId, long UomId), decimal> CustomPrices,
        Dictionary<(long ProductId, long UomId), List<TierPriceRuleInput>> Tiers);

    private static async Task<DomainResult<PreparedOrderCalc>> PrepareOrderCalculationAsync(
        AppDbContext db,
        Customer customer,
        SaveSalesOrderRequest req,
        CancellationToken ct)
    {
        var productIds = req.Items.Select(i => i.ProductId).Distinct().ToArray();
        var products = await db.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        if (products.Count != productIds.Length)
            return DomainResult<PreparedOrderCalc>.Fail(DomainErrorCodes.NotFound, "Có sản phẩm trong đơn không tồn tại.");

        var inactiveProd = products.Values.FirstOrDefault(p => !p.IsActive);
        if (inactiveProd is not null)
            return DomainResult<PreparedOrderCalc>.Fail(DomainErrorCodes.ValidationError, $"Sản phẩm \"{inactiveProd.Name}\" đã ngừng bán.");

        var uomIds = req.Items.Select(i => i.UomId).Distinct().ToArray();
        var uoms = await db.ProductUoms
            .AsNoTracking()
            .Where(u => uomIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, ct);

        var pricingCtx = await BatchLoadPricingContextAsync(db, customer.Id, productIds, ct);
        var lines = new List<PreparedLine>(req.Items.Count);
        decimal subtotal = 0m;

        foreach (var item in req.Items)
        {
            if (!uoms.TryGetValue(item.UomId, out var uom) || uom.ProductId != item.ProductId)
                return DomainResult<PreparedOrderCalc>.Fail(DomainErrorCodes.ValidationError, "Đơn vị không khớp với sản phẩm.");

            if (!uom.AllowSale)
                return DomainResult<PreparedOrderCalc>.Fail(DomainErrorCodes.ValidationError, $"Đơn vị \"{uom.UomName}\" không được phép bán.");

            var qty = MoneyMath.RoundQty(item.Qty);
            var baseQty = MoneyMath.RoundQty(qty * uom.Factor);
            if (baseQty <= 0m)
                return DomainResult<PreparedOrderCalc>.Fail(DomainErrorCodes.ValidationError, "Tổng số lẻ quy ra phải lớn hơn 0.");

            decimal unitPrice;
            string ruleType;
            if (item.IsManualPrice)
            {
                unitPrice = MoneyMath.RoundVnd(item.UnitPrice);
                ruleType = PriceRuleTypes.ManualOverride;
            }
            else
            {
                var resolved = EvaluateFromContext(pricingCtx, item.ProductId, uom.Id, qty);
                unitPrice = resolved.UnitPrice;
                ruleType = resolved.PriceRuleType;
            }

            var gross = MoneyMath.RoundVnd(qty * unitPrice);
            var lineDiscVal = Math.Round(item.LineDiscountValue, 2, MidpointRounding.AwayFromZero);
            var lineDiscAmt = item.LineDiscountType == DiscountTypes.Percent
                ? MoneyMath.RoundVnd(gross * lineDiscVal / 100m)
                : MoneyMath.RoundVnd(lineDiscVal);
            lineDiscAmt = Math.Min(gross, Math.Max(0m, lineDiscAmt));
            var lineTotal = Math.Max(0m, gross - lineDiscAmt);

            subtotal = MoneyMath.RoundVnd(subtotal + lineTotal);
            lines.Add(new PreparedLine(
                item.ProductId,
                uom.Id,
                uom.UomName,
                uom.Factor,
                qty,
                baseQty,
                unitPrice,
                ruleType,
                item.IsManualPrice,
                item.LineDiscountType,
                lineDiscVal,
                lineDiscAmt,
                lineTotal));
        }

        var orderDiscAmt = req.OrderDiscountType == DiscountTypes.Percent
            ? MoneyMath.RoundVnd(subtotal * req.OrderDiscountValue / 100m)
            : MoneyMath.RoundVnd(req.OrderDiscountValue);
        orderDiscAmt = Math.Min(subtotal, Math.Max(0m, orderDiscAmt));
        var orderTotal = Math.Max(0m, subtotal - orderDiscAmt);

        return DomainResult<PreparedOrderCalc>.Ok(new PreparedOrderCalc(lines, subtotal, orderDiscAmt, orderTotal));
    }

    private static DomainResult<bool> ValidateAndReserveProducts(
        IReadOnlyList<PreparedLine> lines,
        Dictionary<long, Product> lockedProducts)
    {
        var baseByProd = lines
            .GroupBy(l => l.ProductId)
            .ToDictionary(g => g.Key, g => MoneyMath.RoundQty(g.Sum(x => x.BaseQty)));

        foreach (var (pid, neededBase) in baseByProd)
        {
            if (!lockedProducts.TryGetValue(pid, out var prod))
                return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy sản phẩm.");
            if (!prod.IsActive)
                return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, $"Sản phẩm \"{prod.Name}\" đã ngừng bán.");

            var available = MoneyMath.RoundQty(prod.OnHandQty - prod.ReservedQty);
            if (neededBase > available)
            {
                return DomainResult<bool>.Fail(
                    DomainErrorCodes.InsufficientStock,
                    $"Sản phẩm \"{prod.Name}\" không đủ hàng bán (cần {FormatHelpers.Qty(neededBase)}, còn bán được {FormatHelpers.Qty(available)} {prod.BaseUomName}).");
            }
        }

        foreach (var (pid, neededBase) in baseByProd)
        {
            var prod = lockedProducts[pid];
            prod.ReservedQty = MoneyMath.RoundQty(prod.ReservedQty + neededBase);
        }

        return DomainResult<bool>.Ok(true);
    }

    private static List<SalesOrderItem> InsertOrderItems(
        AppDbContext db,
        long orderId,
        IReadOnlyList<PreparedLine> lines)
    {
        var entities = new List<SalesOrderItem>(lines.Count);
        foreach (var l in lines)
        {
            var item = new SalesOrderItem
            {
                SalesOrderId = orderId,
                ProductId = l.ProductId,
                UomId = l.UomId,
                UomNameSnapshot = l.UomName,
                UomFactor = l.UomFactor,
                Qty = l.Qty,
                BaseQty = l.BaseQty,
                UnitPrice = l.UnitPrice,
                PriceRuleType = l.PriceRuleType,
                IsManualPrice = l.IsManualPrice,
                LineDiscountType = l.LineDiscountType,
                LineDiscountValue = l.LineDiscountValue,
                LineDiscountAmount = l.LineDiscountAmount,
                LineTotal = l.LineTotal,
                CostPriceSnapshot = 0m
            };
            entities.Add(item);
            db.SalesOrderItems.Add(item);
        }

        return entities;
    }

    private static async Task<DomainResult<bool>> FinalizeOrderCompletionAsync(
        AppDbContext db,
        SalesOrder order,
        IReadOnlyList<SalesOrderItem> items,
        Customer customer,
        Dictionary<long, Product> lockedProducts,
        bool wasConfirmed,
        IReadOnlyList<WalletPaymentInput> checkoutPayments,
        DateOnly? requestedDueDate,
        bool isCreditOverride,
        string? creditOverrideNote,
        DateOnly vnToday,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var isRetail = customer.Group.Code == "RETAIL";

        // 1. Validate & deduct stock (SDD 3.3.1)
        var baseByProd = items
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => MoneyMath.RoundQty(g.Sum(x => x.BaseQty)));

        foreach (var (pid, neededBase) in baseByProd)
        {
            if (!lockedProducts.TryGetValue(pid, out var prod))
                return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy sản phẩm trong đơn.");

            if (wasConfirmed)
            {
                if (prod.OnHandQty < neededBase || prod.ReservedQty < neededBase)
                {
                    return DomainResult<bool>.Fail(
                        DomainErrorCodes.InsufficientStock,
                        $"Hàng có sẵn hoặc số đang giữ của \"{prod.Name}\" không đủ để xuất kho.");
                }
            }
            else
            {
                if (!prod.IsActive)
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, $"Sản phẩm \"{prod.Name}\" đã ngừng bán.");

                var available = MoneyMath.RoundQty(prod.OnHandQty - prod.ReservedQty);
                if (neededBase > available)
                {
                    return DomainResult<bool>.Fail(
                        DomainErrorCodes.InsufficientStock,
                        $"Sản phẩm \"{prod.Name}\" không đủ hàng bán (cần {FormatHelpers.Qty(neededBase)}, còn bán được {FormatHelpers.Qty(available)} {prod.BaseUomName}).");
                }
            }
        }

        foreach (var item in items)
        {
            var prod = lockedProducts[item.ProductId];
            if (wasConfirmed)
                prod.ReservedQty = Math.Max(0m, MoneyMath.RoundQty(prod.ReservedQty - item.BaseQty));

            prod.OnHandQty = MoneyMath.RoundQty(prod.OnHandQty - item.BaseQty);
            item.CostPriceSnapshot = prod.AvgCostPrice;

            db.InventoryLedger.Add(new InventoryLedger
            {
                ProductId = prod.Id,
                ChangeType = InventoryChangeTypes.SalesOut,
                QtyDelta = -item.BaseQty,
                BalanceAfter = prod.OnHandQty,
                UnitCost = prod.AvgCostPrice,
                RefType = "SALES_ORDER",
                RefId = order.Id,
                RefCode = order.Code
            });
        }

        // 2. Apply customer return credit balance if used (credit_used_amount does NOT reduce order_total)
        if (order.CreditUsedAmount > 0m)
        {
            if (isRetail)
                return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Khách lẻ không thể dùng tiền hàng trả lại.");

            if (order.CreditUsedAmount > customer.CreditBalance)
            {
                if (wasConfirmed)
                {
                    order.CreditUsedAmount = Math.Max(0m, MoneyMath.RoundVnd(customer.CreditBalance));
                }
                else
                {
                    return DomainResult<bool>.Fail(
                        DomainErrorCodes.Conflict,
                        $"Tiền hàng trả còn lại của khách ({FormatHelpers.Vnd(customer.CreditBalance)}) không đủ để trừ ({FormatHelpers.Vnd(order.CreditUsedAmount)}).");
                }
            }

            customer.CreditBalance = MoneyMath.RoundVnd(customer.CreditBalance - order.CreditUsedAmount);
        }

        // 3. Payment & Debt Check
        var checkoutPaid = checkoutPayments.Sum(p => MoneyMath.RoundVnd(p.Amount));
        var newPaidAmount = MoneyMath.RoundVnd(order.PaidAmount + checkoutPaid);
        var netPayableAfterCredit = Math.Max(0m, MoneyMath.RoundVnd(order.OrderTotal - order.CreditUsedAmount));

        if (newPaidAmount > netPayableAfterCredit)
        {
            return DomainResult<bool>.Fail(
                DomainErrorCodes.ValidationError,
                $"Tổng tiền thu ({FormatHelpers.Vnd(newPaidAmount)}) vượt quá số tiền khách phải trả ({FormatHelpers.Vnd(netPayableAfterCredit)}).");
        }

        var remainingDebt = Math.Max(0m, MoneyMath.RoundVnd(netPayableAfterCredit - newPaidAmount));

        if (isRetail && remainingDebt > 0m)
        {
            return DomainResult<bool>.Fail(
                DomainErrorCodes.ValidationError,
                "Khách lẻ phải thanh toán đủ 100% khi hoàn thành đơn.");
        }

        if (!isRetail && remainingDebt > 0m)
        {
            var creditViolation = await CheckWholesaleCreditAsync(db, customer, remainingDebt, vnToday, ct);
            if (creditViolation is not null && !isCreditOverride)
            {
                return DomainResult<bool>.Fail(
                    DomainErrorCodes.CreditLimitOrOverdue,
                    creditViolation.ReasonSummary,
                    creditViolation);
            }
        }

        // 4. Mutate Customer Debt & DueDate
        customer.CurrentDebt = MoneyMath.RoundVnd(customer.CurrentDebt + remainingDebt);

        if (remainingDebt > 0m && !isRetail)
            order.DueDate = requestedDueDate ?? order.DueDate ?? vnToday.AddDays(customer.DefaultPaymentDays);
        else if (isRetail)
            order.DueDate = null;

        order.PaidAmount = newPaidAmount;
        order.RemainingDebt = remainingDebt;
        order.PaymentStatus = ResolvePaymentStatus(newPaidAmount, remainingDebt);
        order.Status = DocumentStatuses.Completed;
        order.CompletedAt = nowUtc;

        if (isCreditOverride)
        {
            order.IsCreditOverride = true;
            order.CreditOverrideNote = NormalizeNote(creditOverrideNote) ?? order.CreditOverrideNote ?? "Chủ shop đồng ý cho lấy tiếp";
        }

        // 5. Record multi-wallet checkout payments & cashbook
        if (checkoutPaid > 0m)
        {
            var payResult = await RecordOrderPaymentsAsync(
                db,
                order,
                checkoutPayments,
                PaymentPhases.Checkout,
                isRetail ? SegmentScopes.Retail : SegmentScopes.Wholesale,
                customer.Name,
                vnToday,
                nowUtc,
                ct);
            if (!payResult.Success)
                return DomainResult<bool>.Fail(payResult.Error!.Code, payResult.Error.Message);
        }

        return DomainResult<bool>.Ok(true);
    }

    private static async Task<DomainResult<bool>> RecordOrderPaymentsAsync(
        AppDbContext db,
        SalesOrder order,
        IReadOnlyList<WalletPaymentInput> payments,
        string paymentPhase,
        string segmentScope,
        string customerName,
        DateOnly vnToday,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var walletIds = payments.Select(p => p.FundAccountId).Distinct().OrderBy(id => id).ToArray();
        var lockedWallets = await DbTransactionHelpers.LockFundAccountsAscAsync(db, walletIds, ct);

        foreach (var pay in payments)
        {
            var amt = MoneyMath.RoundVnd(pay.Amount);
            if (amt <= 0m) continue;

            if (!lockedWallets.TryGetValue(pay.FundAccountId, out var wallet) || !wallet.IsActive)
                return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Ví thanh toán không tồn tại hoặc đã ngưng sử dụng.");

            wallet.CurrentBalance = MoneyMath.RoundVnd(wallet.CurrentBalance + amt);
            var txCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashIncome, vnToday, ct);

            var phaseLabel = paymentPhase == PaymentPhases.Deposit ? "Thu cọc đơn giữ hàng" : "Thu tiền bán hàng";
            var cashTx = new CashTransaction
            {
                Code = txCode,
                FundAccountId = wallet.Id,
                TxType = CashTxTypes.Income,
                Amount = amt,
                BalanceAfter = wallet.CurrentBalance,
                TxDate = nowUtc,
                IncludeInPnl = false,
                SegmentScope = segmentScope,
                SourceType = CashSourceTypes.AutoSales,
                RefType = "SALES_ORDER",
                RefId = order.Id,
                RefCode = order.Code,
                Note = $"{phaseLabel} {customerName} ({order.Code})"
            };
            db.CashTransactions.Add(cashTx);
            await db.SaveChangesAsync(ct);

            db.OrderPayments.Add(new OrderPayment
            {
                RefType = "SALES_ORDER",
                RefId = order.Id,
                PaymentPhase = paymentPhase,
                FundAccountId = wallet.Id,
                Amount = amt,
                CashTendered = pay.CashTendered.HasValue ? Math.Max(amt, MoneyMath.RoundVnd(pay.CashTendered.Value)) : null,
                PaymentDate = nowUtc,
                CashTransactionId = cashTx.Id
            });
        }

        return DomainResult<bool>.Ok(true);
    }

    private static async Task<CreditViolationDetailsDto?> CheckWholesaleCreditAsync(
        AppDbContext db,
        Customer customer,
        decimal newDebtOnOrder,
        DateOnly vnToday,
        CancellationToken ct)
    {
        var projectedDebt = MoneyMath.RoundVnd(customer.CurrentDebt + newDebtOnOrder);
        var exceedsLimit = customer.CreditLimit > 0m && projectedDebt > customer.CreditLimit;

        var overdueOrders = await db.SalesOrders
            .AsNoTracking()
            .Where(o => o.CustomerId == customer.Id
                        && o.Status == DocumentStatuses.Completed
                        && o.PaymentStatus != PaymentStatuses.Paid
                        && o.DueDate.HasValue
                        && o.DueDate.Value < vnToday)
            .Select(o => new { o.RemainingDebt, DueDate = o.DueDate!.Value })
            .ToListAsync(ct);

        var overdueCount = overdueOrders.Count;
        var overdueDebt = overdueOrders.Sum(o => o.RemainingDebt);
        var maxOverdueDays = overdueOrders.Count > 0
            ? overdueOrders.Max(o => vnToday.DayNumber - o.DueDate.DayNumber)
            : 0;

        if (!exceedsLimit && overdueCount == 0)
            return null;

        var reasons = new List<string>(2);
        if (overdueCount > 0)
            reasons.Add($"Khách đang có {overdueCount} đơn nợ quá hạn ({FormatHelpers.Vnd(overdueDebt)}, tối đa {maxOverdueDays} ngày)");
        if (exceedsLimit)
            reasons.Add($"Tổng nợ sau đơn ({FormatHelpers.Vnd(projectedDebt)}) vượt giới hạn nợ {FormatHelpers.Vnd(customer.CreditLimit)}");

        return new CreditViolationDetailsDto(
            customer.CurrentDebt,
            customer.CreditLimit,
            newDebtOnOrder,
            projectedDebt,
            overdueCount,
            overdueDebt,
            maxOverdueDays,
            string.Join(" và ", reasons) + ".");
    }

    private static async Task<Customer?> LockCustomerAsync(AppDbContext db, long customerId, CancellationToken ct)
    {
        var customer = await db.Customers
            .FromSqlInterpolated($"SELECT * FROM customers WHERE id = {customerId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);

        if (customer is not null)
        {
            await db.Entry(customer).Reference(c => c.Group).LoadAsync(ct);
        }

        return customer;
    }

    private static async Task<PosLoadedOrderDto?> LoadPosOrderForEditAsync(
        AppDbContext db,
        long orderId,
        CancellationToken ct)
    {
        var order = await db.SalesOrders
            .AsNoTracking()
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
                    .ThenInclude(p => p.Uoms)
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
                    .ThenInclude(p => p.Images)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.Status == DocumentStatuses.Draft, ct);

        if (order is null)
            return null;

        var lines = order.Items
            .OrderBy(i => i.Id)
            .Select(i =>
            {
                var p = i.Product;
                var saleUoms = p.Uoms
                    .Where(u => u.AllowSale)
                    .OrderByDescending(u => u.IsBase)
                    .ThenBy(u => u.Factor)
                    .Select(u => new PosUomOptionDto(u.Id, u.UomName, u.Factor, u.IsBase, u.Barcode, u.AllowSale))
                    .ToList();
                var thumb = p.Images
                    .OrderByDescending(img => img.IsPrimary)
                    .ThenBy(img => img.SortOrder)
                    .Select(img => img.ThumbnailKey)
                    .FirstOrDefault();

                return new PosDraftLineDto(
                    p.Id,
                    p.Sku,
                    p.Name,
                    p.StorageLocation ?? string.Empty,
                    p.BaseUomName,
                    thumb,
                    p.OnHandQty,
                    p.ReservedQty,
                    Math.Max(0m, p.OnHandQty - p.ReservedQty),
                    i.UomId,
                    i.Qty,
                    i.UnitPrice,
                    i.PriceRuleType,
                    FormatRuleLabel(i.PriceRuleType),
                    i.IsManualPrice,
                    i.LineDiscountType,
                    i.LineDiscountValue,
                    saleUoms);
            })
            .ToList();

        return new PosLoadedOrderDto(
            order.Id,
            order.Code,
            order.Status,
            order.CustomerId,
            VietnamClock.ToVietnamDateOnly(order.OrderDate),
            order.DueDate,
            order.OrderDiscountType,
            order.OrderDiscountValue,
            order.CreditUsedAmount > 0m,
            order.Note,
            lines);
    }

    private static async Task<IReadOnlyList<PosCustomerDto>> LoadPosCustomersAsync(
        AppDbContext db,
        string? rawQuery,
        int limit,
        DateOnly vnToday,
        CancellationToken ct)
    {
        var trimmed = rawQuery?.Trim();
        List<Customer> entities;

        if (!string.IsNullOrEmpty(trimmed))
        {
            var escaped = DbTransactionHelpers.EscapeLikePattern(trimmed);
            entities = await db.Customers
                .FromSqlInterpolated($"""
                    SELECT c.*
                    FROM customers c
                    WHERE c.is_active = TRUE
                      AND public.normalize_search_text({escaped}) <> ''
                      AND c.search_text LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!'
                    ORDER BY c.id ASC
                    LIMIT {limit}
                    """)
                .AsNoTracking()
                .Include(c => c.Group)
                .ToListAsync(ct);
        }
        else
        {
            entities = await db.Customers
                .AsNoTracking()
                .Where(c => c.IsActive)
                .Include(c => c.Group)
                .OrderBy(c => c.Code == "KH-LE" ? 0 : 1)
                .ThenBy(c => c.Name)
                .Take(limit)
                .ToListAsync(ct);
        }

        return await MapCustomersWithOverdueAsync(db, entities, vnToday, ct);
    }

    private static async Task<IReadOnlyList<PosCustomerDto>> LoadPosCustomersByIdsAsync(
        AppDbContext db,
        long[] ids,
        DateOnly vnToday,
        CancellationToken ct)
    {
        var entities = await db.Customers
            .AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .Include(c => c.Group)
            .ToListAsync(ct);

        return await MapCustomersWithOverdueAsync(db, entities, vnToday, ct);
    }

    private static async Task<IReadOnlyList<PosCustomerDto>> MapCustomersWithOverdueAsync(
        AppDbContext db,
        List<Customer> entities,
        DateOnly vnToday,
        CancellationToken ct)
    {
        if (entities.Count == 0)
            return [];

        var custIds = entities.Select(c => c.Id).ToArray();
        var overdueList = await db.SalesOrders
            .AsNoTracking()
            .Where(o => custIds.Contains(o.CustomerId)
                        && o.Status == DocumentStatuses.Completed
                        && o.PaymentStatus != PaymentStatuses.Paid
                        && o.DueDate.HasValue
                        && o.DueDate.Value < vnToday)
            .Select(o => new { o.CustomerId, o.RemainingDebt, DueDate = o.DueDate!.Value })
            .ToListAsync(ct);

        var overdueByCust = overdueList
            .GroupBy(x => x.CustomerId)
            .ToDictionary(
                g => g.Key,
                g => (
                    Debt: g.Sum(x => x.RemainingDebt),
                    Days: g.Max(x => vnToday.DayNumber - x.DueDate.DayNumber)));

        return entities.Select(c =>
        {
            var ov = overdueByCust.GetValueOrDefault(c.Id, (Debt: 0m, Days: 0));
            return new PosCustomerDto(
                c.Id,
                c.Code,
                c.Name,
                c.Phone,
                c.GroupId,
                c.Group.Code,
                c.Group.Name,
                c.FixedDiscountPct,
                c.CreditLimit,
                c.DefaultPaymentDays,
                c.CurrentDebt,
                c.CreditBalance,
                ov.Debt,
                ov.Days,
                c.Group.Code == "RETAIL");
        }).ToList();
    }

    private static async Task<IReadOnlyList<PosProductHitDto>> SearchPosProductsInternalAsync(
        AppDbContext db,
        string? rawQuery,
        long customerId,
        int limit,
        bool onlyInStock,
        CancellationToken ct)
    {
        var trimmed = rawQuery?.Trim();
        long[] ids;

        if (!string.IsNullOrEmpty(trimmed))
        {
            var escaped = DbTransactionHelpers.EscapeLikePattern(trimmed);
            ids = await db.Products
                .FromSqlInterpolated($"""
                    SELECT p.*
                    FROM products p
                    WHERE p.is_active = TRUE
                      AND (NOT {onlyInStock} OR (p.on_hand_qty - p.reserved_qty) > 0)
                      AND (
                        (public.normalize_search_text({escaped}) <> ''
                         AND p.search_text LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!')
                        OR EXISTS (
                          SELECT 1 FROM product_uoms u
                          WHERE u.product_id = p.id AND u.barcode = {trimmed}
                        )
                      )
                    ORDER BY (p.on_hand_qty - p.reserved_qty) > 0 DESC, p.name ASC
                    LIMIT {limit}
                    """)
                .AsNoTracking()
                .Select(p => p.Id)
                .ToArrayAsync(ct);
        }
        else
        {
            var q = db.Products.AsNoTracking().Where(p => p.IsActive);
            if (onlyInStock)
                q = q.Where(p => p.OnHandQty - p.ReservedQty > 0m);

            ids = await q
                .OrderByDescending(p => p.OnHandQty - p.ReservedQty > 0m)
                .ThenBy(p => p.Name)
                .Take(limit)
                .Select(p => p.Id)
                .ToArrayAsync(ct);
        }

        if (ids.Length == 0)
            return [];

        return await BuildPosProductHitsAsync(db, ids, customerId, ct);
    }

    private static async Task<IReadOnlyList<PosProductHitDto>> BuildPosProductHitsAsync(
        AppDbContext db,
        long[] productIds,
        long customerId,
        CancellationToken ct)
    {
        var products = await db.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id) && p.IsActive)
            .Include(p => p.Uoms)
            .Include(p => p.Images)
            .ToDictionaryAsync(p => p.Id, ct);

        var pricingCtx = await BatchLoadPricingContextAsync(db, customerId, productIds, ct);
        var result = new List<PosProductHitDto>(productIds.Length);

        foreach (var pid in productIds)
        {
            if (!products.TryGetValue(pid, out var p))
                continue;

            var saleUoms = p.Uoms
                .Where(u => u.AllowSale)
                .OrderByDescending(u => u.IsBase)
                .ThenBy(u => u.Factor)
                .Select(u => new PosUomOptionDto(u.Id, u.UomName, u.Factor, u.IsBase, u.Barcode, u.AllowSale))
                .ToList();

            if (saleUoms.Count == 0)
                continue;

            var defaultUom = saleUoms.FirstOrDefault(u => u.IsBase) ?? saleUoms[0];
            var resolved = EvaluateFromContext(pricingCtx, p.Id, defaultUom.Id, 1m);
            var thumb = p.Images
                .OrderByDescending(i => i.IsPrimary)
                .ThenBy(i => i.SortOrder)
                .Select(i => i.ThumbnailKey)
                .FirstOrDefault();

            result.Add(new PosProductHitDto(
                p.Id,
                p.Sku,
                p.Name,
                p.StorageLocation ?? string.Empty,
                p.BaseUomName,
                p.OnHandQty,
                p.ReservedQty,
                Math.Max(0m, p.OnHandQty - p.ReservedQty),
                thumb,
                defaultUom.Id,
                resolved.UnitPrice,
                resolved.PriceRuleType,
                resolved.RuleLabel,
                saleUoms));
        }

        return result;
    }

    private static async Task<PricingContext> BatchLoadPricingContextAsync(
        AppDbContext db,
        long customerId,
        long[] productIds,
        CancellationToken ct)
    {
        var customer = customerId > 0
            ? await db.Customers
                .AsNoTracking()
                .Include(c => c.Group)
                .FirstOrDefaultAsync(c => c.Id == customerId, ct)
            : null;

        var groupId = customer?.GroupId ?? 0L;
        var isRetailGroup = customer?.Group?.Code is null or "RETAIL";

        var groupPricesRaw = await db.ProductGroupPrices
            .AsNoTracking()
            .Include(gp => gp.CustomerGroup)
            .Where(gp => productIds.Contains(gp.ProductId))
            .ToListAsync(ct);

        var retailPrices = new Dictionary<(long, long), decimal>();
        var groupPrices = new Dictionary<(long, long), decimal>();

        foreach (var gp in groupPricesRaw)
        {
            var key = (gp.ProductId, gp.UomId);
            if (gp.CustomerGroup.Code == "RETAIL")
                retailPrices[key] = gp.Price;
            else if (!isRetailGroup && gp.CustomerGroupId == groupId)
                groupPrices[key] = gp.Price;
        }

        var customPrices = customer is null
            ? []
            : await db.CustomerCustomPrices
                .AsNoTracking()
                .Where(cp => cp.CustomerId == customerId && productIds.Contains(cp.ProductId))
                .ToDictionaryAsync(cp => (cp.ProductId, cp.UomId), cp => cp.CustomPrice, ct);

        var tiersRaw = await db.ProductTieredPrices
            .AsNoTracking()
            .Where(t => productIds.Contains(t.ProductId))
            .ToListAsync(ct);

        var tiers = tiersRaw
            .GroupBy(t => (t.ProductId, t.UomId))
            .ToDictionary(
                g => g.Key,
                g => g.Select(t => new TierPriceRuleInput(t.TargetGroupId, t.MinQty, t.TierName, t.DiscountType, t.DiscountValue)).ToList());

        return new PricingContext(
            customer?.FixedDiscountPct ?? 0m,
            groupId,
            isRetailGroup,
            retailPrices,
            groupPrices,
            customPrices,
            tiers);
    }

    private static ResolvedPriceResult EvaluateFromContext(
        PricingContext ctx,
        long productId,
        long uomId,
        decimal qty)
    {
        var key = (productId, uomId);
        var retail = ctx.RetailPrices.GetValueOrDefault(key, 0m);
        decimal? groupFixed = ctx.GroupPrices.TryGetValue(key, out var gp) ? gp : null;
        decimal? custom = ctx.CustomPrices.TryGetValue(key, out var cp) ? cp : null;
        IReadOnlyList<TierPriceRuleInput> tierList = ctx.Tiers.TryGetValue(key, out var t) ? t : [];

        return PricingService.EvaluateBestPrice(new PriceEvaluationInput(
            RetailPrice: retail,
            GroupFixedPrice: groupFixed,
            CustomerCustomPrice: custom,
            CustomerFixedDiscountPct: ctx.FixedDiscountPct,
            CustomerGroupId: ctx.CustomerGroupId,
            IsRetailGroup: ctx.IsRetailGroup,
            Qty: qty,
            Tiers: tierList));
    }

    private static string ResolvePaymentStatus(decimal paid, decimal remaining)
    {
        if (remaining <= 0m) return PaymentStatuses.Paid;
        return paid > 0m ? PaymentStatuses.Partial : PaymentStatuses.Unpaid;
    }

    private static SalesOrderActionResultDto ToActionResult(SalesOrder order) => new(
        order.Id,
        order.Code,
        order.Status,
        order.PaymentStatus,
        order.OrderTotal,
        order.PaidAmount,
        order.RemainingDebt,
        order.CreditUsedAmount);

    private static string FormatRuleLabel(string ruleType) => ruleType switch
    {
        PriceRuleTypes.CustomerCustom => "Giá riêng",
        PriceRuleTypes.TieredQty => "Mua nhiều",
        PriceRuleTypes.GroupFixed => "Giá nhóm",
        PriceRuleTypes.CustomerFixedPct => "Giảm % riêng",
        PriceRuleTypes.ManualOverride => "Giá sửa tay",
        _ => "Niêm yết"
    };

    private static string? NormalizeNote(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();

    #endregion
}
