---
name: kiot-db-migration
description: >-
  Generate, modify, and validate PostgreSQL DDL migrations for the kiot-lite
  project based on 03_SDD/SDD.md and AGENTS.md. Use whenever creating database
  schemas, writing SQL migration files, adding tables/indexes/triggers, or
  reviewing PostgreSQL queries and seed scripts in this repository.
---

# `kiot-db-migration`

Quy trình chuẩn hóa tạo và rà soát file migration PostgreSQL cho dự án **kiot-lite**, đảm bảo khớp tuyệt đối kiến trúc dữ liệu trong [SDD.md](../../../03_SDD/SDD.md) và các ràng buộc cứng trong [AGENTS.md](../../../AGENTS.md).

## Khi nào áp dụng
- Sinh mới bộ DDL migration (`001_init_extensions.sql`, `002_core_tables.sql`, `003_indexes_triggers.sql`, `004_seed_defaults.sql`).
- Thêm/sửa bảng, cột, khóa ngoại, `CHECK` constraint, `GIN` index hoặc dữ liệu seed.
- Kiểm tra lại các file `.sql` trước khi chạy trên PostgreSQL hoặc Docker.

## Quy trình thực hiện

1. **Đối chiếu nguồn chuẩn:**
   - Đọc [schema-checklist.md](./references/schema-checklist.md) để rà danh sách 35 bảng (`TT-01`..`TT-10`), kiểu cột và ràng buộc bắt buộc.
   - Nếu có thay đổi nghiệp vụ mới chưa nằm trong checklist, đọc lại trực tiếp Mục 2 & Mục 3.3 của [SDD.md](../../../03_SDD/SDD.md).

2. **Tách file theo thứ tự phụ thuộc:**
   - `001_init_extensions.sql`: Cài `unaccent`, `pg_trgm` và hàm `immutable_unaccent(text)` (`IMMUTABLE`).
   - `002_core_tables.sql`: Tạo bảng theo thứ tự phụ thuộc khóa ngoại (`users`/`store_settings`/`categories` -> `products`/`customer_groups` -> `customers`/`suppliers` -> `purchase_*`/`sales_*` -> `order_payments`/`debt_payments`/`stock_takes`/`inventory_ledger`/`cash_transactions`).
   - `003_indexes_triggers.sql`: Tạo `GIN(search_text gin_trgm_ops)`, trigger tự cập nhật `search_text` không dấu & `updated_at`, partial unique index (`barcode WHERE barcode IS NOT NULL`), expression unique index (`product_tiered_prices`).
   - `004_seed_defaults.sql`: Nạp idempotent (`ON CONFLICT DO NOTHING`) cho `store_settings (id = 1)`, `customer_groups` (`RETAIL`, `MECHANIC_GARAGE`, `DEALER_L1`, `WHOLESALE_BULK`), `expense_categories` hệ thống, `vietqr_banks`/`uom_templates` cơ bản, và 1 tài khoản Admin duy nhất (`VT-01`).

3. **Áp dụng ràng buộc bất biến (Bắt buộc):**
   - **Tuyệt đối không dùng `FLOAT`, `REAL`, `DOUBLE PRECISION`** cho tiền tệ hoặc số lượng quy đổi:
     - Tiền VNĐ: `NUMERIC(18, 0)`
     - Giá vốn bình quân / tỷ lệ: `NUMERIC(18, 2)` (riêng `fixed_discount_pct` là `NUMERIC(5, 2)`)
     - Số lượng & hệ số ĐVT: `NUMERIC(18, 4)`
   - **Khóa bảo vệ tồn kho & công nợ ở tầng DB:**
     - `products`: `CHECK (on_hand_qty >= 0 AND reserved_qty >= 0 AND on_hand_qty >= reserved_qty)`
     - `product_uoms`: `CHECK (factor > 0)`
     - `customers`: `CHECK (current_debt >= 0 AND credit_balance >= 0)`
     - `suppliers`: `CHECK (current_debt >= 0)`
     - `order_payments`: `CHECK (amount > 0)`
   - **Sinh mã chứng từ nguyên tử:** Bảng `document_sequences (doc_type, prefix_date, last_seq)` khóa chính `(doc_type, prefix_date)`.
   - **Quy tắc giao dịch & làm tròn (khi viết function/procedure hoặc seed test):** Khóa dòng `SELECT ... FOR UPDATE` trên `products` theo thứ tự `product_id ASC`; phân bổ chiết khấu/ship làm tròn `ROUND(x, 0)` và dồn phần dư về dòng cuối; không nhét cột tồn kho ban đầu khi tạo sản phẩm (mặc định `0`).

4. **Kiểm tra tự động trước khi báo xong:**
   - Chạy script kiểm tra trên thư mục chứa migration:
     ```powershell
     powershell -ExecutionPolicy Bypass -File ".\.agents\skills\kiot-db-migration\scripts\validate-sql-rules.ps1" -TargetPath "<thu-muc-sql>"
     ```
   - Chỉ báo hoàn thành khi script trả exit code `0` và đã kiểm chứng lại mọi lỗi (nếu có).
