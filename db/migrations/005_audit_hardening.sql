-- ============================================================================
-- kiot-lite (PostgreSQL 16)
-- Migration 005: Locale-Independent Search Normalization & Defense-in-Depth CHECKs
-- ============================================================================

-- Bảo đảm hạ chữ thường sau khi bỏ dấu tiếng Việt (an toàn cả trên PostgreSQL LC_CTYPE = C/POSIX)
CREATE OR REPLACE FUNCTION public.normalize_search_text(VARIADIC parts text[])
RETURNS text
LANGUAGE sql
IMMUTABLE PARALLEL SAFE
AS $$
  SELECT COALESCE(
    btrim(
      regexp_replace(
        lower(public.immutable_unaccent(array_to_string(parts, ' '))),
        '\s+',
        ' ',
        'g'
      )
    ),
    ''
  );
$$;

-- Các ràng buộc CHECK phòng thủ bổ sung (idempotent)
DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_cash_tx_auto_not_pnl') THEN
    ALTER TABLE public.cash_transactions
      ADD CONSTRAINT chk_cash_tx_auto_not_pnl
      CHECK (
        source_type NOT IN ('AUTO_SALES', 'AUTO_PURCHASE', 'AUTO_DEBT', 'AUTO_RETURN', 'AUTO_TRANSFER')
        OR include_in_pnl = FALSE
      );
  END IF;

  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_product_uoms_barcode_nonblank') THEN
    ALTER TABLE public.product_uoms
      ADD CONSTRAINT chk_product_uoms_barcode_nonblank
      CHECK (barcode IS NULL OR btrim(barcode) <> '');
  END IF;

  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_inventory_ledger_ref_type') THEN
    ALTER TABLE public.inventory_ledger
      ADD CONSTRAINT chk_inventory_ledger_ref_type
      CHECK (ref_type IN ('PURCHASE_ORDER', 'PURCHASE_RETURN', 'SALES_ORDER', 'SALES_RETURN', 'STOCK_TAKE'));
  END IF;

  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_stock_takes_location_scope') THEN
    ALTER TABLE public.stock_takes
      ADD CONSTRAINT chk_stock_takes_location_scope
      CHECK (scope_type <> 'LOCATION' OR (scope_location IS NOT NULL AND btrim(scope_location) <> ''));
  END IF;
END $$;
