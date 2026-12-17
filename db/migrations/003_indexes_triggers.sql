-- ============================================================================
-- kiot-lite (PostgreSQL 16)
-- Migration 003: Indexes, Triggers & Atomic Document Sequence Helper
-- Tham chiếu: 03_SDD/SDD.md (Mục 2.2, 2.3), schema-checklist.md
-- ============================================================================

-- ============================================================================
-- 1. GIN TRIGRAM INDEXES CHO TÌM KIẾM TIẾNG VIỆT KHÔNG DẤU (< 500ms POS)
-- ============================================================================

CREATE INDEX IF NOT EXISTS idx_products_search_text_trgm
  ON products USING GIN (search_text gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_customers_search_text_trgm
  ON customers USING GIN (search_text gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_suppliers_search_text_trgm
  ON suppliers USING GIN (search_text gin_trgm_ops);

-- ============================================================================
-- 2. PARTIAL & EXPRESSION UNIQUE INDEXES (RÀNG BUỘC NGHIỆP VỤ CỨNG)
-- ============================================================================

-- Barcode duy nhất toàn hệ thống khi có khai báo (cho phép nhiều dòng NULL)
CREATE UNIQUE INDEX IF NOT EXISTS uq_product_uoms_barcode
  ON product_uoms (barcode)
  WHERE barcode IS NOT NULL;

-- Mỗi SKU chỉ có tối đa 1 ĐVT cơ sở (BR-03) và 1 ĐVT nhập mặc định
CREATE UNIQUE INDEX IF NOT EXISTS uq_product_uoms_one_base
  ON product_uoms (product_id)
  WHERE is_base = TRUE;

CREATE UNIQUE INDEX IF NOT EXISTS uq_product_uoms_one_default_purchase
  ON product_uoms (product_id)
  WHERE is_default_purchase = TRUE;

-- Mỗi SKU chỉ có tối đa 1 ảnh đại diện (MH-03)
CREATE UNIQUE INDEX IF NOT EXISTS uq_product_images_one_primary
  ON product_images (product_id)
  WHERE is_primary = TRUE;

-- Chống trùng mốc số lượng trên cùng (SKU, ĐVT, Nhóm khách hoặc ALL=0)
CREATE UNIQUE INDEX IF NOT EXISTS uq_product_tiered_prices_rule
  ON product_tiered_prices (product_id, uom_id, COALESCE(target_group_id, 0), min_qty);

-- ============================================================================
-- 3. INDEXES PHỤC VỤ TRUY VẤN MÀN HÌNH, CẢNH BÁO & BÁO CÁO
-- ============================================================================

-- Hàng hóa & Bảng giá (MH-02, MH-03, MH-04, MH-05)
CREATE INDEX IF NOT EXISTS idx_products_category_active
  ON products (category_id, is_active);

CREATE INDEX IF NOT EXISTS idx_products_storage_location
  ON products (storage_location);

CREATE INDEX IF NOT EXISTS idx_product_images_product_id
  ON product_images (product_id, sort_order);

CREATE INDEX IF NOT EXISTS idx_product_group_prices_lookup
  ON product_group_prices (product_id, uom_id);

CREATE INDEX IF NOT EXISTS idx_product_tiered_prices_lookup
  ON product_tiered_prices (product_id, uom_id);

-- Đối tác (MH-08, MH-09)
CREATE INDEX IF NOT EXISTS idx_customers_group_active
  ON customers (group_id, is_active);

CREATE INDEX IF NOT EXISTS idx_customers_phone
  ON customers (phone)
  WHERE phone IS NOT NULL;

CREATE INDEX IF NOT EXISTS idx_suppliers_phone
  ON suppliers (phone)
  WHERE phone IS NOT NULL;

-- Nhập hàng & Trả hàng NCC (MH-07, MH-09, MH-12)
CREATE INDEX IF NOT EXISTS idx_purchase_orders_supplier_status_due
  ON purchase_orders (supplier_id, status, due_date);

CREATE INDEX IF NOT EXISTS idx_purchase_orders_order_date
  ON purchase_orders (order_date DESC);

CREATE INDEX IF NOT EXISTS idx_purchase_order_items_po_id
  ON purchase_order_items (purchase_order_id);

CREATE INDEX IF NOT EXISTS idx_purchase_order_items_product_id
  ON purchase_order_items (product_id);

CREATE INDEX IF NOT EXISTS idx_purchase_order_costs_po_id
  ON purchase_order_costs (purchase_order_id);

CREATE INDEX IF NOT EXISTS idx_purchase_returns_supplier_date
  ON purchase_returns (supplier_id, return_date DESC);

CREATE INDEX IF NOT EXISTS idx_purchase_returns_po_id
  ON purchase_returns (purchase_order_id)
  WHERE purchase_order_id IS NOT NULL;

CREATE INDEX IF NOT EXISTS idx_purchase_return_items_pr_id
  ON purchase_return_items (purchase_return_id);

-- Bán hàng & Khách trả hàng (MH-05, MH-06, MH-11, MH-12)
CREATE INDEX IF NOT EXISTS idx_sales_orders_customer_status_due
  ON sales_orders (customer_id, status, due_date);

CREATE INDEX IF NOT EXISTS idx_sales_orders_order_date
  ON sales_orders (order_date DESC);

CREATE INDEX IF NOT EXISTS idx_sales_orders_status_completed
  ON sales_orders (status, completed_at)
  WHERE status = 'COMPLETED';

CREATE INDEX IF NOT EXISTS idx_sales_order_items_so_id
  ON sales_order_items (sales_order_id);

CREATE INDEX IF NOT EXISTS idx_sales_order_items_product_id
  ON sales_order_items (product_id);

CREATE INDEX IF NOT EXISTS idx_sales_returns_so_id
  ON sales_returns (sales_order_id);

CREATE INDEX IF NOT EXISTS idx_sales_returns_customer_date
  ON sales_returns (customer_id, return_date DESC);

CREATE INDEX IF NOT EXISTS idx_sales_returns_status_completed
  ON sales_returns (status, completed_at)
  WHERE status = 'COMPLETED';

CREATE INDEX IF NOT EXISTS idx_sales_return_items_sr_id
  ON sales_return_items (sales_return_id);

-- Thanh toán, Công nợ & Sổ quỹ (MH-08, MH-09, MH-10, MH-11)
CREATE INDEX IF NOT EXISTS idx_order_payments_ref
  ON order_payments (ref_type, ref_id);

CREATE INDEX IF NOT EXISTS idx_order_payments_fund_date
  ON order_payments (fund_account_id, payment_date DESC);

CREATE INDEX IF NOT EXISTS idx_debt_payments_party_date
  ON debt_payments (party_type, party_id, payment_date DESC);

CREATE INDEX IF NOT EXISTS idx_debt_payment_allocations_target
  ON debt_payment_allocations (target_type, target_id);

CREATE INDEX IF NOT EXISTS idx_cash_transactions_account_date
  ON cash_transactions (fund_account_id, tx_date DESC);

CREATE INDEX IF NOT EXISTS idx_cash_transactions_pnl_date
  ON cash_transactions (include_in_pnl, tx_date);

CREATE INDEX IF NOT EXISTS idx_cash_transactions_ref
  ON cash_transactions (ref_type, ref_id)
  WHERE ref_type IS NOT NULL;

-- Kiểm kho & Thẻ kho (MH-04, MH-12)
CREATE INDEX IF NOT EXISTS idx_stock_takes_status_date
  ON stock_takes (status, take_date DESC);

CREATE INDEX IF NOT EXISTS idx_stock_take_items_st_id
  ON stock_take_items (stock_take_id);

CREATE INDEX IF NOT EXISTS idx_inventory_ledger_product_created
  ON inventory_ledger (product_id, created_at DESC);

CREATE INDEX IF NOT EXISTS idx_inventory_ledger_ref
  ON inventory_ledger (ref_type, ref_id);

-- ============================================================================
-- 4. TRIGGER TỰ CẬP NHẬT updated_at (DÙNG CHUNG 1 HELPER, KHÔNG LẶP CODE)
-- ============================================================================

CREATE OR REPLACE FUNCTION public.set_updated_at()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
  NEW.updated_at := NOW();
  RETURN NEW;
END;
$$;

DO $$
DECLARE
  tbl text;
  tables_with_updated_at text[] := ARRAY[
    'users',
    'store_settings',
    'uom_templates',
    'vietqr_banks',
    'document_sequences',
    'categories',
    'storage_locations',
    'products',
    'product_uoms',
    'customer_groups',
    'product_group_prices',
    'product_tiered_prices',
    'customers',
    'customer_custom_prices',
    'fund_accounts',
    'expense_categories',
    'suppliers',
    'purchase_cost_types',
    'purchase_orders',
    'purchase_returns',
    'sales_orders',
    'sales_returns',
    'stock_takes'
  ];
BEGIN
  FOREACH tbl IN ARRAY tables_with_updated_at LOOP
    EXECUTE format('DROP TRIGGER IF EXISTS %I ON %I', 'trg_' || tbl || '_updated_at', tbl);
    EXECUTE format(
      'CREATE TRIGGER %I BEFORE UPDATE ON %I FOR EACH ROW EXECUTE FUNCTION public.set_updated_at()',
      'trg_' || tbl || '_updated_at',
      tbl
    );
  END LOOP;
END $$;

-- ============================================================================
-- 5. TRIGGER TỰ CẬP NHẬT search_text KHÔNG DẤU (products, customers, suppliers)
-- Chỉ chạy khi các cột tìm kiếm thay đổi để tránh làm nặng transaction tồn/nợ.
-- ============================================================================

CREATE OR REPLACE FUNCTION public.trg_fn_products_search_text()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
  NEW.search_text := public.normalize_search_text(NEW.sku, NEW.name, NEW.storage_location);
  RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_products_search_text ON products;
CREATE TRIGGER trg_products_search_text
  BEFORE INSERT OR UPDATE OF sku, name, storage_location ON products
  FOR EACH ROW
  EXECUTE FUNCTION public.trg_fn_products_search_text();

CREATE OR REPLACE FUNCTION public.trg_fn_customers_search_text()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
  NEW.search_text := public.normalize_search_text(NEW.code, NEW.name, NEW.phone, NEW.address);
  RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_customers_search_text ON customers;
CREATE TRIGGER trg_customers_search_text
  BEFORE INSERT OR UPDATE OF code, name, phone, address ON customers
  FOR EACH ROW
  EXECUTE FUNCTION public.trg_fn_customers_search_text();

CREATE OR REPLACE FUNCTION public.trg_fn_suppliers_search_text()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
  NEW.search_text := public.normalize_search_text(NEW.code, NEW.name, NEW.phone, NEW.address);
  RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_suppliers_search_text ON suppliers;
CREATE TRIGGER trg_suppliers_search_text
  BEFORE INSERT OR UPDATE OF code, name, phone, address ON suppliers
  FOR EACH ROW
  EXECUTE FUNCTION public.trg_fn_suppliers_search_text();

-- ============================================================================
-- 6. HÀM SINH MÃ CHỨNG TỪ NGUYÊN TỬ THEO NGÀY (BR-02)
-- Định dạng: {PREFIX}-YYYYMMDD-{000} (tự mở rộng chữ số khi >= 1000, không cắt)
-- ============================================================================

CREATE OR REPLACE FUNCTION public.next_document_code(
  p_doc_type VARCHAR(20),
  p_doc_date DATE DEFAULT CURRENT_DATE
)
RETURNS VARCHAR(40)
LANGUAGE plpgsql
AS $$
DECLARE
  v_prefix VARCHAR(20);
  v_date_key VARCHAR(8);
  v_seq INTEGER;
BEGIN
  v_prefix := upper(btrim(COALESCE(p_doc_type, '')));
  IF v_prefix = '' THEN
    RAISE EXCEPTION 'p_doc_type must not be empty';
  END IF;

  v_date_key := to_char(COALESCE(p_doc_date, CURRENT_DATE), 'YYYYMMDD');

  INSERT INTO document_sequences (doc_type, prefix_date, last_seq)
  VALUES (v_prefix, v_date_key, 1)
  ON CONFLICT (doc_type, prefix_date)
  DO UPDATE SET last_seq = document_sequences.last_seq + 1
  RETURNING last_seq INTO v_seq;

  RETURN v_prefix || '-' || v_date_key || '-' ||
    CASE
      WHEN v_seq < 1000 THEN lpad(v_seq::text, 3, '0')
      ELSE v_seq::text
    END;
END;
$$;
