# TÀI LIỆU THIẾT KẾ HỆ THỐNG (SDD) — `kiot-lite`

| Thông tin | Chi tiết |
| :--- | :--- |
| **Mã & Phiên bản** | `SDD-QLCH-v1.0` |
| **Tài liệu nguồn** | [AGENTS.md](../AGENTS.md) · [BRD.md](../01_BRD/BRD.md) (`v1.2 Final`) · [FSD.md](../02_FSD/FSD.md) (`v1.0`) · [Deployment_Plan_Local.md](../05_ProjectPlan/Deployment_Plan_Local.md) |
| **Stack cố định** | **PostgreSQL 16** (`NUMERIC`, `unaccent`, `SELECT ... FOR UPDATE`) · **MinIO** (Private Bucket) · **Docker Compose** |
| **Stack Web App đề xuất** | **TypeScript Full-Stack**: Frontend `React + Vite + Tailwind CSS` + Backend `Node.js (Fastify)` đóng gói chung 1 container `app` *(hợp đồng API & DB độc lập framework)* |

---

## 1. Kiến trúc Tổng thể & Phân lớp Ứng dụng

### 1.1. Kiến trúc Triển khai Logic (4 Services — Tham chiếu `Deployment_Plan_Local.md`)
*(Chỉ là thiết kế kiến trúc; phần cấu hình và chạy Docker/VPN thực tế thực hiện ở bước Deploy sau `Code`)*

```mermaid
flowchart TB
    CLIENT["Trình duyệt Desktop / Mobile (Wi-Fi hoặc Tailscale HTTPS)"] -->|"127.0.0.1 / Tailscale"| PROXY["proxy: Caddy / Nginx (Reverse Proxy duy nhất)"]
    PROXY --> APP["app: React SPA + Fastify REST API + File Proxy"]
    APP -->|"SQL Transaction (SELECT FOR UPDATE)"| PG[("postgres: PostgreSQL 16 + unaccent + pg_trgm")]
    APP -->|"S3 Internal API (Private Bucket)"| MINIO[("minio: MinIO Object Storage")]
```

- **Cô lập mạng:** `postgres` (`5432`) và `minio` (`9000`/`9001`) chỉ nằm trong mạng Docker nội bộ, không mở port ra host hay Internet.
- **Lớp Backend (`app`):**
  - `HTTP/Auth Layer`: Xác thực Cookie HTTP-only (JWT ký HS256 hoặc Session ID), Rate limit đăng nhập, Zod request validation, chuẩn hóa JSON response.
  - `Domain Services`: `PricingService` (`MIN` engine), `InventoryService`, `PurchasingService`, `SalesService`, `ReturnService`, `DebtService`, `CashbookService`, `ReportService`, `MediaService`, `PrintExportService`, `BackupService`.
  - `Data Access`: `pg` / `Drizzle ORM` với helper `withTransaction(fn)` truyền `tx` xuống mọi repository để đảm bảo ACID tuyệt đối; mọi phép tính tiền/thuế/tỷ lệ ở Backend dùng **`decimal.js`** (`ROUND_HALF_UP`), không dùng JS floating-point `Number` trực tiếp.

---

## 2. Thiết kế Cơ sở Dữ liệu PostgreSQL (`TT-01` .. `TT-10`)

### 2.1. Sơ đồ Quan hệ Thực thể (`ERD` Cốt lõi)

