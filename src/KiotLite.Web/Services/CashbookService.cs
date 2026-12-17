using FluentValidation;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Services;

#region DTOs

public sealed record CashbookWalletCardDto(
    long Id,
    string Code,
    string Name,
    string AccountType,
    string? BankName,
    string? AccountNo,
    decimal OpeningBalance,
    decimal TotalIn,
    decimal TotalOut,
    decimal CurrentBalance,
    bool IsActive);

public sealed record CashbookExpenseCategoryOptionDto(
    long Id,
    string Name,
    bool DefaultIncludeInPnl,
    string DefaultSegmentScope);

public sealed record CashTransactionRowDto(
    long Id,
    string Code,
    long FundAccountId,
    string FundAccountName,
    string TxType,
    decimal Amount,
    decimal BalanceAfter,
    DateTimeOffset TxDate,
    long? ExpenseCategoryId,
    string? ExpenseCategoryName,
    bool IncludeInPnl,
    string SegmentScope,
    string SourceType,
    string? RefType,
    long? RefId,
    string? RefCode,
    long? PairTxId,
    bool IsReversed,
    string? Note);

public sealed record CashbookFilterRequest(
    string? Search = null,
    long? FundAccountId = null,
    string TxType = "ALL",
    string SourceFilter = "ALL",
    long? ExpenseCategoryId = null,
    string PnlFilter = "ALL",
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int MaxRows = 300);

public sealed record CashbookSummaryDto(
    IReadOnlyList<CashbookWalletCardDto> Wallets,
    IReadOnlyList<CashbookExpenseCategoryOptionDto> ExpenseCategories,
    IReadOnlyList<CashTransactionRowDto> Transactions);

public sealed record CreateCashVoucherRequest(
    long FundAccountId,
    decimal Amount,
    DateOnly? TxDate,
    long? ExpenseCategoryId,
    bool IncludeInPnl,
    string SegmentScope,
    string? Note);

public sealed record CashTransferRequest(
    long FromAccountId,
    long ToAccountId,
    decimal Amount,
    DateOnly? TxDate,
    string? Note);

public sealed record CashVoucherResultDto(
    long TransactionId,
    string Code,
    decimal NewWalletBalance);

public sealed record CashTransferResultDto(
    long OutTxId,
    long InTxId,
    string OutCode,
    string InCode,
    decimal FromNewBalance,
    decimal ToNewBalance);

#endregion

