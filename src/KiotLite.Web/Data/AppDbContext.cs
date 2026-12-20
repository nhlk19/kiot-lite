using KiotLite.Web.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    // TT-10: Hệ thống & cấu hình
    public DbSet<User> Users => Set<User>();
    public DbSet<StoreSetting> StoreSettings => Set<StoreSetting>();
    public DbSet<UomTemplate> UomTemplates => Set<UomTemplate>();
    public DbSet<VietQrBank> VietQrBanks => Set<VietQrBank>();
    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();

    // TT-01: Danh mục & sản phẩm
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<StorageLocation> StorageLocations => Set<StorageLocation>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductUom> ProductUoms => Set<ProductUom>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();

    // TT-02 & TT-03: Bảng giá & khách hàng
    public DbSet<CustomerGroup> CustomerGroups => Set<CustomerGroup>();
    public DbSet<ProductGroupPrice> ProductGroupPrices => Set<ProductGroupPrice>();
    public DbSet<ProductTieredPrice> ProductTieredPrices => Set<ProductTieredPrice>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerCustomPrice> CustomerCustomPrices => Set<CustomerCustomPrice>();

    // TT-09: Sổ quỹ đa tài khoản
    public DbSet<FundAccount> FundAccounts => Set<FundAccount>();
    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
    public DbSet<CashTransaction> CashTransactions => Set<CashTransaction>();

    // TT-04 & TT-05: Nhà cung cấp, nhập hàng & trả hàng NCC
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<PurchaseCostType> PurchaseCostTypes => Set<PurchaseCostType>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderItem> PurchaseOrderItems => Set<PurchaseOrderItem>();
    public DbSet<PurchaseOrderCost> PurchaseOrderCosts => Set<PurchaseOrderCost>();
    public DbSet<PurchaseReturn> PurchaseReturns => Set<PurchaseReturn>();
    public DbSet<PurchaseReturnItem> PurchaseReturnItems => Set<PurchaseReturnItem>();

    // TT-06: Bán hàng & khách trả hàng
    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();
    public DbSet<SalesOrderItem> SalesOrderItems => Set<SalesOrderItem>();
    public DbSet<SalesReturn> SalesReturns => Set<SalesReturn>();
    public DbSet<SalesReturnItem> SalesReturnItems => Set<SalesReturnItem>();

    // TT-07 & TT-08: Thanh toán, công nợ, kiểm kho & thẻ kho
    public DbSet<OrderPayment> OrderPayments => Set<OrderPayment>();
    public DbSet<DebtPayment> DebtPayments => Set<DebtPayment>();
    public DbSet<DebtPaymentAllocation> DebtPaymentAllocations => Set<DebtPaymentAllocation>();
    public DbSet<StockTake> StockTakes => Set<StockTake>();
    public DbSet<StockTakeItem> StockTakeItems => Set<StockTakeItem>();
    public DbSet<InventoryLedger> InventoryLedger => Set<InventoryLedger>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        ConfigureSystem(modelBuilder);
        ConfigureCatalog(modelBuilder);
        ConfigurePricingAndCustomers(modelBuilder);
        ConfigureCashbook(modelBuilder);
        ConfigurePurchasing(modelBuilder);
        ConfigureSales(modelBuilder);
        ConfigurePaymentsDebtAndInventory(modelBuilder);
    }

    private static void ConfigureSystem(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Username).HasColumnName("username").HasMaxLength(50).IsRequired();
            e.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(100).IsRequired();
            e.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(30);
            e.Property(x => x.PasswordHash).HasColumnName("password_hash").IsRequired();
            e.Property(x => x.FailedAttempts).HasColumnName("failed_attempts");
            e.Property(x => x.LockedUntil).HasColumnName("locked_until");
            e.Property(x => x.LastLoginAt).HasColumnName("last_login_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<StoreSetting>(e =>
        {
            e.ToTable("store_settings");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.StoreName).HasColumnName("store_name").HasMaxLength(200).IsRequired();
            e.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(30);
            e.Property(x => x.Address).HasColumnName("address");
            e.Property(x => x.LogoObjectKey).HasColumnName("logo_object_key");
            e.Property(x => x.DefaultPrintSize).HasColumnName("default_print_size").HasMaxLength(10).IsRequired();
            e.Property(x => x.ApDueSoonDays).HasColumnName("ap_due_soon_days");
            e.Property(x => x.FooterNote).HasColumnName("footer_note");
            e.Property(x => x.VietQrBankBin).HasColumnName("vietqr_bank_bin").HasMaxLength(20);
            e.Property(x => x.VietQrAccountNo).HasColumnName("vietqr_account_no").HasMaxLength(50);
            e.Property(x => x.VietQrAccountName).HasColumnName("vietqr_account_name").HasMaxLength(120);
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<UomTemplate>(e =>
        {
            e.ToTable("uom_templates");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(50).IsRequired();
            e.Property(x => x.DefaultFactor).HasColumnName("default_factor").HasPrecision(18, 4);
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<VietQrBank>(e =>
        {
            e.ToTable("vietqr_banks");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Bin).HasColumnName("bin").HasMaxLength(20).IsRequired();
            e.Property(x => x.ShortName).HasColumnName("short_name").HasMaxLength(30).IsRequired();
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<DocumentSequence>(e =>
        {
            e.ToTable("document_sequences");
            e.HasKey(x => new { x.DocType, x.PrefixDate });
            e.Property(x => x.DocType).HasColumnName("doc_type").HasMaxLength(20).IsRequired();
            e.Property(x => x.PrefixDate).HasColumnName("prefix_date").HasMaxLength(8).IsRequired();
            e.Property(x => x.LastSeq).HasColumnName("last_seq");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });
    }

    private static void ConfigureCatalog(ModelBuilder b)
    {
        b.Entity<Category>(e =>
        {
            e.ToTable("categories");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<StorageLocation>(e =>
        {
            e.ToTable("storage_locations");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
            e.Property(x => x.Zone).HasColumnName("zone").HasMaxLength(120);
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<Product>(e =>
        {
            e.ToTable("products");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Sku).HasColumnName("sku").HasMaxLength(50).IsRequired();
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(255).IsRequired();
            e.Property(x => x.CategoryId).HasColumnName("category_id");
            e.Property(x => x.StorageLocation).HasColumnName("storage_location").HasMaxLength(100);
            e.Property(x => x.BaseUomName).HasColumnName("base_uom_name").HasMaxLength(50).IsRequired();
            e.Property(x => x.OnHandQty).HasColumnName("on_hand_qty").HasPrecision(18, 4);
            e.Property(x => x.ReservedQty).HasColumnName("reserved_qty").HasPrecision(18, 4);
            e.Property(x => x.AvgCostPrice).HasColumnName("avg_cost_price").HasPrecision(18, 2);
            e.Property(x => x.MinStock).HasColumnName("min_stock").HasPrecision(18, 4);
            e.Property(x => x.MaxStock).HasColumnName("max_stock").HasPrecision(18, 4);
            e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.SearchText).HasColumnName("search_text").ValueGeneratedOnAddOrUpdate();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ProductUom>(e =>
        {
            e.ToTable("product_uoms");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ProductId).HasColumnName("product_id");
            e.Property(x => x.UomName).HasColumnName("uom_name").HasMaxLength(50).IsRequired();
            e.Property(x => x.Factor).HasColumnName("factor").HasPrecision(18, 4);
            e.Property(x => x.IsBase).HasColumnName("is_base");
            e.Property(x => x.Barcode).HasColumnName("barcode").HasMaxLength(100);
            e.Property(x => x.AllowSale).HasColumnName("allow_sale");
            e.Property(x => x.IsDefaultPurchase).HasColumnName("is_default_purchase");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.Product).WithMany(p => p.Uoms).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ProductImage>(e =>
        {
            e.ToTable("product_images");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ProductId).HasColumnName("product_id");
            e.Property(x => x.ObjectKey).HasColumnName("object_key").IsRequired();
            e.Property(x => x.ThumbnailKey).HasColumnName("thumbnail_key").IsRequired();
            e.Property(x => x.IsPrimary).HasColumnName("is_primary");
            e.Property(x => x.SortOrder).HasColumnName("sort_order");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.Product).WithMany(p => p.Images).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigurePricingAndCustomers(ModelBuilder b)
    {
        b.Entity<CustomerGroup>(e =>
        {
            e.ToTable("customer_groups");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(30).IsRequired();
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
            e.Property(x => x.DefaultCreditLimit).HasColumnName("default_credit_limit").HasPrecision(18, 0);
            e.Property(x => x.DefaultPaymentDays).HasColumnName("default_payment_days");
            e.Property(x => x.SortOrder).HasColumnName("sort_order");
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<ProductGroupPrice>(e =>
        {
            e.ToTable("product_group_prices");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ProductId).HasColumnName("product_id");
            e.Property(x => x.UomId).HasColumnName("uom_id");
            e.Property(x => x.CustomerGroupId).HasColumnName("customer_group_id");
            e.Property(x => x.Price).HasColumnName("price").HasPrecision(18, 0);
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Uom).WithMany().HasForeignKey(x => x.UomId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.CustomerGroup).WithMany().HasForeignKey(x => x.CustomerGroupId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ProductTieredPrice>(e =>
        {
            e.ToTable("product_tiered_prices");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ProductId).HasColumnName("product_id");
            e.Property(x => x.UomId).HasColumnName("uom_id");
            e.Property(x => x.TargetGroupId).HasColumnName("target_group_id");
            e.Property(x => x.MinQty).HasColumnName("min_qty").HasPrecision(18, 4);
            e.Property(x => x.TierName).HasColumnName("tier_name").HasMaxLength(120);
            e.Property(x => x.DiscountType).HasColumnName("discount_type").HasMaxLength(20).IsRequired();
            e.Property(x => x.DiscountValue).HasColumnName("discount_value").HasPrecision(18, 2);
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Uom).WithMany().HasForeignKey(x => x.UomId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.TargetGroup).WithMany().HasForeignKey(x => x.TargetGroupId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Customer>(e =>
        {
            e.ToTable("customers");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(30).IsRequired();
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            e.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(30);
            e.Property(x => x.GroupId).HasColumnName("group_id");
            e.Property(x => x.Address).HasColumnName("address");
            e.Property(x => x.FixedDiscountPct).HasColumnName("fixed_discount_pct").HasPrecision(5, 2);
            e.Property(x => x.CreditLimit).HasColumnName("credit_limit").HasPrecision(18, 0);
            e.Property(x => x.DefaultPaymentDays).HasColumnName("default_payment_days");
            e.Property(x => x.CurrentDebt).HasColumnName("current_debt").HasPrecision(18, 0);
            e.Property(x => x.CreditBalance).HasColumnName("credit_balance").HasPrecision(18, 0);
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.SearchText).HasColumnName("search_text").ValueGeneratedOnAddOrUpdate();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.Group).WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<CustomerCustomPrice>(e =>
        {
            e.ToTable("customer_custom_prices");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.CustomerId).HasColumnName("customer_id");
            e.Property(x => x.ProductId).HasColumnName("product_id");
            e.Property(x => x.UomId).HasColumnName("uom_id");
            e.Property(x => x.CustomPrice).HasColumnName("custom_price").HasPrecision(18, 0);
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.Customer).WithMany(c => c.CustomPrices).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Uom).WithMany().HasForeignKey(x => x.UomId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureCashbook(ModelBuilder b)
    {
        b.Entity<FundAccount>(e =>
        {
            e.ToTable("fund_accounts");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(30).IsRequired();
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
            e.Property(x => x.AccountType).HasColumnName("account_type").HasMaxLength(20).IsRequired();
            e.Property(x => x.BankName).HasColumnName("bank_name").HasMaxLength(120);
            e.Property(x => x.AccountNo).HasColumnName("account_no").HasMaxLength(60);
            e.Property(x => x.OpeningBalance).HasColumnName("opening_balance").HasPrecision(18, 0);
            e.Property(x => x.CurrentBalance).HasColumnName("current_balance").HasPrecision(18, 0);
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<ExpenseCategory>(e =>
        {
            e.ToTable("expense_categories");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
            e.Property(x => x.DefaultIncludeInPnl).HasColumnName("default_include_in_pnl");
            e.Property(x => x.DefaultSegmentScope).HasColumnName("default_segment_scope").HasMaxLength(20).IsRequired();
            e.Property(x => x.IsSystem).HasColumnName("is_system");
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<CashTransaction>(e =>
        {
            e.ToTable("cash_transactions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(40).IsRequired();
            e.Property(x => x.FundAccountId).HasColumnName("fund_account_id");
            e.Property(x => x.TxType).HasColumnName("tx_type").HasMaxLength(20).IsRequired();
            e.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 0);
            e.Property(x => x.BalanceAfter).HasColumnName("balance_after").HasPrecision(18, 0);
            e.Property(x => x.TxDate).HasColumnName("tx_date");
            e.Property(x => x.ExpenseCategoryId).HasColumnName("expense_category_id");
            e.Property(x => x.IncludeInPnl).HasColumnName("include_in_pnl");
            e.Property(x => x.SegmentScope).HasColumnName("segment_scope").HasMaxLength(20).IsRequired();
            e.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(30).IsRequired();
            e.Property(x => x.RefType).HasColumnName("ref_type").HasMaxLength(30);
            e.Property(x => x.RefId).HasColumnName("ref_id");
            e.Property(x => x.RefCode).HasColumnName("ref_code").HasMaxLength(40);
            e.Property(x => x.PairTxId).HasColumnName("pair_tx_id");
            e.Property(x => x.IsReversed).HasColumnName("is_reversed");
            e.Property(x => x.Note).HasColumnName("note");
            e.Property(x => x.SearchText).HasColumnName("search_text").ValueGeneratedOnAddOrUpdate();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.FundAccount).WithMany().HasForeignKey(x => x.FundAccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ExpenseCategory).WithMany().HasForeignKey(x => x.ExpenseCategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.PairTx).WithMany().HasForeignKey(x => x.PairTxId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigurePurchasing(ModelBuilder b)
    {
        b.Entity<Supplier>(e =>
        {
            e.ToTable("suppliers");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(30).IsRequired();
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            e.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(30);
            e.Property(x => x.Address).HasColumnName("address");
            e.Property(x => x.BankInfo).HasColumnName("bank_info");
            e.Property(x => x.DefaultPaymentDays).HasColumnName("default_payment_days");
            e.Property(x => x.CurrentDebt).HasColumnName("current_debt").HasPrecision(18, 0);
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.SearchText).HasColumnName("search_text").ValueGeneratedOnAddOrUpdate();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<PurchaseCostType>(e =>
        {
            e.ToTable("purchase_cost_types");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
            e.Property(x => x.DefaultPaidTo).HasColumnName("default_paid_to").HasMaxLength(20).IsRequired();
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<PurchaseOrder>(e =>
        {
            e.ToTable("purchase_orders");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(40).IsRequired();
            e.Property(x => x.SupplierId).HasColumnName("supplier_id");
            e.Property(x => x.OrderDate).HasColumnName("order_date");
            e.Property(x => x.DueDate).HasColumnName("due_date");
            e.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
            e.Property(x => x.PaymentStatus).HasColumnName("payment_status").HasMaxLength(20).IsRequired();
            e.Property(x => x.AllocationMethod).HasColumnName("allocation_method").HasMaxLength(20).IsRequired();
            e.Property(x => x.SubtotalAfterItemCk).HasColumnName("subtotal_after_item_ck").HasPrecision(18, 0);
            e.Property(x => x.OrderDiscountType).HasColumnName("order_discount_type").HasMaxLength(15).IsRequired();
            e.Property(x => x.OrderDiscountValue).HasColumnName("order_discount_value").HasPrecision(18, 2);
            e.Property(x => x.OrderDiscountAmount).HasColumnName("order_discount_amount").HasPrecision(18, 0);
            e.Property(x => x.NetGoodsTotal).HasColumnName("net_goods_total").HasPrecision(18, 0);
            e.Property(x => x.SupplierCostTotal).HasColumnName("supplier_cost_total").HasPrecision(18, 0);
            e.Property(x => x.CarrierCostTotal).HasColumnName("carrier_cost_total").HasPrecision(18, 0);
            e.Property(x => x.TotalPayable).HasColumnName("total_payable").HasPrecision(18, 0);
            e.Property(x => x.PaidAmount).HasColumnName("paid_amount").HasPrecision(18, 0);
            e.Property(x => x.RemainingDebt).HasColumnName("remaining_debt").HasPrecision(18, 0);
            e.Property(x => x.Note).HasColumnName("note");
            e.Property(x => x.CompletedAt).HasColumnName("completed_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<PurchaseOrderItem>(e =>
        {
            e.ToTable("purchase_order_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id");
            e.Property(x => x.ProductId).HasColumnName("product_id");
            e.Property(x => x.UomId).HasColumnName("uom_id");
            e.Property(x => x.UomNameSnapshot).HasColumnName("uom_name_snapshot").HasMaxLength(50).IsRequired();
            e.Property(x => x.UomFactor).HasColumnName("uom_factor").HasPrecision(18, 4);
            e.Property(x => x.Qty).HasColumnName("qty").HasPrecision(18, 4);
            e.Property(x => x.BaseQty).HasColumnName("base_qty").HasPrecision(18, 4);
            e.Property(x => x.VendorCost).HasColumnName("vendor_cost").HasPrecision(18, 0);
            e.Property(x => x.ItemDiscountType).HasColumnName("item_discount_type").HasMaxLength(15).IsRequired();
            e.Property(x => x.ItemDiscountValue).HasColumnName("item_discount_value").HasPrecision(18, 2);
            e.Property(x => x.ItemDiscountAmount).HasColumnName("item_discount_amount").HasPrecision(18, 0);
            e.Property(x => x.AllocOrderDiscount).HasColumnName("alloc_order_discount").HasPrecision(18, 0);
            e.Property(x => x.NetGoodsAmount).HasColumnName("net_goods_amount").HasPrecision(18, 0);
            e.Property(x => x.AllocPurchaseCost).HasColumnName("alloc_purchase_cost").HasPrecision(18, 0);
            e.Property(x => x.ActualUnitCost).HasColumnName("actual_unit_cost").HasPrecision(18, 2);
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.PurchaseOrder).WithMany(p => p.Items).HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Uom).WithMany().HasForeignKey(x => x.UomId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<PurchaseOrderCost>(e =>
        {
            e.ToTable("purchase_order_costs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id");
            e.Property(x => x.CostType).HasColumnName("cost_type").HasMaxLength(150).IsRequired();
            e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 0);
            e.Property(x => x.PaidTo).HasColumnName("paid_to").HasMaxLength(20).IsRequired();
            e.Property(x => x.FundAccountId).HasColumnName("fund_account_id");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.PurchaseOrder).WithMany(p => p.Costs).HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.FundAccount).WithMany().HasForeignKey(x => x.FundAccountId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<PurchaseReturn>(e =>
        {
            e.ToTable("purchase_returns");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(40).IsRequired();
            e.Property(x => x.SupplierId).HasColumnName("supplier_id");
            e.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id");
            e.Property(x => x.ReturnDate).HasColumnName("return_date");
            e.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
            e.Property(x => x.TotalReturnAmount).HasColumnName("total_return_amount").HasPrecision(18, 0);
            e.Property(x => x.TotalCostOut).HasColumnName("total_cost_out").HasPrecision(18, 0);
            e.Property(x => x.ReturnVariance).HasColumnName("return_variance").HasPrecision(18, 0);
            e.Property(x => x.SettlementMode).HasColumnName("settlement_mode").HasMaxLength(20).IsRequired();
            e.Property(x => x.ApOffsetAmount).HasColumnName("ap_offset_amount").HasPrecision(18, 0);
            e.Property(x => x.CashRefundAmount).HasColumnName("cash_refund_amount").HasPrecision(18, 0);
            e.Property(x => x.Note).HasColumnName("note");
            e.Property(x => x.CompletedAt).HasColumnName("completed_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.PurchaseOrder).WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<PurchaseReturnItem>(e =>
        {
            e.ToTable("purchase_return_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.PurchaseReturnId).HasColumnName("purchase_return_id");
            e.Property(x => x.PurchaseOrderItemId).HasColumnName("purchase_order_item_id");
            e.Property(x => x.ProductId).HasColumnName("product_id");
            e.Property(x => x.UomId).HasColumnName("uom_id");
            e.Property(x => x.UomFactor).HasColumnName("uom_factor").HasPrecision(18, 4);
            e.Property(x => x.Qty).HasColumnName("qty").HasPrecision(18, 4);
            e.Property(x => x.BaseQty).HasColumnName("base_qty").HasPrecision(18, 4);
            e.Property(x => x.ReturnUnitPrice).HasColumnName("return_unit_price").HasPrecision(18, 0);
            e.Property(x => x.LineTotal).HasColumnName("line_total").HasPrecision(18, 0);
            e.Property(x => x.AvgCostSnapshot).HasColumnName("avg_cost_snapshot").HasPrecision(18, 2);
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.PurchaseReturn).WithMany(p => p.Items).HasForeignKey(x => x.PurchaseReturnId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.PurchaseOrderItem).WithMany().HasForeignKey(x => x.PurchaseOrderItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Uom).WithMany().HasForeignKey(x => x.UomId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureSales(ModelBuilder b)
    {
        b.Entity<SalesOrder>(e =>
        {
            e.ToTable("sales_orders");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(40).IsRequired();
            e.Property(x => x.CustomerId).HasColumnName("customer_id");
            e.Property(x => x.CustomerGroupIdSnapshot).HasColumnName("customer_group_id_snapshot");
            e.Property(x => x.OrderDate).HasColumnName("order_date");
            e.Property(x => x.DueDate).HasColumnName("due_date");
            e.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
            e.Property(x => x.PaymentStatus).HasColumnName("payment_status").HasMaxLength(20).IsRequired();
            e.Property(x => x.SubtotalAmount).HasColumnName("subtotal_amount").HasPrecision(18, 0);
            e.Property(x => x.OrderDiscountType).HasColumnName("order_discount_type").HasMaxLength(15).IsRequired();
            e.Property(x => x.OrderDiscountValue).HasColumnName("order_discount_value").HasPrecision(18, 2);
            e.Property(x => x.OrderDiscountAmount).HasColumnName("order_discount_amount").HasPrecision(18, 0);
            e.Property(x => x.CreditUsedAmount).HasColumnName("credit_used_amount").HasPrecision(18, 0);
            e.Property(x => x.OrderTotal).HasColumnName("order_total").HasPrecision(18, 0);
            e.Property(x => x.PaidAmount).HasColumnName("paid_amount").HasPrecision(18, 0);
            e.Property(x => x.RemainingDebt).HasColumnName("remaining_debt").HasPrecision(18, 0);
            e.Property(x => x.IsCreditOverride).HasColumnName("is_credit_override");
            e.Property(x => x.CreditOverrideNote).HasColumnName("credit_override_note");
            e.Property(x => x.Note).HasColumnName("note");
            e.Property(x => x.ConfirmedAt).HasColumnName("confirmed_at");
            e.Property(x => x.CompletedAt).HasColumnName("completed_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CustomerGroupSnapshot).WithMany().HasForeignKey(x => x.CustomerGroupIdSnapshot).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SalesOrderItem>(e =>
        {
            e.ToTable("sales_order_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.SalesOrderId).HasColumnName("sales_order_id");
            e.Property(x => x.ProductId).HasColumnName("product_id");
            e.Property(x => x.UomId).HasColumnName("uom_id");
            e.Property(x => x.UomNameSnapshot).HasColumnName("uom_name_snapshot").HasMaxLength(50).IsRequired();
            e.Property(x => x.UomFactor).HasColumnName("uom_factor").HasPrecision(18, 4);
            e.Property(x => x.Qty).HasColumnName("qty").HasPrecision(18, 4);
            e.Property(x => x.BaseQty).HasColumnName("base_qty").HasPrecision(18, 4);
            e.Property(x => x.UnitPrice).HasColumnName("unit_price").HasPrecision(18, 0);
            e.Property(x => x.PriceRuleType).HasColumnName("price_rule_type").HasMaxLength(30).IsRequired();
            e.Property(x => x.IsManualPrice).HasColumnName("is_manual_price");
            e.Property(x => x.LineDiscountType).HasColumnName("line_discount_type").HasMaxLength(15).IsRequired();
            e.Property(x => x.LineDiscountValue).HasColumnName("line_discount_value").HasPrecision(18, 2);
            e.Property(x => x.LineDiscountAmount).HasColumnName("line_discount_amount").HasPrecision(18, 0);
            e.Property(x => x.LineTotal).HasColumnName("line_total").HasPrecision(18, 0);
            e.Property(x => x.CostPriceSnapshot).HasColumnName("cost_price_snapshot").HasPrecision(18, 2);
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.SalesOrder).WithMany(s => s.Items).HasForeignKey(x => x.SalesOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Uom).WithMany().HasForeignKey(x => x.UomId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SalesReturn>(e =>
        {
            e.ToTable("sales_returns");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(40).IsRequired();
            e.Property(x => x.SalesOrderId).HasColumnName("sales_order_id");
            e.Property(x => x.CustomerId).HasColumnName("customer_id");
            e.Property(x => x.ReturnDate).HasColumnName("return_date");
            e.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
            e.Property(x => x.TotalReturnAmount).HasColumnName("total_return_amount").HasPrecision(18, 0);
            e.Property(x => x.RefundMode).HasColumnName("refund_mode").HasMaxLength(20).IsRequired();
            e.Property(x => x.ArOffsetAmount).HasColumnName("ar_offset_amount").HasPrecision(18, 0);
            e.Property(x => x.CreditAddedAmount).HasColumnName("credit_added_amount").HasPrecision(18, 0);
            e.Property(x => x.CashRefundAmount).HasColumnName("cash_refund_amount").HasPrecision(18, 0);
            e.Property(x => x.Note).HasColumnName("note");
            e.Property(x => x.CompletedAt).HasColumnName("completed_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.SalesOrder).WithMany().HasForeignKey(x => x.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SalesReturnItem>(e =>
        {
            e.ToTable("sales_return_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.SalesReturnId).HasColumnName("sales_return_id");
            e.Property(x => x.SalesOrderItemId).HasColumnName("sales_order_item_id");
            e.Property(x => x.ProductId).HasColumnName("product_id");
            e.Property(x => x.UomId).HasColumnName("uom_id");
            e.Property(x => x.UomFactor).HasColumnName("uom_factor").HasPrecision(18, 4);
            e.Property(x => x.Qty).HasColumnName("qty").HasPrecision(18, 4);
            e.Property(x => x.BaseQty).HasColumnName("base_qty").HasPrecision(18, 4);
            e.Property(x => x.ReturnUnitPrice).HasColumnName("return_unit_price").HasPrecision(18, 0);
            e.Property(x => x.LineTotal).HasColumnName("line_total").HasPrecision(18, 0);
            e.Property(x => x.OrigCostSnapshot).HasColumnName("orig_cost_snapshot").HasPrecision(18, 2);
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.SalesReturn).WithMany(s => s.Items).HasForeignKey(x => x.SalesReturnId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.SalesOrderItem).WithMany().HasForeignKey(x => x.SalesOrderItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Uom).WithMany().HasForeignKey(x => x.UomId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigurePaymentsDebtAndInventory(ModelBuilder b)
    {
        b.Entity<OrderPayment>(e =>
        {
            e.ToTable("order_payments");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.RefType).HasColumnName("ref_type").HasMaxLength(30).IsRequired();
            e.Property(x => x.RefId).HasColumnName("ref_id");
            e.Property(x => x.PaymentPhase).HasColumnName("payment_phase").HasMaxLength(20).IsRequired();
            e.Property(x => x.FundAccountId).HasColumnName("fund_account_id");
            e.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 0);
            e.Property(x => x.CashTendered).HasColumnName("cash_tendered").HasPrecision(18, 0);
            e.Property(x => x.PaymentDate).HasColumnName("payment_date");
            e.Property(x => x.CashTransactionId).HasColumnName("cash_transaction_id");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.FundAccount).WithMany().HasForeignKey(x => x.FundAccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CashTransaction).WithMany().HasForeignKey(x => x.CashTransactionId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DebtPayment>(e =>
        {
            e.ToTable("debt_payments");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(40).IsRequired();
            e.Property(x => x.PartyType).HasColumnName("party_type").HasMaxLength(20).IsRequired();
            e.Property(x => x.PartyId).HasColumnName("party_id");
            e.Property(x => x.Mode).HasColumnName("mode").HasMaxLength(20).IsRequired();
            e.Property(x => x.TotalAmount).HasColumnName("total_amount").HasPrecision(18, 0);
            e.Property(x => x.PaymentDate).HasColumnName("payment_date");
            e.Property(x => x.Note).HasColumnName("note");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<DebtPaymentAllocation>(e =>
        {
            e.ToTable("debt_payment_allocations");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.DebtPaymentId).HasColumnName("debt_payment_id");
            e.Property(x => x.TargetType).HasColumnName("target_type").HasMaxLength(30).IsRequired();
            e.Property(x => x.TargetId).HasColumnName("target_id");
            e.Property(x => x.AllocatedAmount).HasColumnName("allocated_amount").HasPrecision(18, 0);
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.DebtPayment).WithMany(d => d.Allocations).HasForeignKey(x => x.DebtPaymentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<StockTake>(e =>
        {
            e.ToTable("stock_takes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(40).IsRequired();
            e.Property(x => x.ScopeType).HasColumnName("scope_type").HasMaxLength(20).IsRequired();
            e.Property(x => x.ScopeLocation).HasColumnName("scope_location").HasMaxLength(100);
            e.Property(x => x.TakeDate).HasColumnName("take_date");
            e.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
            e.Property(x => x.TotalDiffQty).HasColumnName("total_diff_qty").HasPrecision(18, 4);
            e.Property(x => x.TotalDiffValue).HasColumnName("total_diff_value").HasPrecision(18, 0);
            e.Property(x => x.Note).HasColumnName("note");
            e.Property(x => x.BalancedAt).HasColumnName("balanced_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
        });

        b.Entity<StockTakeItem>(e =>
        {
            e.ToTable("stock_take_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.StockTakeId).HasColumnName("stock_take_id");
            e.Property(x => x.ProductId).HasColumnName("product_id");
            e.Property(x => x.CountedUomId).HasColumnName("counted_uom_id");
            e.Property(x => x.CountedQty).HasColumnName("counted_qty").HasPrecision(18, 4);
            e.Property(x => x.SystemOnHandQty).HasColumnName("system_on_hand_qty").HasPrecision(18, 4);
            e.Property(x => x.ActualBaseQty).HasColumnName("actual_base_qty").HasPrecision(18, 4);
            e.Property(x => x.DiffBaseQty).HasColumnName("diff_base_qty").HasPrecision(18, 4);
            e.Property(x => x.AvgCostSnapshot).HasColumnName("avg_cost_snapshot").HasPrecision(18, 2);
            e.Property(x => x.DiffValue).HasColumnName("diff_value").HasPrecision(18, 0);
            e.Property(x => x.ReasonNote).HasColumnName("reason_note");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.StockTake).WithMany(s => s.Items).HasForeignKey(x => x.StockTakeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CountedUom).WithMany().HasForeignKey(x => x.CountedUomId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<InventoryLedger>(e =>
        {
            e.ToTable("inventory_ledger");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ProductId).HasColumnName("product_id");
            e.Property(x => x.ChangeType).HasColumnName("change_type").HasMaxLength(30).IsRequired();
            e.Property(x => x.QtyDelta).HasColumnName("qty_delta").HasPrecision(18, 4);
            e.Property(x => x.BalanceAfter).HasColumnName("balance_after").HasPrecision(18, 4);
            e.Property(x => x.UnitCost).HasColumnName("unit_cost").HasPrecision(18, 2);
            e.Property(x => x.RefType).HasColumnName("ref_type").HasMaxLength(30).IsRequired();
            e.Property(x => x.RefId).HasColumnName("ref_id");
            e.Property(x => x.RefCode).HasColumnName("ref_code").HasMaxLength(40).IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