```mermaid
erDiagram
    CATEGORIES ||--o{ PRODUCTS : contains
    PRODUCTS ||--o{ PRODUCT_UOMS : has
    PRODUCTS ||--o{ PRODUCT_IMAGES : has
    PRODUCTS ||--o{ PRODUCT_GROUP_PRICES : prices
    PRODUCTS ||--o{ PRODUCT_TIERED_PRICES : tiers
    CUSTOMER_GROUPS ||--o{ CUSTOMERS : classifies
    CUSTOMER_GROUPS ||--o{ PRODUCT_GROUP_PRICES : maps
    CUSTOMERS ||--o{ CUSTOMER_CUSTOM_PRICES : overrides
    CUSTOMERS ||--o{ SALES_ORDERS : places
    SUPPLIERS ||--o{ PURCHASE_ORDERS : supplies
    PURCHASE_ORDERS ||--o{ PURCHASE_ORDER_ITEMS : contains
    PURCHASE_ORDERS ||--o{ PURCHASE_ORDER_COSTS : incurs
    PURCHASE_ORDERS ||--o{ PURCHASE_RETURNS : returns
    SALES_ORDERS ||--o{ SALES_ORDER_ITEMS : contains
    SALES_ORDERS ||--o{ SALES_RETURNS : returns
    FUND_ACCOUNTS ||--o{ ORDER_PAYMENTS : receives_or_pays
    FUND_ACCOUNTS ||--o{ CASH_TRANSACTIONS : ledger
    DEBT_PAYMENTS ||--o{ DEBT_PAYMENT_ALLOCATIONS : allocates
    STOCK_TAKES ||--o{ STOCK_TAKE_ITEMS : counts
```

### 2.2. Chuẩn CSDL, Extension & Chỉ mục Tìm kiếm
- **Extensions bắt buộc:** `CREATE EXTENSION IF NOT EXISTS unaccent;`, `CREATE EXTENSION IF NOT EXISTS pg_trgm;`.
- **Tìm kiếm Tiếng Việt không dấu (`< 500ms` POS):** Tạo hàm `immutable_unaccent(text)` (`IMMUTABLE`) bọc `unaccent('unaccent', $1)`, kết hợp cột/trigger `search_text` và `GIN INDEX ... gin_trgm_ops` trên `products`, `customers`, `suppliers`.
- **Sinh mã chứng từ (`BR-02`):** Bảng `document_sequences (doc_type, prefix_date, last_seq)` cập nhật nguyên tử bằng `INSERT ... ON CONFLICT (doc_type, prefix_date) DO UPDATE SET last_seq = last_seq + 1 RETURNING last_seq` trong chính Transaction chốt chứng từ → định dạng `{PREFIX}-YYYYMMDD-{000}`.
- **Kiểu dữ liệu chuẩn:** Tiền VNĐ `NUMERIC(18,0)`; Giá vốn bình quân `NUMERIC(18,2)`; SL quy đổi & hệ số ĐVT `NUMERIC(18,4)`.

### 2.3. Chi tiết Bảng & Ràng buộc Dữ liệu

