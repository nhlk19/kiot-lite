namespace KiotLite.Web.Domain.Entities;

public class Supplier
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? BankInfo { get; set; }
    public int DefaultPaymentDays { get; set; }
    public decimal CurrentDebt { get; set; }
    public bool IsActive { get; set; } = true;
    public string SearchText { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class PurchaseCostType
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string DefaultPaidTo { get; set; } = "CARRIER";
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class PurchaseOrder
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public long SupplierId { get; set; }
    public DateTimeOffset OrderDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public string Status { get; set; } = "DRAFT";
    public string PaymentStatus { get; set; } = "UNPAID";
    public string AllocationMethod { get; set; } = "BY_VALUE";
    public decimal SubtotalAfterItemCk { get; set; }
    public string OrderDiscountType { get; set; } = "AMOUNT";
    public decimal OrderDiscountValue { get; set; }
    public decimal OrderDiscountAmount { get; set; }
    public decimal NetGoodsTotal { get; set; }
    public decimal SupplierCostTotal { get; set; }
    public decimal CarrierCostTotal { get; set; }
    public decimal TotalPayable { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RemainingDebt { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Supplier Supplier { get; set; } = null!;
    public ICollection<PurchaseOrderItem> Items { get; set; } = [];
    public ICollection<PurchaseOrderCost> Costs { get; set; } = [];
}

public class PurchaseOrderItem
{
    public long Id { get; set; }
    public long PurchaseOrderId { get; set; }
    public long ProductId { get; set; }
    public long UomId { get; set; }
    public string UomNameSnapshot { get; set; } = string.Empty;
    public decimal UomFactor { get; set; }
    public decimal Qty { get; set; }
    public decimal BaseQty { get; set; }
    public decimal VendorCost { get; set; }
    public string ItemDiscountType { get; set; } = "AMOUNT";
    public decimal ItemDiscountValue { get; set; }
    public decimal ItemDiscountAmount { get; set; }
    public decimal AllocOrderDiscount { get; set; }
    public decimal NetGoodsAmount { get; set; }
    public decimal AllocPurchaseCost { get; set; }
    public decimal ActualUnitCost { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public PurchaseOrder PurchaseOrder { get; set; } = null!;
    public Product Product { get; set; } = null!;
    public ProductUom Uom { get; set; } = null!;
}

public class PurchaseOrderCost
{
    public long Id { get; set; }
    public long PurchaseOrderId { get; set; }
    public string CostType { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Amount { get; set; }
    public string PaidTo { get; set; } = "CARRIER";
    public long? FundAccountId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public PurchaseOrder PurchaseOrder { get; set; } = null!;
    public FundAccount? FundAccount { get; set; }
}

public class PurchaseReturn
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public long SupplierId { get; set; }
    public long? PurchaseOrderId { get; set; }
    public DateTimeOffset ReturnDate { get; set; }
    public string Status { get; set; } = "DRAFT";
    public decimal TotalReturnAmount { get; set; }
    public decimal TotalCostOut { get; set; }
    public decimal ReturnVariance { get; set; }
    public string SettlementMode { get; set; } = "OFFSET_AP";
    public decimal ApOffsetAmount { get; set; }
    public decimal CashRefundAmount { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Supplier Supplier { get; set; } = null!;
    public PurchaseOrder? PurchaseOrder { get; set; }
    public ICollection<PurchaseReturnItem> Items { get; set; } = [];
}

public class PurchaseReturnItem
{
    public long Id { get; set; }
    public long PurchaseReturnId { get; set; }
    public long? PurchaseOrderItemId { get; set; }
    public long ProductId { get; set; }
    public long UomId { get; set; }
    public decimal UomFactor { get; set; }
    public decimal Qty { get; set; }
    public decimal BaseQty { get; set; }
    public decimal ReturnUnitPrice { get; set; }
    public decimal LineTotal { get; set; }
    public decimal AvgCostSnapshot { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public PurchaseReturn PurchaseReturn { get; set; } = null!;
    public PurchaseOrderItem? PurchaseOrderItem { get; set; }
    public Product Product { get; set; } = null!;
    public ProductUom Uom { get; set; } = null!;
}
