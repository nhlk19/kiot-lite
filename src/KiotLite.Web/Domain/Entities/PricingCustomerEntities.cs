namespace KiotLite.Web.Domain.Entities;

public class CustomerGroup
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal DefaultCreditLimit { get; set; }
    public int DefaultPaymentDays { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class ProductGroupPrice
{
    public long Id { get; set; }
    public long ProductId { get; set; }
    public long UomId { get; set; }
    public long CustomerGroupId { get; set; }
    public decimal Price { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Product Product { get; set; } = null!;
    public ProductUom Uom { get; set; } = null!;
    public CustomerGroup CustomerGroup { get; set; } = null!;
}

public class ProductTieredPrice
{
    public long Id { get; set; }
    public long ProductId { get; set; }
    public long UomId { get; set; }
    public long? TargetGroupId { get; set; }
    public decimal MinQty { get; set; }
    public string? TierName { get; set; }
    public string DiscountType { get; set; } = "FIXED_PRICE";
    public decimal DiscountValue { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Product Product { get; set; } = null!;
    public ProductUom Uom { get; set; } = null!;
    public CustomerGroup? TargetGroup { get; set; }
}

public class Customer
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public long GroupId { get; set; }
    public string? Address { get; set; }
    public decimal FixedDiscountPct { get; set; }
    public decimal CreditLimit { get; set; }
    public int DefaultPaymentDays { get; set; }
    public decimal CurrentDebt { get; set; }
    public decimal CreditBalance { get; set; }
    public bool IsActive { get; set; } = true;
    public string SearchText { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public CustomerGroup Group { get; set; } = null!;
    public ICollection<CustomerCustomPrice> CustomPrices { get; set; } = [];
}

public class CustomerCustomPrice
{
    public long Id { get; set; }
    public long CustomerId { get; set; }
    public long ProductId { get; set; }
    public long UomId { get; set; }
    public decimal CustomPrice { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Customer Customer { get; set; } = null!;
    public Product Product { get; set; } = null!;
    public ProductUom Uom { get; set; } = null!;
}