| Nhóm | Bảng | Các cột cốt lõi & Kiểu dữ liệu | Khóa / Index / Ràng buộc quan trọng |
| :--- | :--- | :--- | :--- |
| **`TT-10`** | `users` | `id`, `username` `VARCHAR(50)`, `display_name` `VARCHAR(100)`, `phone` `VARCHAR(30)`, `password_hash` `TEXT`, `failed_attempts` `SMALLINT`, `locked_until` `TIMESTAMPTZ`, `last_login_at` `TIMESTAMPTZ` | `UNIQUE(username)` *(1 Admin duy nhất `VT-01`)* |
| | `store_settings` | `id` `SMALLINT` (=1), `store_name`, `phone`, `address`, `logo_object_key`, `default_print_size` (`A4`/`A5`/`K80`), `footer_note`, `vietqr_bank_bin`, `vietqr_account_no`, `vietqr_account_name` | Single-row check `id = 1` |
| | `uom_templates`, `vietqr_banks`, `document_sequences` | `uom_templates(id, name UNIQUE, default_factor, is_active)`; `vietqr_banks(id, bin, short_name, name, is_active)`; `document_sequences(doc_type, prefix_date, last_seq INT)` | `PK(doc_type, prefix_date)` |
| **`TT-01`** | `categories`, `storage_locations` | `categories(id, name UNIQUE, is_active)`; `storage_locations(id, name UNIQUE, zone, is_active)` | Danh mục dùng chung CRUD |
| | `products` | `id`, `sku` `VARCHAR(50)`, `name` `VARCHAR(255)`, `category_id` `FK`, `storage_location` `VARCHAR(100)`, `base_uom_name` `VARCHAR(50)`, `on_hand_qty` `NUMERIC(18,4)`, `reserved_qty` `NUMERIC(18,4)`, `avg_cost_price` `NUMERIC(18,2)`, `min_stock` `NUMERIC(18,4)`, `max_stock` `NUMERIC(18,4)`, `description` `TEXT`, `is_active` `BOOLEAN`, `search_text` `TEXT`, `created_at`, `updated_at` | `UNIQUE(sku)`, `CHECK(on_hand_qty >= 0 AND reserved_qty >= 0 AND on_hand_qty >= reserved_qty)`, `GIN(search_text gin_trgm_ops)` |
| | `product_uoms` | `id`, `product_id` `FK`, `uom_name` `VARCHAR(50)`, `factor` `NUMERIC(18,4)`, `is_base` `BOOLEAN`, `barcode` `VARCHAR(100)`, `allow_sale` `BOOLEAN`, `is_default_purchase` `BOOLEAN` | `UNIQUE(product_id, uom_name)`, `CHECK(factor > 0)`, partial `UNIQUE(barcode) WHERE barcode IS NOT NULL` |
| | `product_images` | `id`, `product_id` `FK`, `object_key` `TEXT`, `thumbnail_key` `TEXT`, `is_primary` `BOOLEAN`, `sort_order` `INT` | `INDEX(product_id)` |
| **`TT-02`** | `customer_groups` | `id`, `code` `VARCHAR(30)`, `name` `VARCHAR(100)`, `default_credit_limit` `NUMERIC(18,0)`, `default_payment_days` `INT`, `sort_order` `INT`, `is_active` `BOOLEAN` | `UNIQUE(code)` (`RETAIL`, `MECHANIC_GARAGE`, `DEALER_L1`, `WHOLESALE_BULK`) |
| | `product_group_prices` | `id`, `product_id` `FK`, `uom_id` `FK`, `customer_group_id` `FK`, `price` `NUMERIC(18,0)` | `UNIQUE(product_id, uom_id, customer_group_id)`, `CHECK(price >= 0)` |
| | `product_tiered_prices` | `id`, `product_id` `FK`, `uom_id` `FK`, `target_group_id` `FK NULL`, `min_qty` `NUMERIC(18,4)`, `tier_name`, `discount_type` (`FIXED_PRICE`/`PERCENT_OFF`), `discount_value` `NUMERIC(18,2)` | `CHECK(min_qty > 0)`, unique expression index `(product_id, uom_id, COALESCE(target_group_id, 0), min_qty)` |
| | `customer_custom_prices` | `id`, `customer_id` `FK`, `product_id` `FK`, `uom_id` `FK`, `custom_price` `NUMERIC(18,0)` | `UNIQUE(customer_id, product_id, uom_id)` |
| **`TT-03`** | `customers` | `id`, `code` `VARCHAR(30)`, `name`, `phone`, `group_id` `FK`, `address`, `fixed_discount_pct` `NUMERIC(5,2)`, `credit_limit` `NUMERIC(18,0)`, `default_payment_days` `INT`, `current_debt` `NUMERIC(18,0)`, `credit_balance` `NUMERIC(18,0)`, `is_active` `BOOLEAN`, `search_text` `TEXT` | `UNIQUE(code)`, `CHECK(current_debt >= 0 AND credit_balance >= 0)`, `GIN(search_text gin_trgm_ops)` |
| **`TT-04`** | `suppliers` | `id`, `code` `VARCHAR(30)`, `name`, `phone`, `address`, `bank_info`, `default_payment_days` `INT`, `current_debt` `NUMERIC(18,0)`, `is_active` `BOOLEAN`, `search_text` `TEXT` | `UNIQUE(code)`, `CHECK(current_debt >= 0)`, `GIN(search_text gin_trgm_ops)` |
| **`TT-05`** | `purchase_orders` | `id`, `code`, `supplier_id` `FK`, `order_date`, `due_date` `DATE`, `status` (`DRAFT`/`COMPLETED`/`CANCELLED`), `payment_status` (`UNPAID`/`PARTIAL`/`PAID`), `allocation_method` (`BY_VALUE`/`BY_QUANTITY`), `subtotal_after_item_ck` `NUMERIC(18,0)`, `order_discount_type`, `order_discount_value` `NUMERIC(18,2)`, `order_discount_amount` `NUMERIC(18,0)`, `net_goods_total` `NUMERIC(18,0)`, `supplier_cost_total` `NUMERIC(18,0)`, `carrier_cost_total` `NUMERIC(18,0)`, `total_payable` `NUMERIC(18,0)`, `paid_amount` `NUMERIC(18,0)`, `remaining_debt` `NUMERIC(18,0)`, `note`, `completed_at` | `UNIQUE(code)`, `INDEX(supplier_id, status, due_date)` |
| | `purchase_order_items` | `id`, `purchase_order_id` `FK`, `product_id` `FK`, `uom_id` `FK`, `uom_name_snapshot`, `uom_factor` `NUMERIC(18,4)`, `qty` `NUMERIC(18,4)`, `base_qty` `NUMERIC(18,4)`, `vendor_cost` `NUMERIC(18,0)`, `item_discount_type`, `item_discount_value` `NUMERIC(18,2)`, `item_discount_amount` `NUMERIC(18,0)`, `alloc_order_discount` `NUMERIC(18,0)`, `net_goods_amount` `NUMERIC(18,0)`, `alloc_purchase_cost` `NUMERIC(18,0)`, `actual_unit_cost` `NUMERIC(18,2)` | `INDEX(purchase_order_id)` |
| | `purchase_order_costs`, `purchase_cost_types` | `purchase_order_costs(id, purchase_order_id, cost_type, description, amount, paid_to, fund_account_id)`; `purchase_cost_types(id, name UNIQUE, default_paid_to, is_active)` | `CHECK(amount >= 0)` |
| | `purchase_returns`, `purchase_return_items` | Header: `id`, `code`, `supplier_id` `FK`, `purchase_order_id` `FK NULL`, `return_date`, `status`, `total_return_amount`, `total_cost_out`, `return_variance`, `settlement_mode` (`OFFSET_AP`/`CASH_REFUND`), `ap_offset_amount`, `cash_refund_amount`, `note`, `completed_at`. Item: `purchase_return_id` `FK`, `purchase_order_item_id` `FK NULL`, `product_id` `FK`, `uom_id` `FK`, `uom_factor`, `qty`, `base_qty`, `return_unit_price`, `line_total`, `avg_cost_snapshot` | `UNIQUE(code)` |
| **`TT-06`** | `sales_orders` | `id`, `code`, `customer_id` `FK`, `customer_group_id_snapshot` `FK`, `order_date`, `due_date` `DATE`, `status` (`DRAFT`/`CONFIRMED`/`COMPLETED`/`CANCELLED`), `payment_status` (`UNPAID`/`PARTIAL`/`PAID`), `subtotal_amount` `NUMERIC(18,0)`, `order_discount_type`, `order_discount_value` `NUMERIC(18,2)`, `order_discount_amount` `NUMERIC(18,0)`, `credit_used_amount` `NUMERIC(18,0)`, `order_total` `NUMERIC(18,0)`, `paid_amount` `NUMERIC(18,0)`, `remaining_debt` `NUMERIC(18,0)`, `is_credit_override` `BOOLEAN`, `credit_override_note`, `note`, `confirmed_at`, `completed_at` | `UNIQUE(code)`, `INDEX(customer_id, status, due_date)` |
| | `sales_order_items` | `id`, `sales_order_id` `FK`, `product_id` `FK`, `uom_id` `FK`, `uom_name_snapshot`, `uom_factor` `NUMERIC(18,4)`, `qty` `NUMERIC(18,4)`, `base_qty` `NUMERIC(18,4)`, `unit_price` `NUMERIC(18,0)`, `price_rule_type`, `is_manual_price` `BOOLEAN`, `line_discount_type`, `line_discount_value` `NUMERIC(18,2)`, `line_discount_amount` `NUMERIC(18,0)`, `line_total` `NUMERIC(18,0)`, `cost_price_snapshot` `NUMERIC(18,2)` | `INDEX(sales_order_id)` |
| | `sales_returns`, `sales_return_items` | Header: `id`, `code`, `sales_order_id` `FK`, `customer_id` `FK`, `return_date`, `status`, `total_return_amount`, `refund_mode` (`OFFSET_AR`/`CUSTOMER_CREDIT`/`REFUND`), `ar_offset_amount`, `credit_added_amount`, `cash_refund_amount`, `note`, `completed_at`. Item: `sales_return_id` `FK`, `sales_order_item_id` `FK`, `product_id` `FK`, `uom_id` `FK`, `uom_factor`, `qty`, `base_qty`, `return_unit_price`, `line_total`, `orig_cost_snapshot` | `UNIQUE(code)` |
| **`TT-07`** | `order_payments` | `id`, `ref_type`, `ref_id`, `payment_phase` (`DEPOSIT`/`CHECKOUT`/`REFUND`), `fund_account_id` `FK`, `amount` `NUMERIC(18,0)`, `cash_tendered` `NUMERIC(18,0) NULL`, `payment_date`, `cash_transaction_id` `FK` | `INDEX(ref_type, ref_id)`, `CHECK(amount > 0)` |
| | `debt_payments`, `debt_payment_allocations` | Header: `id`, `code`, `party_type` (`CUSTOMER`/`SUPPLIER`), `party_id`, `mode` (`FIFO`/`MANUAL`), `total_amount` `NUMERIC(18,0)`, `payment_date`, `note`. Alloc: `debt_payment_id` `FK`, `target_type`, `target_id`, `allocated_amount` `NUMERIC(18,0)` | `UNIQUE(code)` |
| **`TT-08`** | `stock_takes`, `stock_take_items` | Header: `id`, `code`, `scope_type`, `scope_location`, `take_date`, `status`, `total_diff_qty`, `total_diff_value`, `balanced_at`. Item: `stock_take_id` `FK`, `product_id` `FK`, `counted_uom_id` `FK NULL`, `counted_qty`, `system_on_hand_qty`, `actual_base_qty`, `diff_base_qty`, `avg_cost_snapshot`, `diff_value`, `reason_note` | `UNIQUE(code)` |
| | `inventory_ledger` | `id`, `product_id` `FK`, `change_type` (`PURCHASE_IN`/`PURCHASE_RETURN_OUT`/`SALES_OUT`/`RETURN_IN`/`ADJUST_IN`/`ADJUST_OUT`), `qty_delta` `NUMERIC(18,4)`, `balance_after` `NUMERIC(18,4)`, `unit_cost` `NUMERIC(18,2)`, `ref_type`, `ref_id`, `ref_code`, `created_at` | `INDEX(product_id, created_at DESC)` |
| **`TT-09`** | `fund_accounts` | `id`, `code` `VARCHAR(30)`, `name`, `account_type` (`CASH`/`BUSINESS_BANK`/`E_WALLET`), `bank_name`, `account_no`, `opening_balance` `NUMERIC(18,0)`, `current_balance` `NUMERIC(18,0)`, `is_active` | `UNIQUE(code)` |
| | `expense_categories` | `id`, `name`, `default_include_in_pnl` `BOOLEAN`, `default_segment_scope` (`SHARED`/`RETAIL`/`WHOLESALE`), `is_system` `BOOLEAN`, `is_active` `BOOLEAN` | `UNIQUE(name)` |
| | `cash_transactions` | `id`, `code`, `fund_account_id` `FK`, `tx_type` (`INCOME`/`EXPENSE`/`TRANSFER_IN`/`TRANSFER_OUT`), `amount` `NUMERIC(18,0)`, `balance_after` `NUMERIC(18,0)`, `tx_date`, `expense_category_id` `FK NULL`, `include_in_pnl` `BOOLEAN`, `segment_scope`, `source_type`, `ref_type`, `ref_id`, `ref_code`, `pair_tx_id` `FK NULL`, `is_reversed` `BOOLEAN`, `note`, `created_at` | `UNIQUE(code)`, `INDEX(fund_account_id, tx_date DESC)`, `INDEX(include_in_pnl, tx_date)` |

