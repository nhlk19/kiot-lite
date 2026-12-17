using KiotLite.Web.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Data;

/// <summary>
/// Atomic document code generation and ordered row-level pessimistic locking helpers (SDD 3.3).
/// Always invoke inside an open database transaction.
/// </summary>
public static class DbTransactionHelpers
{
    public static async Task<string> NextDocumentCodeAsync(
        AppDbContext db,
        string docType,
        DateOnly docDate,
        CancellationToken ct = default)
    {
        return await db.Database
            .SqlQuery<string>($"SELECT public.next_document_code({docType}, {docDate}) AS \"Value\"")
            .FirstAsync(ct);
    }

    public static async Task<Dictionary<long, Product>> LockProductsAscAsync(
        AppDbContext db,
        IEnumerable<long> productIds,
        CancellationToken ct = default)
    {
        var sortedIds = productIds.Distinct().OrderBy(id => id).ToArray();
        if (sortedIds.Length == 0)
            return [];

        var locked = await db.Products
            .FromSqlInterpolated($"SELECT * FROM products WHERE id = ANY({sortedIds}) ORDER BY id ASC FOR UPDATE")
            .ToListAsync(ct);

        return locked.ToDictionary(p => p.Id);
    }

    public static async Task<Dictionary<long, FundAccount>> LockFundAccountsAscAsync(
        AppDbContext db,
        IEnumerable<long> accountIds,
        CancellationToken ct = default)
    {
        var sortedIds = accountIds.Distinct().OrderBy(id => id).ToArray();
        if (sortedIds.Length == 0)
            return [];

        var locked = await db.FundAccounts
            .FromSqlInterpolated($"SELECT * FROM fund_accounts WHERE id = ANY({sortedIds}) ORDER BY id ASC FOR UPDATE")
            .ToListAsync(ct);

        return locked.ToDictionary(a => a.Id);
    }

    public static string EscapeLikePattern(string raw) =>
        raw.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");
}
