namespace KiotLite.Web.Domain.Entities;

public class OrderPayment
{
    public long Id { get; set; }
    public string RefType { get; set; } = string.Empty;
    public long RefId { get; set; }
    public string PaymentPhase { get; set; } = "CHECKOUT";
    public long FundAccountId { get; set; }
    public decimal Amount { get; set; }
    public decimal? CashTendered { get; set; }
    public DateTimeOffset PaymentDate { get; set; }
    public long CashTransactionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public FundAccount FundAccount { get; set; } = null!;
    public CashTransaction CashTransaction { get; set; } = null!;
}

public class DebtPayment
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string PartyType { get; set; } = "CUSTOMER";
    public long PartyId { get; set; }
    public string Mode { get; set; } = "FIFO";
    public decimal TotalAmount { get; set; }
    public DateTimeOffset PaymentDate { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public ICollection<DebtPaymentAllocation> Allocations { get; set; } = [];
}

public class DebtPaymentAllocation
{
    public long Id { get; set; }
    public long DebtPaymentId { get; set; }
    public string TargetType { get; set; } = string.Empty;
    public long TargetId { get; set; }
    public decimal AllocatedAmount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public DebtPayment DebtPayment { get; set; } = null!;
}

public class StockTake
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string ScopeType { get; set; } = "ALL";
    public string? ScopeLocation { get; set; }
    public DateTimeOffset TakeDate { get; set; }
    public string Status { get; set; } = "DRAFT";
    public decimal TotalDiffQty { get; set; }
    public decimal TotalDiffValue { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset? BalancedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<StockTakeItem> Items { get; set; } = [];
}

public class StockTakeItem
{
    public long Id { get; set; }
    public long StockTakeId { get; set; }
    public long ProductId { get; set; }
    public long? CountedUomId { get; set; }
    public decimal CountedQty { get; set; }
    public decimal SystemOnHandQty { get; set; }
    public decimal ActualBaseQty { get; set; }
    public decimal DiffBaseQty { get; set; }
    public decimal AvgCostSnapshot { get; set; }
    public decimal DiffValue { get; set; }
    public string? ReasonNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public StockTake StockTake { get; set; } = null!;
    public Product Product { get; set; } = null!;
    public ProductUom? CountedUom { get; set; }
}

public class InventoryLedger
{
    public long Id { get; set; }
    public long ProductId { get; set; }
    public string ChangeType { get; set; } = string.Empty;
    public decimal QtyDelta { get; set; }
    public decimal BalanceAfter { get; set; }
    public decimal UnitCost { get; set; }
    public string RefType { get; set; } = string.Empty;
    public long RefId { get; set; }
    public string RefCode { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }

    public Product Product { get; set; } = null!;
}