---

## 3. Thiết kế Giao thức API (`/api/v1/*`) & Luồng Transaction

### 3.1. Chuẩn Phản hồi & Mã lỗi Nghiệp vụ
- Thành công: `{ "success": true, "data": ..., "meta"?: { "page", "limit", "total" } }`.
- Lỗi nghiệp vụ: HTTP `4xx` với `{ "success": false, "error": { "code": "...", "message": "Tiếng Việt cho người dùng", "details"?: ... } }`:
  - `401 UNAUTHORIZED` | `403 ACCOUNT_LOCKED` (kèm `locked_until`)
  - `409 INSUFFICIENT_STOCK` (trả danh sách `[{ product_id, name, required_base_qty, available_qty }]`)
  - `409 CREDIT_LIMIT_OR_OVERDUE` (trả `{ current_debt, credit_limit, new_debt, overdue_orders_count, requires_override: true }` để POS mở modal duyệt ngoại lệ `is_credit_override = true`)
  - `409 IMMUTABLE_DOCUMENT` | `409 STOCK_BELOW_RESERVED`

### 3.2. Danh mục Endpoints Chính theo Màn hình

| Nhóm | Endpoints cốt lõi | Phục vụ MH |
| :--- | :--- | :--- |
| **Auth & Health** | `POST /auth/login`, `POST /auth/logout`, `GET /auth/me`, `PATCH /auth/profile`, `POST /auth/change-password`, `GET /health` | `MH-00`, `MH-13` |
| **Dashboard & Search** | `GET /dashboard?period=7d\|month\|quarter`, `GET /search/global?q=...` | `MH-01`, Header |
| **Products & Pricing** | `GET/POST /products`, `GET/PATCH /products/:id`, `PATCH /products/:id/status`, `POST /products/:id/images`, `DELETE /products/:id/images/:imgId`, `POST /pricing/resolve` *(trả `unit_price`, `price_rule_type`, `candidates`)*, `GET /products/export` | `MH-02`, `MH-03`, `MH-05` |
| **Media (MinIO)** | `GET /api/files/:key(*)` *(route ngoài `/api/v1`, kiểm tra session, stream object từ MinIO)* | Toàn hệ thống |
| **Stock-takes** | `GET/POST /stock-takes`, `GET/PATCH /stock-takes/:id`, `POST /stock-takes/:id/balance`, `POST /stock-takes/:id/cancel` | `MH-04` |
| **Sales & Returns** | `GET/POST /sales-orders`, `GET/PATCH /sales-orders/:id`, `POST /sales-orders/:id/confirm`, `POST /sales-orders/:id/deposit`, `POST /sales-orders/:id/complete`, `POST /sales-orders/:id/cancel`, `GET /sales-orders/:id/print-data`, `GET /sales-orders/:id/pdf`, `GET/POST /sales-returns`, `POST /sales-returns/:id/complete` | `MH-05`, `MH-06` |
| **Purchases & Returns** | `GET/POST /purchase-orders`, `GET/PATCH /purchase-orders/:id`, `POST /purchase-orders/:id/complete`, `POST /purchase-orders/:id/cancel`, `GET/POST /purchase-returns`, `POST /purchase-returns/:id/complete` | `MH-07`, `MH-09` |
| **Customers & A/R** | `GET/POST /customers`, `GET/PATCH /customers/:id`, `PUT /customers/:id/custom-prices`, `POST /customers/:id/debt-payments` *(FIFO hoặc Manual + đa ví)* | `MH-08`, `MH-05` |
| **Suppliers & A/P** | `GET/POST /suppliers`, `GET/PATCH /suppliers/:id`, `POST /suppliers/:id/debt-payments` | `MH-09` |
| **Cashbook** | `GET /cashbook/accounts`, `GET /cashbook/transactions`, `POST /cashbook/income`, `POST /cashbook/expense`, `POST /cashbook/transfer`, `POST /cashbook/transactions/:id/reverse`, `GET /cashbook/export` | `MH-10` |
| **Reports** | `GET /reports/pnl`, `GET /reports/inventory`, `GET /reports/debt-aging`, `GET /reports/:type/export?format=xlsx\|csv` | `MH-11`, `MH-12` |
| **Settings & Backup** | `GET/PUT /settings/store`, `POST/PATCH /settings/fund-accounts`, `CRUD /settings/categories`, `CRUD /settings/locations`, `CRUD /settings/uom-templates`, `CRUD /settings/expense-categories`, `CRUD /settings/purchase-cost-types`, `CRUD /settings/vietqr-banks`, `GET/PATCH /settings/customer-groups`, `POST /backup/download` | `MH-13` |