public sealed class CashbookService(
    IDbContextFactory<AppDbContext> dbFactory,
    IValidator<CreateCashVoucherRequest> voucherValidator,
    IValidator<CashTransferRequest> transferValidator)
{
    public async Task<IReadOnlyList<PosWalletOptionDto>> GetActiveWalletsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.FundAccounts
            .AsNoTracking()
            .Where(a => a.IsActive)
            .OrderBy(a => a.Id)
            .Select(a => new PosWalletOptionDto(a.Id, a.Code, a.Name, a.AccountType, a.CurrentBalance))
            .ToListAsync(ct);
    }

    public async Task<CashbookSummaryDto> GetSummaryAndTransactionsAsync(
        CashbookFilterRequest filter,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var accounts = await db.FundAccounts
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .ToListAsync(ct);

        var totalsByAccount = await db.CashTransactions
            .AsNoTracking()
            .GroupBy(t => t.FundAccountId)
            .Select(g => new
            {
                AccountId = g.Key,
                TotalIn = g.Where(x => x.TxType == CashTxTypes.Income || x.TxType == CashTxTypes.TransferIn).Sum(x => x.Amount),
                TotalOut = g.Where(x => x.TxType == CashTxTypes.Expense || x.TxType == CashTxTypes.TransferOut).Sum(x => x.Amount)
            })
            .ToDictionaryAsync(x => x.AccountId, x => (x.TotalIn, x.TotalOut), ct);

        var walletCards = accounts.Select(a =>
        {
            var (totIn, totOut) = totalsByAccount.TryGetValue(a.Id, out var t) ? t : (0m, 0m);
            return new CashbookWalletCardDto(
                a.Id,
                a.Code,
                a.Name,
                a.AccountType,
                a.BankName,
                a.AccountNo,
                a.OpeningBalance,
                totIn,
                totOut,
                a.CurrentBalance,
                a.IsActive);
        }).ToList();

        var expenseCats = await db.ExpenseCategories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.IsSystem)
            .ThenBy(c => c.Id)
            .Select(c => new CashbookExpenseCategoryOptionDto(c.Id, c.Name, c.DefaultIncludeInPnl, c.DefaultSegmentScope))
            .ToListAsync(ct);

        var trimmed = filter.Search?.Trim();
        IQueryable<CashTransaction> baseQuery;
        if (!string.IsNullOrWhiteSpace(trimmed))
        {
            var escaped = DbTransactionHelpers.EscapeLikePattern(trimmed);
            baseQuery = db.CashTransactions.FromSqlInterpolated($"""
                SELECT t.*
                FROM cash_transactions t
                JOIN fund_accounts f ON f.id = t.fund_account_id
                LEFT JOIN expense_categories ec ON ec.id = t.expense_category_id
                WHERE (
                    public.normalize_search_text({escaped}) <> ''
                    AND public.normalize_search_text(t.code, COALESCE(t.note, ''), COALESCE(t.ref_code, ''), f.name, COALESCE(ec.name, ''))
                        LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!'
                )
                """);
        }
        else
        {
            baseQuery = db.CashTransactions;
        }

        IQueryable<CashTransaction> txQuery = baseQuery
            .AsNoTracking()
            .Include(t => t.FundAccount)
            .Include(t => t.ExpenseCategory);

        if (filter.FundAccountId.HasValue)
            txQuery = txQuery.Where(t => t.FundAccountId == filter.FundAccountId.Value);

        if (filter.TxType == "INCOME")
            txQuery = txQuery.Where(t => t.TxType == CashTxTypes.Income);
        else if (filter.TxType == "EXPENSE")
            txQuery = txQuery.Where(t => t.TxType == CashTxTypes.Expense);
        else if (filter.TxType == "TRANSFER")
            txQuery = txQuery.Where(t => t.TxType == CashTxTypes.TransferIn || t.TxType == CashTxTypes.TransferOut);

        if (filter.SourceFilter == "MANUAL")
            txQuery = txQuery.Where(t => t.SourceType == CashSourceTypes.Manual);
        else if (filter.SourceFilter == "AUTO")
            txQuery = txQuery.Where(t => t.SourceType != CashSourceTypes.Manual);

        if (filter.ExpenseCategoryId.HasValue)
            txQuery = txQuery.Where(t => t.ExpenseCategoryId == filter.ExpenseCategoryId.Value);

        if (filter.PnlFilter == "TRUE")
            txQuery = txQuery.Where(t => t.IncludeInPnl);
        else if (filter.PnlFilter == "FALSE")
            txQuery = txQuery.Where(t => !t.IncludeInPnl);

        var (normFrom, normTo) = NormalizeOptionalRange(filter.FromDate, filter.ToDate);
        if (normFrom.HasValue)
        {
            var fromUtc = VietnamClock.ToUtcDayStart(normFrom.Value);
            txQuery = txQuery.Where(t => t.TxDate >= fromUtc);
        }

        if (normTo.HasValue)
        {
            var toExclusiveUtc = VietnamClock.ToUtcDayStart(normTo.Value.AddDays(1));
            txQuery = txQuery.Where(t => t.TxDate < toExclusiveUtc);
        }

        var maxRows = Math.Clamp(filter.MaxRows, 1, 5000);
        var rows = await txQuery
            .OrderByDescending(t => t.TxDate)
            .ThenByDescending(t => t.Id)
            .Take(maxRows)
            .ToListAsync(ct);

        var dtoRows = rows.Select(t => new CashTransactionRowDto(
            t.Id,
            t.Code,
            t.FundAccountId,
            t.FundAccount.Name,
            t.TxType,
            t.Amount,
            t.BalanceAfter,
            t.TxDate,
            t.ExpenseCategoryId,
            t.ExpenseCategory?.Name,
            t.IncludeInPnl,
            t.SegmentScope,
            t.SourceType,
            t.RefType,
            t.RefId,
            t.RefCode,
            t.PairTxId,
            t.IsReversed,
            t.Note)).ToList();

        return new CashbookSummaryDto(walletCards, expenseCats, dtoRows);
    }

    public async Task<DomainResult<CashVoucherResultDto>> CreateIncomeAsync(
        CreateCashVoucherRequest req,
        CancellationToken ct = default)
    {
        return await CreateVoucherInternalAsync(CashTxTypes.Income, req, ct);
    }

    public async Task<DomainResult<CashVoucherResultDto>> CreateExpenseAsync(
        CreateCashVoucherRequest req,
        CancellationToken ct = default)
    {
        return await CreateVoucherInternalAsync(CashTxTypes.Expense, req, ct);
    }

    private async Task<DomainResult<CashVoucherResultDto>> CreateVoucherInternalAsync(
        string txType,
        CreateCashVoucherRequest req,
        CancellationToken ct)
    {
        var vr = await voucherValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<CashVoucherResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        var amount = MoneyMath.RoundVnd(req.Amount);
        if (amount <= 0m)
            return DomainResult<CashVoucherResultDto>.Fail(DomainErrorCodes.ValidationError, "Số tiền phiếu thu/chi phải lớn hơn 0.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var wallets = await DbTransactionHelpers.LockFundAccountsAscAsync(db, [req.FundAccountId], ct);
        if (!wallets.TryGetValue(req.FundAccountId, out var wallet) || !wallet.IsActive)
            return DomainResult<CashVoucherResultDto>.Fail(DomainErrorCodes.ValidationError, "Ví tiền không tồn tại hoặc đã ngừng sử dụng.");

        long? categoryId = null;
        if (req.ExpenseCategoryId.HasValue)
        {
            var cat = await db.ExpenseCategories.FirstOrDefaultAsync(c => c.Id == req.ExpenseCategoryId.Value && c.IsActive, ct);
            if (cat is null)
                return DomainResult<CashVoucherResultDto>.Fail(DomainErrorCodes.NotFound, "Danh mục chi phí không tồn tại hoặc đã ngừng.");
            categoryId = cat.Id;
        }

        var vnDate = req.TxDate ?? VietnamClock.TodayDate();
        var txUtc = VietnamClock.ToUtcDateTimestamp(vnDate);
        var docType = txType == CashTxTypes.Income ? DocTypes.CashIncome : DocTypes.CashExpense;
        var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, docType, vnDate, ct);

        wallet.CurrentBalance += txType == CashTxTypes.Income ? amount : -amount;

        var entity = new CashTransaction
        {
            Code = code,
            FundAccountId = wallet.Id,
            TxType = txType,
            Amount = amount,
            BalanceAfter = wallet.CurrentBalance,
            TxDate = txUtc,
            ExpenseCategoryId = txType == CashTxTypes.Expense ? categoryId : null,
            IncludeInPnl = req.IncludeInPnl,
            SegmentScope = req.SegmentScope,
            SourceType = CashSourceTypes.Manual,
            Note = string.IsNullOrWhiteSpace(req.Note)
                ? (txType == CashTxTypes.Income ? "Thu khác thủ công" : "Chi vận hành thủ công")
                : req.Note.Trim()
        };

        db.CashTransactions.Add(entity);
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<CashVoucherResultDto>(ex);
        }

        return DomainResult<CashVoucherResultDto>.Ok(new CashVoucherResultDto(entity.Id, code, wallet.CurrentBalance));
    }

    public async Task<DomainResult<CashTransferResultDto>> TransferAsync(
        CashTransferRequest req,
        CancellationToken ct = default)
    {
        var vr = await transferValidator.ValidateAsync(req, ct);
        if (!vr.IsValid)
            return DomainResult<CashTransferResultDto>.Fail(DomainErrorCodes.ValidationError, vr.Errors[0].ErrorMessage);

        var amount = MoneyMath.RoundVnd(req.Amount);
        if (amount <= 0m)
            return DomainResult<CashTransferResultDto>.Fail(DomainErrorCodes.ValidationError, "Số tiền chuyển quỹ phải lớn hơn 0.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var wallets = await DbTransactionHelpers.LockFundAccountsAscAsync(
            db, [req.FromAccountId, req.ToAccountId], ct);

        if (!wallets.TryGetValue(req.FromAccountId, out var fromWallet) || !fromWallet.IsActive)
            return DomainResult<CashTransferResultDto>.Fail(DomainErrorCodes.ValidationError, "Ví nguồn không tồn tại hoặc đã ngừng.");

        if (!wallets.TryGetValue(req.ToAccountId, out var toWallet) || !toWallet.IsActive)
            return DomainResult<CashTransferResultDto>.Fail(DomainErrorCodes.ValidationError, "Ví đích không tồn tại hoặc đã ngừng.");

        var vnDate = req.TxDate ?? VietnamClock.TodayDate();
        var txUtc = VietnamClock.ToUtcDateTimestamp(vnDate);

        var outCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashTransfer, vnDate, ct);
        var inCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashTransfer, vnDate, ct);

        fromWallet.CurrentBalance -= amount;
        toWallet.CurrentBalance += amount;

        var noteText = string.IsNullOrWhiteSpace(req.Note)
            ? $"Chuyển quỹ nội bộ: {fromWallet.Name} → {toWallet.Name}"
            : req.Note.Trim();

        var txOut = new CashTransaction
        {
            Code = outCode,
            FundAccountId = fromWallet.Id,
            TxType = CashTxTypes.TransferOut,
            Amount = amount,
            BalanceAfter = fromWallet.CurrentBalance,
            TxDate = txUtc,
            IncludeInPnl = false,
            SegmentScope = SegmentScopes.Shared,
            SourceType = CashSourceTypes.AutoTransfer,
            RefType = "CASH_TRANSFER",
            RefCode = inCode,
            Note = noteText
        };

        var txIn = new CashTransaction
        {
            Code = inCode,
            FundAccountId = toWallet.Id,
            TxType = CashTxTypes.TransferIn,
            Amount = amount,
            BalanceAfter = toWallet.CurrentBalance,
            TxDate = txUtc,
            IncludeInPnl = false,
            SegmentScope = SegmentScopes.Shared,
            SourceType = CashSourceTypes.AutoTransfer,
            RefType = "CASH_TRANSFER",
            RefCode = outCode,
            Note = noteText
        };

        try
        {
            db.CashTransactions.Add(txOut);
            db.CashTransactions.Add(txIn);
            await db.SaveChangesAsync(ct);

            txOut.PairTxId = txIn.Id;
            txOut.RefId = txIn.Id;
            txIn.PairTxId = txOut.Id;
            txIn.RefId = txOut.Id;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<CashTransferResultDto>(ex);
        }

        return DomainResult<CashTransferResultDto>.Ok(new CashTransferResultDto(
            txOut.Id,
            txIn.Id,
            outCode,
            inCode,
            fromWallet.CurrentBalance,
            toWallet.CurrentBalance));
    }

    public async Task<DomainResult<CashVoucherResultDto>> ReverseTransactionAsync(
        long transactionId,
        string? reason = null,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var orig = await db.CashTransactions
            .FromSqlInterpolated($"SELECT * FROM cash_transactions WHERE id = {transactionId} FOR UPDATE")
            .FirstOrDefaultAsync(ct);

        if (orig is null)
            return DomainResult<CashVoucherResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy giao dịch Sổ quỹ.");

        if (orig.SourceType != CashSourceTypes.Manual)
        {
            return DomainResult<CashVoucherResultDto>.Fail(
                DomainErrorCodes.ImmutableDocument,
                $"Phiếu {orig.Code} là giao dịch tự động hoặc phiếu đảo ngược, không thể đảo ngược trực tiếp.");
        }

        if (orig.IsReversed)
        {
            return DomainResult<CashVoucherResultDto>.Fail(
                DomainErrorCodes.ImmutableDocument,
                $"Phiếu {orig.Code} đã được tạo phiếu đảo ngược trước đó.");
        }

        if (orig.TxType is not (CashTxTypes.Income or CashTxTypes.Expense))
        {
            return DomainResult<CashVoucherResultDto>.Fail(
                DomainErrorCodes.ImmutableDocument,
                "Chỉ hỗ trợ đảo ngược phiếu Thu / Chi thủ công.");
        }

        var wallets = await DbTransactionHelpers.LockFundAccountsAscAsync(db, [orig.FundAccountId], ct);
        if (!wallets.TryGetValue(orig.FundAccountId, out var wallet))
            return DomainResult<CashVoucherResultDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy ví tiền của giao dịch.");

        var revType = orig.TxType == CashTxTypes.Income ? CashTxTypes.Expense : CashTxTypes.Income;
        var vnToday = VietnamClock.TodayDate();
        var nowUtc = VietnamClock.UtcNow;
        var revCode = await DbTransactionHelpers.NextDocumentCodeAsync(
            db,
            revType == CashTxTypes.Income ? DocTypes.CashIncome : DocTypes.CashExpense,
            vnToday,
            ct);

        wallet.CurrentBalance += revType == CashTxTypes.Income ? orig.Amount : -orig.Amount;

        var revTx = new CashTransaction
        {
            Code = revCode,
            FundAccountId = wallet.Id,
            TxType = revType,
            Amount = orig.Amount,
            BalanceAfter = wallet.CurrentBalance,
            TxDate = nowUtc,
            ExpenseCategoryId = orig.ExpenseCategoryId,
            IncludeInPnl = orig.IncludeInPnl,
            SegmentScope = orig.SegmentScope,
            SourceType = CashSourceTypes.Reversal,
            RefType = "CASH_TRANSACTION",
            RefId = orig.Id,
            RefCode = orig.Code,
            PairTxId = orig.Id,
            Note = string.IsNullOrWhiteSpace(reason)
                ? $"Đảo ngược hoàn tác cho phiếu {orig.Code}"
                : $"Đảo ngược {orig.Code}: {reason.Trim()}"
        };

        try
        {
            db.CashTransactions.Add(revTx);
            await db.SaveChangesAsync(ct);

            orig.IsReversed = true;
            orig.PairTxId = revTx.Id;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            return DbExceptionMapper.FailResult<CashVoucherResultDto>(ex);
        }

        return DomainResult<CashVoucherResultDto>.Ok(new CashVoucherResultDto(revTx.Id, revCode, wallet.CurrentBalance));
    }

    private static (DateOnly? From, DateOnly? To) NormalizeOptionalRange(DateOnly? from, DateOnly? to)
    {
        var min = new DateOnly(1900, 1, 1);
        var max = new DateOnly(2100, 12, 31);
        var f = from.HasValue ? (from.Value < min ? min : (from.Value > max ? max : from.Value)) : (DateOnly?)null;
        var t = to.HasValue ? (to.Value < min ? min : (to.Value > max ? max : to.Value)) : (DateOnly?)null;
        if (f.HasValue && t.HasValue && f.Value > t.Value)
            return (t, f);
        return (f, t);
    }
}
