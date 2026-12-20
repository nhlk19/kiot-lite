namespace KiotLite.Web.Domain.Entities;

public class FundAccount
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string AccountType { get; set; } = "CASH";
    public string? BankName { get; set; }
    public string? AccountNo { get; set; }
    public decimal OpeningBalance { get; set; }
    public decimal CurrentBalance { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class ExpenseCategory
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool DefaultIncludeInPnl { get; set; } = true;
    public string DefaultSegmentScope { get; set; } = "SHARED";
    public bool IsSystem { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class CashTransaction
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public long FundAccountId { get; set; }
    public string TxType { get; set; } = "INCOME";
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public DateTimeOffset TxDate { get; set; }
    public long? ExpenseCategoryId { get; set; }
    public bool IncludeInPnl { get; set; }
    public string SegmentScope { get; set; } = "SHARED";
    public string SourceType { get; set; } = "MANUAL";
    public string? RefType { get; set; }
    public long? RefId { get; set; }
    public string? RefCode { get; set; }
    public long? PairTxId { get; set; }
    public bool IsReversed { get; set; }
    public string? Note { get; set; }
    public string SearchText { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }

    public FundAccount FundAccount { get; set; } = null!;
    public ExpenseCategory? ExpenseCategory { get; set; }
    public CashTransaction? PairTx { get; set; }
}