### 3.3. Trình tự Xử lý 03 Transaction Trọng yếu

1. **`POST /sales-orders/:id/complete` (Chốt xuất kho Bán hàng):**
   - Bắt đầu Transaction (`BEGIN`): lock `sales_orders` (`FOR UPDATE`), verify `status IN ('DRAFT', 'CONFIRMED')`.
   - Lock toàn bộ `products` trong đơn theo thứ tự `product_id ASC` (`FOR UPDATE`).
   - Nếu từ `DRAFT`: check `base_qty <= (on_hand_qty - reserved_qty)`; trừ `on_hand_qty -= base_qty`. Nếu từ `CONFIRMED`: check `on_hand_qty >= base_qty` và `reserved_qty >= base_qty`; trừ `on_hand_qty -= base_qty` & `reserved_qty -= base_qty`. Ghi `cost_price_snapshot = product.avg_cost_price` và thêm `inventory_ledger (SALES_OUT)`.
   - Kiểm tra `credit_used_amount <= customer.credit_balance`; nếu dùng thì trừ `customer.credit_balance -= credit_used_amount` (`credit_used_amount` giảm số tiền phải thu mà **không** giảm `order_total` để tránh trừ trùng doanh thu trả hàng).
   - Tính `new_paid_amount = paid_amount + SUM(payments[].amount)` và `remaining_debt = MAX(0, order_total - credit_used_amount - new_paid_amount)`. Kiểm tra nhóm `RETAIL` bắt buộc `remaining_debt == 0`. Nếu khách buôn còn `remaining_debt > 0`: kiểm tra hạn mức & đơn quá hạn; nếu vi phạm và `!is_credit_override` → `ROLLBACK` trả `409 CREDIT_LIMIT_OR_OVERDUE`.
   - Cập nhật `customer.current_debt += remaining_debt`.
   - Với từng dòng `payments[]`: lock `fund_accounts`, cộng `current_balance += amount`, ghi `cash_transactions (INCOME, include_in_pnl = FALSE)` và `order_payments`. Sinh mã `DH-...` nếu chưa có (`COMPLETED`), `COMMIT`.

