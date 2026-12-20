using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Validators;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Services;

public sealed record StoreSettingDto(
    string StoreName,
    string? Phone,
    string? Address,
    string? LogoObjectKey,
    string DefaultPrintSize,
    short ApDueSoonDays,
    string? FooterNote,
    string? VietQrBankBin,
    string? VietQrAccountNo,
    string? VietQrAccountName);

public sealed record FundAccountDto(
    long Id,
    string Code,
    string Name,
    string AccountType,
    string? BankName,
    string? AccountNo,
    decimal OpeningBalance,
    decimal CurrentBalance,
    bool IsActive,
    bool HasTransactions,
    bool IsSystem);

public sealed record SaveFundAccountRequest(
    long? Id,
    string Name,
    string AccountType,
    string? BankName,
    string? AccountNo,
    decimal OpeningBalance);

public sealed record CatalogItemDto(
    long Id,
    string Code,
    string Name,
    string? Extra1,
    string? Extra2,
    decimal Numeric1,
    int Int1,
    bool Bool1,
    bool IsSystem,
    bool IsActive,
    bool HasTransactions);

public sealed class SettingsService(IDbContextFactory<AppDbContext> dbFactory)
{
    private static readonly HashSet<string> SystemWalletCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "CASH", "BUSINESS_BANK"
    };

    public async Task<StoreSettingDto> GetStoreSettingsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var s = await db.StoreSettings.AsNoTracking().FirstAsync(x => x.Id == 1, ct);
        return new StoreSettingDto(
            s.StoreName,
            s.Phone,
            s.Address,
            s.LogoObjectKey,
            s.DefaultPrintSize,
            s.ApDueSoonDays,
            s.FooterNote,
            s.VietQrBankBin,
            s.VietQrAccountNo,
            s.VietQrAccountName);
    }

    public async Task<DomainResult<StoreSettingDto>> SaveStoreSettingsAsync(StoreSettingDto dto, CancellationToken ct = default)
    {
        var cleanName = dto.StoreName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
            return DomainResult<StoreSettingDto>.Fail(DomainErrorCodes.ValidationError, "Tên cửa hàng không được để trống.");
        if (cleanName.Length > 200)
            return DomainResult<StoreSettingDto>.Fail(DomainErrorCodes.ValidationError, "Tên cửa hàng tối đa 200 ký tự.");

        var cleanPhone = NullIfEmpty(dto.Phone);
        if (cleanPhone is { Length: > 30 })
            return DomainResult<StoreSettingDto>.Fail(DomainErrorCodes.ValidationError, "Số điện thoại tối đa 30 ký tự.");

        var cleanBin = NullIfEmpty(dto.VietQrBankBin);
        if (cleanBin is not null && (cleanBin.Length < 6 || cleanBin.Length > 20 || !cleanBin.All(char.IsDigit)))
            return DomainResult<StoreSettingDto>.Fail(DomainErrorCodes.ValidationError, "Mã ngân hàng VietQR phải gồm 6–20 chữ số.");

        var cleanAccNo = NullIfEmpty(dto.VietQrAccountNo);
        if (cleanAccNo is { Length: > 50 })
            return DomainResult<StoreSettingDto>.Fail(DomainErrorCodes.ValidationError, "Số tài khoản VietQR tối đa 50 ký tự.");

        var cleanAccName = NullIfEmpty(dto.VietQrAccountName);
        if (cleanAccName is { Length: > 120 })
            return DomainResult<StoreSettingDto>.Fail(DomainErrorCodes.ValidationError, "Tên chủ tài khoản VietQR tối đa 120 ký tự.");

        if (dto.ApDueSoonDays < 0 || dto.ApDueSoonDays > 30)
            return DomainResult<StoreSettingDto>.Fail(DomainErrorCodes.ValidationError, "Số ngày nhắc trả nợ Nhà cung cấp phải từ 0 đến 30.");

        var printSize = dto.DefaultPrintSize is PrintSizes.A4 or PrintSizes.A5 or PrintSizes.K80
            ? dto.DefaultPrintSize
            : PrintSizes.A5;

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var s = await db.StoreSettings.FirstAsync(x => x.Id == 1, ct);
        s.StoreName = cleanName;
        s.Phone = cleanPhone;
        s.Address = NullIfEmpty(dto.Address);
        s.DefaultPrintSize = printSize;
        s.ApDueSoonDays = dto.ApDueSoonDays;
        s.FooterNote = NullIfEmpty(dto.FooterNote);
        s.VietQrBankBin = cleanBin;
        s.VietQrAccountNo = cleanAccNo;
        s.VietQrAccountName = cleanAccName;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            return DbExceptionMapper.FailResult<StoreSettingDto>(ex);
        }

        return DomainResult<StoreSettingDto>.Ok(await GetStoreSettingsAsync(ct));
    }

    public async Task<DomainResult<string>> UpdateStoreLogoAsync(string objectKey, CancellationToken ct = default)
    {
        var cleanKey = NullIfEmpty(objectKey);
        if (cleanKey is not null && !MediaService.IsSafeObjectKey(cleanKey))
            return DomainResult<string>.Fail(DomainErrorCodes.ValidationError, "Đường dẫn logo không hợp lệ.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var s = await db.StoreSettings.FirstAsync(x => x.Id == 1, ct);
        var oldKey = s.LogoObjectKey;
        s.LogoObjectKey = cleanKey;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            return DbExceptionMapper.FailResult<string>(ex);
        }
        return DomainResult<string>.Ok(oldKey ?? string.Empty);
    }

    public async Task<IReadOnlyList<FundAccountDto>> GetFundAccountsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var accounts = await db.FundAccounts.AsNoTracking().OrderBy(f => f.Id).ToListAsync(ct);
        var usedIds = (await db.CashTransactions.AsNoTracking().Select(t => t.FundAccountId).Distinct().ToListAsync(ct)).ToHashSet();
        var usedCostIds = (await db.PurchaseOrderCosts.AsNoTracking()
            .Where(c => c.FundAccountId.HasValue)
            .Select(c => c.FundAccountId!.Value)
            .Distinct()
            .ToListAsync(ct)).ToHashSet();

        return accounts.Select(a => new FundAccountDto(
            a.Id,
            a.Code,
            a.Name,
            a.AccountType,
            a.BankName,
            a.AccountNo,
            a.OpeningBalance,
            a.CurrentBalance,
            a.IsActive,
            usedIds.Contains(a.Id) || usedCostIds.Contains(a.Id),
            SystemWalletCodes.Contains(a.Code))).ToList();
    }

    public async Task<DomainResult<FundAccountDto>> SaveFundAccountAsync(SaveFundAccountRequest req, CancellationToken ct = default)
    {
        var cleanName = req.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
            return DomainResult<FundAccountDto>.Fail(DomainErrorCodes.ValidationError, "Tên ví tiền không được để trống.");
        if (cleanName.Length > 120)
            return DomainResult<FundAccountDto>.Fail(DomainErrorCodes.ValidationError, "Tên ví tiền tối đa 120 ký tự.");

        if (req.AccountType is not (FundAccountTypes.Cash or FundAccountTypes.BusinessBank or FundAccountTypes.EWallet))
            return DomainResult<FundAccountDto>.Fail(DomainErrorCodes.ValidationError, "Loại ví tiền không hợp lệ.");

        var cleanBankName = NullIfEmpty(req.BankName);
        if (cleanBankName is { Length: > 120 })
            return DomainResult<FundAccountDto>.Fail(DomainErrorCodes.ValidationError, "Tên ngân hàng/nền tảng tối đa 120 ký tự.");

        var cleanAccNo = NullIfEmpty(req.AccountNo);
        if (cleanAccNo is { Length: > 60 })
            return DomainResult<FundAccountDto>.Fail(DomainErrorCodes.ValidationError, "Số tài khoản/SĐT ví tối đa 60 ký tự.");

        if (Math.Abs(req.OpeningBalance) > ValidationLimits.MaxVnd)
            return DomainResult<FundAccountDto>.Fail(DomainErrorCodes.ValidationError, "Số dư ban đầu vượt quá giới hạn cho phép.");

        var opening = MoneyMath.RoundVnd(req.OpeningBalance);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        FundAccount entity;
        if (req.Id.HasValue)
        {
            var found = await db.FundAccounts
                .FromSqlInterpolated($"SELECT * FROM fund_accounts WHERE id = {req.Id.Value} FOR UPDATE")
                .FirstOrDefaultAsync(ct);
            if (found is null)
                return DomainResult<FundAccountDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy ví tiền.");

            entity = found;
            var oldOpening = entity.OpeningBalance;
            var delta = opening - oldOpening;
            var newCurrent = entity.CurrentBalance + delta;
            if (Math.Abs(newCurrent) > ValidationLimits.MaxVnd)
                return DomainResult<FundAccountDto>.Fail(DomainErrorCodes.ValidationError, "Số dư hiện tại sau điều chỉnh vượt giới hạn.");

            entity.Name = cleanName;
            if (!SystemWalletCodes.Contains(entity.Code))
                entity.AccountType = req.AccountType;
            entity.BankName = cleanBankName;
            entity.AccountNo = cleanAccNo;
            entity.OpeningBalance = opening;
            entity.CurrentBalance = newCurrent;
        }
        else
        {
            var code = $"WAL_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() % 100000:D5}";
            while (await db.FundAccounts.AnyAsync(f => f.Code == code, ct))
            {
                code = $"WAL_{Random.Shared.Next(10000, 99999)}";
            }

            entity = new FundAccount
            {
                Code = code,
                Name = cleanName,
                AccountType = req.AccountType,
                BankName = cleanBankName,
                AccountNo = cleanAccNo,
                OpeningBalance = opening,
                CurrentBalance = opening,
                IsActive = true
            };
            db.FundAccounts.Add(entity);
        }

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<FundAccountDto>(ex);
        }

        var all = await GetFundAccountsAsync(ct);
        return DomainResult<FundAccountDto>.Ok(all.First(x => x.Id == entity.Id));
    }

    public async Task<DomainResult<bool>> ToggleFundAccountActiveAsync(long id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var entity = await db.FundAccounts
            .FromSqlInterpolated($"SELECT * FROM fund_accounts WHERE id = {id} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (entity is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy ví tiền.");

        if (entity.IsActive)
        {
            var activeCount = await db.FundAccounts.CountAsync(f => f.IsActive, ct);
            if (activeCount <= 1)
                return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Phải giữ lại ít nhất 1 ví tiền đang hoạt động.");
        }

        entity.IsActive = !entity.IsActive;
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

        return DomainResult<bool>.Ok(entity.IsActive);
    }

    public async Task<DomainResult<bool>> DeleteFundAccountAsync(long id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var entity = await db.FundAccounts
            .FromSqlInterpolated($"SELECT * FROM fund_accounts WHERE id = {id} FOR UPDATE")
            .FirstOrDefaultAsync(ct);
        if (entity is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy ví tiền.");

        if (SystemWalletCodes.Contains(entity.Code))
            return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Không thể xóa ví mặc định hệ thống.");

        if (entity.IsActive)
        {
            var activeCount = await db.FundAccounts.CountAsync(f => f.IsActive, ct);
            if (activeCount <= 1)
                return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Phải giữ lại ít nhất 1 ví tiền đang hoạt động.");
        }

        var hasTx = await db.CashTransactions.AnyAsync(t => t.FundAccountId == id, ct)
                    || await db.PurchaseOrderCosts.AnyAsync(c => c.FundAccountId == id, ct)
                    || await db.OrderPayments.AnyAsync(p => p.FundAccountId == id, ct);
        if (hasTx)
            return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Ví đã phát sinh giao dịch, chỉ có thể chuyển Ngừng dùng.");

        db.FundAccounts.Remove(entity);
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return DomainResult<bool>.Ok(true);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync(ct);
            return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Mục đã có dữ liệu liên quan, chỉ có thể chuyển Ngừng dùng.");
        }
    }

    public async Task<IReadOnlyList<CatalogItemDto>> GetCatalogItemsAsync(string key, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return key switch
        {
            "categories" => await GetCategoriesAsync(db, ct),
            "locations" => await GetLocationsAsync(db, ct),
            "uomTemplates" => await db.UomTemplates.AsNoTracking().OrderBy(x => x.Id)
                .Select(x => new CatalogItemDto(x.Id, "", x.Name, null, null, x.DefaultFactor, 0, false, false, x.IsActive, false))
                .ToListAsync(ct),
            "expenseCategories" => await GetExpenseCategoriesAsync(db, ct),
            "purchaseCostTypes" => await GetPurchaseCostTypesAsync(db, ct),
            "customerGroups" => await db.CustomerGroups.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
                .Select(x => new CatalogItemDto(x.Id, x.Code, x.Name, null, null, x.DefaultCreditLimit, x.DefaultPaymentDays, false, true, x.IsActive, true))
                .ToListAsync(ct),
            "vietqrBanks" => await GetVietQrBanksAsync(db, ct),
            _ => []
        };
    }

    public async Task<DomainResult<bool>> UpsertCatalogItemAsync(string key, CatalogItemDto item, CancellationToken ct = default)
    {
        var name = item.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
            return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Tên mục không được để trống.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        string? renamedOldLocation = null;

        switch (key)
        {
            case "categories":
            {
                if (name.Length > 120)
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Tên nhóm hàng tối đa 120 ký tự.");
                var dup = await db.Categories.AnyAsync(x => x.Name.ToLower() == name.ToLower() && x.Id != item.Id, ct);
                if (dup) return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, $"Nhóm hàng \"{name}\" đã tồn tại.");
                if (item.Id > 0)
                {
                    var e = await db.Categories.FirstOrDefaultAsync(x => x.Id == item.Id, ct);
                    if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy nhóm hàng.");
                    e.Name = name;
                }
                else
                {
                    db.Categories.Add(new Category { Name = name, IsActive = true });
                }
                break;
            }
            case "locations":
            {
                if (name.Length > 100)
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Tên vị trí kệ tối đa 100 ký tự.");
                var cleanZone = NullIfEmpty(item.Extra1);
                if (cleanZone is { Length: > 120 })
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Khu vực kệ tối đa 120 ký tự.");
                var dup = await db.StorageLocations.AnyAsync(x => x.Name.ToLower() == name.ToLower() && x.Id != item.Id, ct);
                if (dup) return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, $"Vị trí \"{name}\" đã tồn tại.");
                if (item.Id > 0)
                {
                    var e = await db.StorageLocations.FirstOrDefaultAsync(x => x.Id == item.Id, ct);
                    if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy vị trí kệ.");
                    if (!string.Equals(e.Name, name, StringComparison.Ordinal))
                        renamedOldLocation = e.Name;
                    e.Name = name;
                    e.Zone = cleanZone;
                }
                else
                {
                    db.StorageLocations.Add(new StorageLocation { Name = name, Zone = cleanZone, IsActive = true });
                }
                break;
            }
            case "uomTemplates":
            {
                if (name.Length > 50)
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Tên đơn vị mẫu tối đa 50 ký tự.");
                if (item.Numeric1 > ValidationLimits.MaxQty)
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Số quy đổi vượt giới hạn cho phép.");
                var factor = MoneyMath.RoundQty(item.Numeric1);
                if (factor <= 0m)
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Số quy đổi phải lớn hơn 0.");
                var dup = await db.UomTemplates.AnyAsync(x => x.Name.ToLower() == name.ToLower() && x.Id != item.Id, ct);
                if (dup) return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, $"Đơn vị \"{name}\" đã tồn tại.");
                if (item.Id > 0)
                {
                    var e = await db.UomTemplates.FirstOrDefaultAsync(x => x.Id == item.Id, ct);
                    if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy đơn vị mẫu.");
                    e.Name = name;
                    e.DefaultFactor = factor;
                }
                else
                {
                    db.UomTemplates.Add(new UomTemplate { Name = name, DefaultFactor = factor, IsActive = true });
                }
                break;
            }
            case "expenseCategories":
            {
                if (name.Length > 150)
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Tên danh mục chi phí tối đa 150 ký tự.");
                var dup = await db.ExpenseCategories.AnyAsync(x => x.Name.ToLower() == name.ToLower() && x.Id != item.Id, ct);
                if (dup) return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, $"Danh mục chi phí \"{name}\" đã tồn tại.");
                var scope = item.Extra1 is SegmentScopes.Retail or SegmentScopes.Wholesale or SegmentScopes.Shared
                    ? item.Extra1
                    : SegmentScopes.Shared;
                if (item.Id > 0)
                {
                    var e = await db.ExpenseCategories.FirstOrDefaultAsync(x => x.Id == item.Id, ct);
                    if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy danh mục chi phí.");
                    if (e.IsSystem)
                    {
                        if (!string.Equals(e.Name, name, StringComparison.Ordinal) || e.DefaultIncludeInPnl != item.Bool1)
                            return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Không thể đổi tên hoặc cách tính Lãi/Lỗ của mục mặc định.");
                    }
                    else
                    {
                        e.Name = name;
                        e.DefaultIncludeInPnl = item.Bool1;
                    }
                    e.DefaultSegmentScope = scope;
                }
                else
                {
                    db.ExpenseCategories.Add(new ExpenseCategory
                    {
                        Name = name,
                        DefaultIncludeInPnl = item.Bool1,
                        DefaultSegmentScope = scope,
                        IsSystem = false,
                        IsActive = true
                    });
                }
                break;
            }
            case "purchaseCostTypes":
            {
                if (name.Length > 150)
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Tên loại chi phí tối đa 150 ký tự.");
                var dup = await db.PurchaseCostTypes.AnyAsync(x => x.Name.ToLower() == name.ToLower() && x.Id != item.Id, ct);
                if (dup) return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, $"Loại phí \"{name}\" đã tồn tại.");
                var paidTo = item.Extra1 == PurchaseCostPaidTo.Supplier ? PurchaseCostPaidTo.Supplier : PurchaseCostPaidTo.Carrier;
                if (item.Id > 0)
                {
                    var e = await db.PurchaseCostTypes.FirstOrDefaultAsync(x => x.Id == item.Id, ct);
                    if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy loại phí.");
                    e.Name = name;
                    e.DefaultPaidTo = paidTo;
                }
                else
                {
                    db.PurchaseCostTypes.Add(new PurchaseCostType { Name = name, DefaultPaidTo = paidTo, IsActive = true });
                }
                break;
            }
            case "customerGroups":
            {
                if (item.Id <= 0)
                    return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Không cho phép thêm mới ngoài 4 nhóm khách chuẩn.");
                if (name.Length > 100)
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Tên nhóm khách hàng tối đa 100 ký tự.");
                if (item.Numeric1 < 0 || item.Numeric1 > ValidationLimits.MaxVnd || item.Int1 < 0 || item.Int1 > ValidationLimits.MaxPaymentDays)
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Giới hạn nợ hoặc số ngày cho nợ nằm ngoài giới hạn hợp lệ (0–3650 ngày).");
                var e = await db.CustomerGroups.FirstOrDefaultAsync(x => x.Id == item.Id, ct);
                if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy nhóm khách hàng.");
                e.Name = name;
                e.DefaultCreditLimit = MoneyMath.RoundVnd(item.Numeric1);
                e.DefaultPaymentDays = item.Int1;
                break;
            }
            case "vietqrBanks":
            {
                var shortName = item.Extra1?.Trim().ToUpperInvariant() ?? string.Empty;
                var bin = item.Extra2?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(shortName) || string.IsNullOrWhiteSpace(bin))
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Vui lòng nhập đầy đủ Tên viết tắt và Mã ngân hàng.");
                if (shortName.Length > 30 || name.Length > 150)
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Tên ngân hàng vượt quá độ dài tối đa.");
                if (bin.Length < 6 || bin.Length > 20 || !bin.All(char.IsDigit))
                    return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Mã ngân hàng phải gồm 6–20 chữ số.");
                var dup = await db.VietQrBanks.AnyAsync(x => (x.Bin == bin || x.ShortName == shortName) && x.Id != item.Id, ct);
                if (dup) return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Mã ngân hàng hoặc tên viết tắt đã tồn tại.");
                if (item.Id > 0)
                {
                    var e = await db.VietQrBanks.FirstOrDefaultAsync(x => x.Id == item.Id, ct);
                    if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy ngân hàng.");
                    e.ShortName = shortName;
                    e.Name = name;
                    e.Bin = bin;
                }
                else
                {
                    db.VietQrBanks.Add(new VietQrBank { ShortName = shortName, Name = name, Bin = bin, IsActive = true });
                }
                break;
            }
            default:
                return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Danh mục không hợp lệ.");
        }

        try
        {
            if (renamedOldLocation is not null)
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                await db.SaveChangesAsync(ct);
                await db.Products
                    .Where(p => p.StorageLocation == renamedOldLocation)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.StorageLocation, name), ct);
                await tx.CommitAsync(ct);
            }
            else
            {
                await db.SaveChangesAsync(ct);
            }
            return DomainResult<bool>.Ok(true);
        }
        catch (DbUpdateException ex)
        {
            return DbExceptionMapper.FailResult<bool>(ex, "Dữ liệu danh mục bị trùng lặp hoặc không hợp lệ.");
        }
    }

    public async Task<DomainResult<bool>> ToggleCatalogActiveAsync(string key, long id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        switch (key)
        {
            case "categories":
            {
                var e = await db.Categories.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy mục.");
                e.IsActive = !e.IsActive;
                break;
            }
            case "locations":
            {
                var e = await db.StorageLocations.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy mục.");
                e.IsActive = !e.IsActive;
                break;
            }
            case "uomTemplates":
            {
                var e = await db.UomTemplates.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy mục.");
                e.IsActive = !e.IsActive;
                break;
            }
            case "expenseCategories":
            {
                var e = await db.ExpenseCategories.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy mục.");
                if (e.IsSystem) return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Không thể ngừng danh mục hệ thống.");
                e.IsActive = !e.IsActive;
                break;
            }
            case "purchaseCostTypes":
            {
                var e = await db.PurchaseCostTypes.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy mục.");
                e.IsActive = !e.IsActive;
                break;
            }
            case "vietqrBanks":
            {
                var e = await db.VietQrBanks.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (e is null) return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy mục.");
                e.IsActive = !e.IsActive;
                break;
            }
            default:
                return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Không hỗ trợ đổi trạng thái danh mục này.");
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

    public async Task<DomainResult<bool>> DeleteCatalogItemAsync(string key, long id, CancellationToken ct = default)
    {
        var current = (await GetCatalogItemsAsync(key, ct)).FirstOrDefault(x => x.Id == id);
        if (current is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy mục cần xóa.");

        if (current.IsSystem || current.HasTransactions)
            return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Mục đã có dữ liệu liên quan, chỉ có thể chuyển Ngừng dùng.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        switch (key)
        {
            case "categories":
                db.Categories.Remove(new Category { Id = id });
                break;
            case "locations":
                db.StorageLocations.Remove(new StorageLocation { Id = id });
                break;
            case "uomTemplates":
                db.UomTemplates.Remove(new UomTemplate { Id = id });
                break;
            case "expenseCategories":
                db.ExpenseCategories.Remove(new ExpenseCategory { Id = id });
                break;
            case "purchaseCostTypes":
                db.PurchaseCostTypes.Remove(new PurchaseCostType { Id = id });
                break;
            case "vietqrBanks":
                db.VietQrBanks.Remove(new VietQrBank { Id = id });
                break;
            default:
                return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Không cho phép xóa danh mục này.");
        }

        try
        {
            await db.SaveChangesAsync(ct);
            return DomainResult<bool>.Ok(true);
        }
        catch (DbUpdateException)
        {
            return DomainResult<bool>.Fail(DomainErrorCodes.Conflict, "Mục đã có dữ liệu liên quan, chỉ có thể chuyển Ngừng dùng.");
        }
    }

    private static async Task<IReadOnlyList<CatalogItemDto>> GetCategoriesAsync(AppDbContext db, CancellationToken ct)
    {
        var cats = await db.Categories.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var usedIds = (await db.Products.AsNoTracking()
            .Where(p => p.CategoryId.HasValue)
            .Select(p => p.CategoryId!.Value)
            .Distinct()
            .ToListAsync(ct)).ToHashSet();
        return cats.Select(c => new CatalogItemDto(c.Id, "", c.Name, null, null, 0, 0, false, false, c.IsActive, usedIds.Contains(c.Id))).ToList();
    }

    private static async Task<IReadOnlyList<CatalogItemDto>> GetLocationsAsync(AppDbContext db, CancellationToken ct)
    {
        var locs = await db.StorageLocations.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var usedNames = (await db.Products.AsNoTracking()
            .Where(p => p.StorageLocation != null)
            .Select(p => p.StorageLocation!)
            .Distinct()
            .ToListAsync(ct)).ToHashSet();
        return locs.Select(l => new CatalogItemDto(l.Id, "", l.Name, l.Zone, null, 0, 0, false, false, l.IsActive, usedNames.Contains(l.Name))).ToList();
    }

    private static async Task<IReadOnlyList<CatalogItemDto>> GetExpenseCategoriesAsync(AppDbContext db, CancellationToken ct)
    {
        var rows = await db.ExpenseCategories.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var usedIds = (await db.CashTransactions.AsNoTracking()
            .Where(t => t.ExpenseCategoryId.HasValue)
            .Select(t => t.ExpenseCategoryId!.Value)
            .Distinct()
            .ToListAsync(ct)).ToHashSet();
        return rows.Select(e => new CatalogItemDto(
            e.Id, "", e.Name, e.DefaultSegmentScope, null, 0, 0, e.DefaultIncludeInPnl, e.IsSystem, e.IsActive, usedIds.Contains(e.Id))).ToList();
    }

    private static async Task<IReadOnlyList<CatalogItemDto>> GetPurchaseCostTypesAsync(AppDbContext db, CancellationToken ct)
    {
        var rows = await db.PurchaseCostTypes.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var usedNames = (await db.PurchaseOrderCosts.AsNoTracking()
            .Select(c => c.CostType)
            .Distinct()
            .ToListAsync(ct)).ToHashSet();
        return rows.Select(p => new CatalogItemDto(
            p.Id, "", p.Name, p.DefaultPaidTo, null, 0, 0, false, false, p.IsActive, usedNames.Contains(p.Name))).ToList();
    }

    private static async Task<IReadOnlyList<CatalogItemDto>> GetVietQrBanksAsync(AppDbContext db, CancellationToken ct)
    {
        var rows = await db.VietQrBanks.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var usedBin = await db.StoreSettings.AsNoTracking().Where(s => s.Id == 1).Select(s => s.VietQrBankBin).FirstOrDefaultAsync(ct);
        return rows.Select(b => new CatalogItemDto(
            b.Id, b.ShortName, b.Name, b.ShortName, b.Bin, 0, 0, false, false, b.IsActive, b.Bin == usedBin)).ToList();
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
