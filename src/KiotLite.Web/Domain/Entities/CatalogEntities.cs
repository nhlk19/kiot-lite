namespace KiotLite.Web.Domain.Entities;

public class Category
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class StorageLocation
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Zone { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class Product
{
    public long Id { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public long? CategoryId { get; set; }
    public string? StorageLocation { get; set; }
    public string BaseUomName { get; set; } = string.Empty;
    public decimal OnHandQty { get; set; }
    public decimal ReservedQty { get; set; }
    public decimal AvgCostPrice { get; set; }
    public decimal MinStock { get; set; }
    public decimal? MaxStock { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public string SearchText { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Category? Category { get; set; }
    public ICollection<ProductUom> Uoms { get; set; } = [];
    public ICollection<ProductImage> Images { get; set; } = [];
}

public class ProductUom
{
    public long Id { get; set; }
    public long ProductId { get; set; }
    public string UomName { get; set; } = string.Empty;
    public decimal Factor { get; set; } = 1m;
    public bool IsBase { get; set; }
    public string? Barcode { get; set; }
    public bool AllowSale { get; set; } = true;
    public bool IsDefaultPurchase { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Product Product { get; set; } = null!;
}

public class ProductImage
{
    public long Id { get; set; }
    public long ProductId { get; set; }
    public string ObjectKey { get; set; } = string.Empty;
    public string ThumbnailKey { get; set; } = string.Empty;
    public bool IsPrimary { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Product Product { get; set; } = null!;
}