2. **`POST /purchase-orders/:id/complete` (Hoàn thành Nhập kho NCC):**
   - `BEGIN`: lock `purchase_orders` (`FOR UPDATE`), tính phân bổ `alloc_order_discount` và `alloc_purchase_cost` (dồn phần dư vào dòng cuối theo `FSD 2.3`).
   - Lock `products` theo `product_id ASC`: tính `avg_cost_new` theo công thức Moving Average (`on_hand_old > 0` vs `<= 0`), cộng `on_hand_qty += base_qty`, cập nhật `avg_cost_price = avg_cost_new`, ghi `inventory_ledger (PURCHASE_IN)`.
   - Nếu có chi phí `paid_to = 'CARRIER'`: bắt buộc có `fund_account_id`; lock `fund_accounts`, trừ `current_balance -= cost.amount`, ghi `cash_transactions (EXPENSE, include_in_pnl = FALSE, source_type = 'AUTO_PURCHASE')`.
   - Xử lý phần trả ngay NCC (`payments[]`) và cộng `remaining_debt` vào `suppliers.current_debt`. `COMMIT`.

3. **`POST /stock-takes/:id/balance` (Cân bằng Kiểm kho):**
   - `BEGIN`: lock `stock_takes` & `products` (`product_id ASC`).
   - Với từng dòng kiểm: nếu `actual_base_qty < product.reserved_qty` → `ROLLBACK` trả `409 STOCK_BELOW_RESERVED`.
   - Nếu `diff_base_qty != 0`: đặt `product.on_hand_qty = actual_base_qty`, ghi `inventory_ledger` (`ADJUST_IN` hoặc `ADJUST_OUT` với `unit_cost = product.avg_cost_price`). Cập nhật `status = 'BALANCED'`, `COMMIT`.

