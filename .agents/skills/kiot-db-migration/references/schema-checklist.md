# Schema & Ràng buộc Chuẩn (`kiot-lite` PostgreSQL)

> Nguồn đối chiếu: `03_SDD/SDD.md` (Mục 2.2, 2.3, 5) và `AGENTS.md`.

## 1. Kiểu dữ liệu chuẩn (`NUMERIC` only)
| Loại dữ liệu | Kiểu PostgreSQL bắt buộc | Ghi chú |
| :--- | :--- | :--- |
| Tiền VNĐ, giá bán, công nợ, cọc, dư quỹ | `NUMERIC(18, 0)` | Không dùng `FLOAT`/`DOUBLE`/`INTEGER` |
| Giá vốn bình quân (`avg_cost_price`), giá trị CK/giá bậc | `NUMERIC(18, 2)` | Giữ 2 chữ số thập phân |
| Phần trăm CK cố định (`fixed_discount_pct`) | `NUMERIC(5, 2)` | `0.00`..`100.00` |
| Số lượng quy đổi (`qty`, `base_qty`, `on_hand_qty`, `factor`) | `NUMERIC(18, 4)` | Hỗ trợ ĐVT lẻ/quy đổi |

## 2. Danh sách 35 bảng theo thứ tự tạo DDL

### Nhóm 1 — Hệ thống & Cấu hình (`TT-10`)
1. `users` (`UNIQUE(username)` — 1 Admin duy nhất `VT-01`)
2. `store_settings` (`id SMALLINT PRIMARY KEY DEFAULT 1 CHECK (id = 1)`)
3. `uom_templates` (`UNIQUE(name)`)
4. `vietqr_banks`
5. `document_sequences` (`PRIMARY KEY (doc_type, prefix_date)`)

### Nhóm 2 — Danh mục & Sản phẩm (`TT-01`)
6. `categories` (`UNIQUE(name)`)
7. `storage_locations` (`UNIQUE(name)`)
8. `products` (`UNIQUE(sku)`, `CHECK(on_hand_qty >= 0 AND reserved_qty >= 0 AND on_hand_qty >= reserved_qty)`, `GIN(search_text gin_trgm_ops)`)
9. `product_uoms` (`UNIQUE(product_id, uom_name)`, `CHECK(factor > 0)`, partial `UNIQUE(barcode) WHERE barcode IS NOT NULL`)
10. `product_images` (`INDEX(product_id)` — lưu `object_key`, `thumbnail_key`, không lưu BLOB)

### Nhóm 3 — Bảng giá & Khách hàng (`TT-02`, `TT-03`)
11. `customer_groups` (`UNIQUE(code)` — seed 4 nhóm: `RETAIL`, `MECHANIC_GARAGE`, `DEALER_L1`, `WHOLESALE_BULK`)
12. `product_group_prices` (`UNIQUE(product_id, uom_id, customer_group_id)`, `CHECK(price >= 0)`)
13. `product_tiered_prices` (`CHECK(min_qty > 0)`, unique expression index `(product_id, uom_id, COALESCE(target_group_id, 0), min_qty)`)
14. `customers` (`UNIQUE(code)`, `CHECK(current_debt >= 0 AND credit_balance >= 0)`, `GIN(search_text gin_trgm_ops)`)
15. `customer_custom_prices` (`UNIQUE(customer_id, product_id, uom_id)`)

### Nhóm 4 — Nhà cung cấp & Nhập hàng (`TT-04`, `TT-05`)
16. `suppliers` (`UNIQUE(code)`, `CHECK(current_debt >= 0)`, `GIN(search_text gin_trgm_ops)`)
17. `purchase_cost_types` (`UNIQUE(name)`)
18. `purchase_orders` (`UNIQUE(code)`, `INDEX(supplier_id, status, due_date)`)
19. `purchase_order_items` (`INDEX(purchase_order_id)`)
20. `purchase_order_costs` (`CHECK(amount >= 0)`)
21. `purchase_returns` (`UNIQUE(code)`)
22. `purchase_return_items`

### Nhóm 5 — Bán hàng & Trả hàng (`TT-06`)
23. `sales_orders` (`UNIQUE(code)`, `INDEX(customer_id, status, due_date)`)
24. `sales_order_items` (`INDEX(sales_order_id)`)
25. `sales_returns` (`UNIQUE(code)`)
26. `sales_return_items`

### Nhóm 6 — Sổ quỹ, Thanh toán & Công nợ (`TT-09`, `TT-07`)
27. `fund_accounts` (`UNIQUE(code)`)
28. `expense_categories` (`UNIQUE(name)`)
29. `cash_transactions` (`UNIQUE(code)`, `INDEX(fund_account_id, tx_date DESC)`, `INDEX(include_in_pnl, tx_date)`)
30. `order_payments` (`INDEX(ref_type, ref_id)`, `CHECK(amount > 0)`)
31. `debt_payments` (`UNIQUE(code)`)
32. `debt_payment_allocations`

### Nhóm 7 — Kiểm kho & Thẻ kho (`TT-08`)
33. `stock_takes` (`UNIQUE(code)`)
34. `stock_take_items`
35. `inventory_ledger` (`INDEX(product_id, created_at DESC)`)

## 3. Lưu ý triển khai tìm kiếm không dấu
- Cài extension: `unaccent`, `pg_trgm`.
- Tạo hàm:
  ```sql
  CREATE OR REPLACE FUNCTION immutable_unaccent(text)
  RETURNS text AS $$
    SELECT public.unaccent('public.unaccent', $1);
  $$ LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT;
  ```
- Cập nhật `search_text` qua trigger `BEFORE INSERT OR UPDATE` trên `products`, `customers`, `suppliers` (nối mã, tên, số điện thoại/vị trí kệ qua `immutable_unaccent(lower(...))`).
