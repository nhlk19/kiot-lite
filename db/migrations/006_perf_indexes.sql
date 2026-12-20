-- ============================================================================
-- kiot-lite (PostgreSQL 16)
-- Migration 006: Performance Indexes & Cashbook Unaccent Search Trigger
-- Phục vụ quy mô 1.000–5.000 sản phẩm, 50–200 đơn/ngày qua nhiều năm.
-- ============================================================================

-- ============================================================================
-- 1. CỘT & TRIGGER TÌM KIẾM KHÔNG DẤU + GIN TRIGRAM CHO SỔ QUỸ (cash_transactions)
-- ============================================================================

ALTER TABLE public.cash_transactions
  ADD COLUMN IF NOT EXISTS search_text TEXT NOT NULL DEFAULT '';

CREATE OR REPLACE FUNCTION public.trg_fn_cash_transactions_search_text()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
DECLARE
  v_fund_name TEXT;
  v_cat_name TEXT;
BEGIN
  SELECT f.name INTO v_fund_name
  FROM public.fund_accounts f
  WHERE f.id = NEW.fund_account_id;

  IF NEW.expense_category_id IS NOT NULL THEN
    SELECT ec.name INTO v_cat_name
    FROM public.expense_categories ec
    WHERE ec.id = NEW.expense_category_id;
  ELSE
    v_cat_name := NULL;
  END IF;

  NEW.search_text := public.normalize_search_text(
    NEW.code,
    NEW.note,
    NEW.ref_code,
    v_fund_name,
    v_cat_name
  );
  RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_cash_transactions_search_text ON public.cash_transactions;
CREATE TRIGGER trg_cash_transactions_search_text
  BEFORE INSERT OR UPDATE OF code, note, ref_code, fund_account_id, expense_category_id ON public.cash_transactions
  FOR EACH ROW
  EXECUTE FUNCTION public.trg_fn_cash_transactions_search_text();

-- Đồng bộ lại cash_transactions.search_text nếu đổi tên Ví tiền hoặc Danh mục chi phí
CREATE OR REPLACE FUNCTION public.trg_fn_fund_accounts_refresh_cash_search()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
  UPDATE public.cash_transactions t
  SET search_text = public.normalize_search_text(
    t.code,
    t.note,
    t.ref_code,
    NEW.name,
    (SELECT ec.name FROM public.expense_categories ec WHERE ec.id = t.expense_category_id)
  )
  WHERE t.fund_account_id = NEW.id;
  RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_fund_accounts_refresh_cash_search ON public.fund_accounts;
CREATE TRIGGER trg_fund_accounts_refresh_cash_search
  AFTER UPDATE OF name ON public.fund_accounts
  FOR EACH ROW
  WHEN (OLD.name IS DISTINCT FROM NEW.name)
  EXECUTE FUNCTION public.trg_fn_fund_accounts_refresh_cash_search();

CREATE OR REPLACE FUNCTION public.trg_fn_expense_categories_refresh_cash_search()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
  UPDATE public.cash_transactions t
  SET search_text = public.normalize_search_text(
    t.code,
    t.note,
    t.ref_code,
    (SELECT f.name FROM public.fund_accounts f WHERE f.id = t.fund_account_id),
    NEW.name
  )
  WHERE t.expense_category_id = NEW.id;
  RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_expense_categories_refresh_cash_search ON public.expense_categories;
CREATE TRIGGER trg_expense_categories_refresh_cash_search
  AFTER UPDATE OF name ON public.expense_categories
  FOR EACH ROW
  WHEN (OLD.name IS DISTINCT FROM NEW.name)
  EXECUTE FUNCTION public.trg_fn_expense_categories_refresh_cash_search();

-- Backfill dữ liệu cũ (idempotent)
UPDATE public.cash_transactions t
SET search_text = public.normalize_search_text(
  t.code,
  t.note,
  t.ref_code,
  (SELECT f.name FROM public.fund_accounts f WHERE f.id = t.fund_account_id),
  (SELECT ec.name FROM public.expense_categories ec WHERE ec.id = t.expense_category_id)
)
WHERE t.search_text = '';

CREATE INDEX IF NOT EXISTS idx_cash_transactions_search_text_trgm
  ON public.cash_transactions USING GIN (search_text gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_cash_transactions_tx_date_id
  ON public.cash_transactions (tx_date DESC, id DESC);

-- ============================================================================
-- 2. GIN TRIGRAM INDEX CHO MÃ ĐƠN BÁN HÀNG (sales_orders.code)
-- ============================================================================

CREATE INDEX IF NOT EXISTS idx_sales_orders_code_lower_trgm
  ON public.sales_orders USING GIN (lower(code) gin_trgm_ops);

-- ============================================================================
-- 3. PARTIAL & COMPOSITE INDEXES CHO CÔNG NỢ QUÁ HẠN, PHÂN TRANG & BÁO CÁO
-- ============================================================================

CREATE INDEX IF NOT EXISTS idx_sales_orders_open_debt
  ON public.sales_orders (customer_id, due_date, remaining_debt)
  WHERE status = 'COMPLETED' AND remaining_debt > 0;

CREATE INDEX IF NOT EXISTS idx_purchase_orders_open_debt
  ON public.purchase_orders (supplier_id, due_date, remaining_debt)
  WHERE status = 'COMPLETED' AND remaining_debt > 0;

CREATE INDEX IF NOT EXISTS idx_sales_orders_order_date_id
  ON public.sales_orders (order_date DESC, id DESC);

CREATE INDEX IF NOT EXISTS idx_purchase_orders_order_date_id
  ON public.purchase_orders (order_date DESC, id DESC);

CREATE INDEX IF NOT EXISTS idx_sales_returns_status_return_date
  ON public.sales_returns (return_date)
  WHERE status = 'COMPLETED';

CREATE INDEX IF NOT EXISTS idx_purchase_returns_status_return_date
  ON public.purchase_returns (return_date)
  WHERE status = 'COMPLETED';

CREATE INDEX IF NOT EXISTS idx_stock_takes_balanced_take_date
  ON public.stock_takes (take_date)
  WHERE status = 'BALANCED';

CREATE INDEX IF NOT EXISTS idx_products_active_id
  ON public.products (is_active, id DESC);

CREATE INDEX IF NOT EXISTS idx_inventory_ledger_xnt
  ON public.inventory_ledger (product_id, created_at, change_type)
  INCLUDE (qty_delta);