---

## 4. Thiết kế Media (MinIO), PDF Zalo, Excel/CSV & Bảo mật

1. **MinIO Storage Service:**
   - Nhận `multipart/form-data`, xác thực định dạng thực bằng magic bytes (`image/jpeg`, `image/png`, `image/webp`) và size `<= 5 MB`.
   - Dùng `sharp` xóa metadata EXIF, xuất 2 phiên bản WebP:
     - `products/{productId}/{uuid}.webp` (chiều rộng tối đa `1200px`, quality `82`).
     - `products/{productId}/{uuid}_thumb.webp` (resize cover `300×300px`, quality `78`).
   - Đẩy vào MinIO bucket `kiot-lite-images` (policy `Private`). Khi xóa ảnh ở `MH-03`, xóa khỏi DB trước rồi gọi `removeObject` trên MinIO.
   - Route `GET /api/files/*`: kiểm tra session hợp lệ, chuẩn hóa key chống `..` traversal, stream object từ MinIO về client với `Cache-Control: private, max-age=86400`.
2. **Sinh PDF gửi Zalo & In giấy (`A4 / A5 / K80`):**
   - Backend tích hợp **`pdfmake`** nhúng bộ font Unicode tiếng Việt (`Roboto` / `Inter`) để sinh trực tiếp file `HoaDon_<MaDon>_<TenKhach>.pdf` khổ A4 hoặc A5 trên endpoint `GET /api/v1/sales-orders/:id/pdf?size=A5` — tải nhanh `< 300ms` trên cả điện thoại Android/iOS lẫn PC (không phụ thuộc Chromium/Puppeteer cồng kềnh).
   - Trình duyệt sử dụng thêm Print CSS (`@media print`) cho nút **`In ngay`** (hỗ trợ A4, A5 và K80 80mm). Mã **VietQR** sinh SVG/PNG trực tiếp theo chuẩn NAPAS EMVCo (`bin`, `accountNo`, `amount`, `addInfo = MaDon`).
