namespace KiotLite.Web.Domain.Entities;

public class SalesOrder
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public long CustomerId { get; set; }
    public long CustomerGroupIdSnapshot { get; set; }
    public DateTimeOffset OrderDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public string Status { get; set; } = "DRAFT";
    public string PaymentStatus { get; set; } = "UNPAID";
    public decimal SubtotalAmount { get; set; }
    public string OrderDiscountType { get; set; } = "AMOUNT";
    public decimal OrderDiscountValue { get; set; }
    public decimal OrderDiscountAmount { get; set; }
    public decimal CreditUsedAmount { get; set; }
    public decimal OrderTotal { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RemainingDebt { get; set; }
    public bool IsCreditOverride { get; set; }
    public string? CreditOverrideNote { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Customer Customer { get; set; } = null!;
    public CustomerGroup CustomerGroupSnapshot { get; set; } = null!;
    public ICollection<SalesOrderItem> Items { get; set; } = [];
}

public class SalesOrderItem
{
    public long Id { get; set; }
    public long SalesOrderId { get; set; }
    public long ProductId { get; set; }
    public long UomId { get; set; }
    public string UomNameSnapshot { get; set; } = string.Empty;
    public decimal UomFactor { get; set; }
    public decimal Qty { get; set; }
    public decimal BaseQty { get; set; }
    public decimal UnitPrice { get; set; }
    public string PriceRuleType { get; set; } = "RETAIL_BASE";
    public bool IsManualPrice { get; set; }
    public string LineDiscountType { get; set; } = "AMOUNT";
    public decimal LineDiscountValue { get; set; }
    public decimal LineDiscountAmount { get; set; }
    public decimal LineTotal { get; set; }
    public decimal CostPriceSnapshot { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public SalesOrder SalesOrder { get; set; } = null!;
    public Product Product { get; set; } = null!;
    public ProductUom Uom { get; set; } = null!;
}

public class SalesReturn
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public long SalesOrderId { get; set; }
    public long CustomerId { get; set; }
    public DateTimeOffset ReturnDate { get; set; }
    public string Status { get; set; } = "DRAFT";
    public decimal TotalReturnAmount { get; set; }
    public string RefundMode { get; set; } = "OFFSET_AR";
    public decimal ArOffsetAmount { get; set; }
    public decimal CreditAddedAmount { get; set; }
    public decimal CashRefundAmount { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public SalesOrder SalesOrder { get; set; } = null!;
    public Customer Customer { get; set; } = null!;
    public ICollection<SalesReturnItem> Items { get; set; } = [];
}

public class SalesReturnItem
{
    public long Id { get; set; }
    public long SalesReturnId { get; set; }
    public long SalesOrderItemId { get; set; }
    public long ProductId { get; set; }
    public long UomId { get; set; }
    public decimal UomFactor { get; set; }
    public decimal Qty { get; set; }
    public decimal BaseQty { get; set; }
    public decimal ReturnUnitPrice { get; set; }
    public decimal LineTotal { get; set; }
    public decimal OrigCostSnapshot { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public SalesReturn SalesReturn { get; set; } = null!;
    public SalesOrderItem SalesOrderItem { get; set; } = null!;
    public Product Product { get; set; } = null!;
    public ProductUom Uom { get; set; } = null!;
}