3. **Xuất `.xlsx` & `.csv`:**
   - Dùng `ExcelJS` xuất `.xlsx` chuẩn kiểu số `#,##0`, căn phải tiền tệ, freeze header và dòng `Tổng cộng` dùng công thức `SUM(...)`. Xuất `.csv` gắn `\uFEFF` (UTF-8 BOM) ở đầu stream.
4. **Sao lưu Dữ liệu (`MH-13` Backup Trigger):**
   - Nút `Sao lưu dữ liệu ngay` gọi `pg_dump` (custom/plain `.sql.gz`) + đồng bộ thư mục ảnh MinIO vào file nén `.tar.gz` tạm để Chủ shop tải về dự phòng; tự động hóa định kỳ hằng ngày thực hiện theo `Deployment_Plan_Local.md` ở bước Deploy.

---

## 5. Tham chiếu Chuyển tiếp sang `04_Mockup` & `DB`

- **Cho `04_Mockup`:** Toàn bộ 14 màn hình (`MH-00..13`) gọi đúng hợp đồng dữ liệu tại Mục 3.2; màn hình `MH-05` thiết kế song song khung Desktop 2 cột và Mobile 2 Tab (`Giỏ hàng` / `Thanh toán`) + Sticky Footer, ưu tiên ô chọn hàng không dấu có thumbnail + vị trí kệ (không phụ thuộc scanner) và nút `Tải PDF gửi Zalo`.
- **Cho `DB (PostgreSQL)`:** Chuyển trực tiếp **35 bảng** tại Mục 2.3 thành SQL DDL migration (`001_init_extensions.sql`, `002_core_tables.sql`, `003_indexes_triggers.sql`, `004_seed_defaults.sql`).
