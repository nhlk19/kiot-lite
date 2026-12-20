# TÀI LIỆU THIẾT KẾ HỆ THỐNG (SDD) — `kiot-lite`

| Thông tin | Chi tiết |
| :--- | :--- |
| **Mã & Phiên bản** | `SDD-QLCH-v1.2` |
| **Tài liệu nguồn** | [AGENTS.md](../AGENTS.md) · [BRD.md](../01_BRD/BRD.md) (`v1.2 Final`) · [FSD.md](../02_FSD/FSD.md) (`v1.0`) · [Deployment_Plan_Local.md](../05_ProjectPlan/Deployment_Plan_Local.md) |
| **Stack cố định** | **PostgreSQL 16** (`NUMERIC`, `unaccent`, `pg_trgm`, `pgcrypto`, `SELECT ... FOR UPDATE`) · **MinIO** (Private Bucket) · **Docker Compose** |
| **Stack Web App** | **C# Full-Stack (`.NET 8 LTS`)**: `ASP.NET Core Blazor Web App (InteractiveServer + Static SSR Auth)` + CSS trực tiếp từ `04_Mockup/_shared/styles.css` (`wwwroot/css/kiot.css`) + `EF Core 8 (Npgsql) + Raw SQL + DbUp` đóng gói chung 1 container `app` (Debian `mcr.microsoft.com/dotnet/aspnet:8.0`, không dùng Alpine) |

---

## 1. Kiến trúc Tổng thể & Phân lớp Ứng dụng

### 1.1. Kiến trúc Triển khai Logic (4 Services — Tham chiếu `Deployment_Plan_Local.md`)
*(Chỉ là thiết kế kiến trúc; phần cấu hình và chạy Docker/VPN thực tế thực hiện ở bước Deploy sau `Code`)*

```mermaid
flowchart TB
    CLIENT["Trình duyệt Desktop / Mobile (Wi-Fi hoặc Tailscale HTTPS)"] -->|"127.0.0.1 / Tailscale"| PROXY["proxy: Caddy / Nginx (Reverse Proxy + WebSocket /_blazor)"]
    PROXY --> APP["app: ASP.NET Core .NET 8 Blazor Web App (InteractiveServer + Static SSR Auth + Minimal API File/PDF/Export/Backup)"]
    APP -->|"EF Core 8 + Raw SQL (SELECT FOR UPDATE) + DbUp"| PG[("postgres: PostgreSQL 16 + unaccent + pg_trgm + pgcrypto")]
    APP -->|"MinIO .NET SDK (Private Bucket)"| MINIO[("minio: MinIO Object Storage")]
```

- **Cô lập mạng & Proxy:** `postgres` (`5432`) và `minio` (`9000`/`9001`) chỉ nằm trong mạng Docker nội bộ, không mở port ra host hay Internet. `proxy` chuyển tiếp `X-Forwarded-For`/`X-Forwarded-Proto` và hỗ trợ WebSocket (`Upgrade`, `Connection`) cho Blazor SignalR `/_blazor`.
- **Phân lớp Ứng dụng (`app` — 100% C# `.NET 8 LTS`):**
  - `UI & HTTP/Auth Layer`:
    - `MH-00` Đăng nhập/Đăng xuất dùng **Static SSR** (`POST /auth/login`, `POST /auth/logout`) với **ASP.NET Core Cookie Authentication** (`HttpOnly`, `SameSite=Lax`, persistent 30 ngày khi bật *"Ghi nhớ đăng nhập"*), lưu khóa DataProtection ra volume `/app/keys`, bật `UseForwardedHeaders()` sau Reverse Proxy, giới hạn tốc độ bằng `Microsoft.AspNetCore.RateLimiting`, băm/đối chiếu mật khẩu bằng `BCrypt.Net-Next` (`BCrypt.Verify` / `HashPassword(..., workFactor: 10)` — cấm `EnhancedVerify`/`EnhancedHashPassword` để tương thích hash `$2a$10$` từ `pgcrypto`).
    - Giao diện 14 màn hình (`MH-00..13`) dùng **Blazor `InteractiveServer`**, tái sử dụng thẳng `04_Mockup/_shared/styles.css` (`wwwroot/css/kiot.css`) — không cần build pipeline JS/CSS bên ngoài; port biểu đồ SVG từ `04_Mockup/_shared/charts.js` sang Razor component; chỉ dùng JS Interop tối thiểu (`wwwroot/js/kiot-interop.js`) cho `window.print()` + `@page`, phím tắt `/` & `Escape`, và lưu nháp tạm `sessionStorage` kết hợp `DRAFT` DB + tăng `CircuitOptions.DisconnectedCircuitRetentionPeriod` (5–10 phút) cùng thông báo reconnect tiếng Việt để chuyển sang Zalo trên 4G không mất giỏ hàng POS (`MH-05`) / phiếu kiểm kho (`MH-04`).
    - Validation dùng `FluentValidation` (tiêm và gọi tường minh `IValidator<T>`, không dùng auto-validation cũ); xử lý lỗi tập trung qua `IExceptionHandler` và `DomainResult`/`DomainException` mang mã lỗi chuẩn.
  - `Domain Services` (tiêm trực tiếp qua DI vào Blazor components & Minimal API endpoints): 15 dịch vụ (`AuthService`, `SettingsService`, `PricingService` (`MIN` engine), `InventoryService`, `StockTakeService`, `PurchasingService`, `SalesService`, `ReturnService`, `DebtService`, `CashbookService`, `AlertService`, `ReportService`, `MediaService`, `PrintExportService`, `BackupService`) kèm `DevDemoSeeder` (chỉ chạy ở `ASPNETCORE_ENVIRONMENT=Development` với cờ `--seed-demo` hoặc `--seed-demo-only`, giữ sạch dữ liệu Go-live tại `004_seed_defaults.sql`).
  - `Data Access`: **EF Core 8 (`Npgsql.EntityFrameworkCore.PostgreSQL`)** cho CRUD/entity thông qua **`IDbContextFactory<AppDbContext>`** (`await using var db = await dbFactory.CreateDbContextAsync(ct)` — cấm inject `AppDbContext` dạng `Scoped` dài hạn trong Blazor Server) + **Raw SQL (`FromSqlInterpolated` / `NpgsqlCommand`)** cho khóa dòng `SELECT ... FOR UPDATE`, tìm kiếm `immutable_unaccent`/`pg_trgm`, hàm `public.next_document_code(p_doc_type, p_doc_date)` và báo cáo `P&L`/XNT/Tuổi nợ; quản lý schema theo hướng **SQL-first bằng `DbUp` (`dbup-postgresql`, bắt buộc `.WithVariablesDisabled()` do SQL dùng `$$`)** chạy trực tiếp `db/migrations/*.sql` *(cấm `ef migrations`)*. Mọi phép tính tiền/số lượng/tỷ lệ dùng **`decimal`** + helper **`MidpointRounding.AwayFromZero`** *(cấm `float`/`double`; đã lược bỏ thuế VAT theo `DECISION-04`)*; dùng `long` cho PK (trừ `store_settings.id` là `short`), `DateOnly` cho cột `DATE`, `DateTimeOffset` + `TZ=Asia/Ho_Chi_Minh` cho `TIMESTAMPTZ`.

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
- **Extensions bắt buộc:** `CREATE EXTENSION IF NOT EXISTS unaccent;`, `CREATE EXTENSION IF NOT EXISTS pg_trgm;`, `CREATE EXTENSION IF NOT EXISTS pgcrypto;` *(dùng băm BCrypt khi seed tài khoản Admin `VT-01`)*.
- **Tìm kiếm Tiếng Việt không dấu (`< 500ms` POS):** Tạo hàm `public.immutable_unaccent(text)` (`IMMUTABLE PARALLEL SAFE STRICT`) bọc `public.unaccent('public.unaccent', $1)` (map bổ sung `'đ'/'Đ' -> 'd'/'D'`) và hàm `public.normalize_search_text(VARIADIC parts text[])`, kết hợp cột/trigger `search_text` và `GIN INDEX ... gin_trgm_ops` trên `products`, `customers`, `suppliers`.
- **Sinh mã chứng từ (`BR-02`):** Bảng `document_sequences (doc_type, prefix_date, last_seq)` cập nhật nguyên tử qua hàm `public.next_document_code(p_doc_type, p_doc_date)` (`INSERT ... ON CONFLICT (doc_type, prefix_date) DO UPDATE SET last_seq = last_seq + 1 RETURNING last_seq`) trong chính Transaction chốt chứng từ → định dạng `{PREFIX}-YYYYMMDD-{000}` *(tầng C# truyền tường minh ngày hiện tại theo múi giờ `Asia/Ho_Chi_Minh`)*.
- **Kiểu dữ liệu chuẩn:** Tiền VNĐ `NUMERIC(18,0)`; Giá vốn bình quân & giá trị CK `NUMERIC(18,2)` *(riêng `fixed_discount_pct` là `NUMERIC(5,2)`)*; SL quy đổi & hệ số ĐVT `NUMERIC(18,4)`.

### 2.3. Chi tiết Bảng & Ràng buộc Dữ liệu

| Nhóm | Bảng | Các cột cốt lõi & Kiểu dữ liệu | Khóa / Index / Ràng buộc quan trọng |
| :--- | :--- | :--- | :--- |
| **`TT-10`** | `users` | `id`, `username` `VARCHAR(50)`, `display_name` `VARCHAR(100)`, `phone` `VARCHAR(30)`, `password_hash` `TEXT`, `failed_attempts` `SMALLINT`, `locked_until` `TIMESTAMPTZ`, `last_login_at` `TIMESTAMPTZ` | `UNIQUE(username)` *(1 Admin duy nhất `VT-01`)* |
| | `store_settings` | `id` `SMALLINT` (=1), `store_name`, `phone`, `address`, `logo_object_key`, `default_print_size` (`A4`/`A5`/`K80`), `ap_due_soon_days` `SMALLINT`, `footer_note`, `vietqr_bank_bin`, `vietqr_account_no`, `vietqr_account_name` | Single-row check `id = 1`, `CHECK(ap_due_soon_days >= 0)` |
| | `uom_templates`, `vietqr_banks`, `document_sequences` | `uom_templates(id, name UNIQUE, default_factor, is_active)`; `vietqr_banks(id, bin, short_name, name, is_active)`; `document_sequences(doc_type, prefix_date, last_seq INT)` | `UNIQUE(bin)`, `UNIQUE(short_name)` trên `vietqr_banks`; `PK(doc_type, prefix_date)` |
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
| **`TT-08`** | `stock_takes`, `stock_take_items` | Header: `id`, `code`, `scope_type`, `scope_location`, `take_date`, `status`, `total_diff_qty`, `total_diff_value`, `note` `TEXT`, `balanced_at`. Item: `stock_take_id` `FK`, `product_id` `FK`, `counted_uom_id` `FK NULL`, `counted_qty`, `system_on_hand_qty`, `actual_base_qty`, `diff_base_qty`, `avg_cost_snapshot`, `diff_value`, `reason_note` | `UNIQUE(code)`, `UNIQUE(stock_take_id, product_id)` |
| | `inventory_ledger` | `id`, `product_id` `FK`, `change_type` (`PURCHASE_IN`/`PURCHASE_RETURN_OUT`/`SALES_OUT`/`RETURN_IN`/`ADJUST_IN`/`ADJUST_OUT`), `qty_delta` `NUMERIC(18,4)`, `balance_after` `NUMERIC(18,4)`, `unit_cost` `NUMERIC(18,2)`, `ref_type`, `ref_id`, `ref_code`, `created_at` | `INDEX(product_id, created_at DESC)` |
| **`TT-09`** | `fund_accounts` | `id`, `code` `VARCHAR(30)`, `name`, `account_type` (`CASH`/`BUSINESS_BANK`/`E_WALLET`), `bank_name`, `account_no`, `opening_balance` `NUMERIC(18,0)`, `current_balance` `NUMERIC(18,0)`, `is_active` | `UNIQUE(code)` |
| | `expense_categories` | `id`, `name`, `default_include_in_pnl` `BOOLEAN`, `default_segment_scope` (`SHARED`/`RETAIL`/`WHOLESALE`), `is_system` `BOOLEAN`, `is_active` `BOOLEAN` | `UNIQUE(name)` |
| | `cash_transactions` | `id`, `code`, `fund_account_id` `FK`, `tx_type` (`INCOME`/`EXPENSE`/`TRANSFER_IN`/`TRANSFER_OUT`), `amount` `NUMERIC(18,0)`, `balance_after` `NUMERIC(18,0)`, `tx_date`, `expense_category_id` `FK NULL`, `include_in_pnl` `BOOLEAN`, `segment_scope`, `source_type`, `ref_type`, `ref_id`, `ref_code`, `pair_tx_id` `FK NULL`, `is_reversed` `BOOLEAN`, `note`, `created_at` | `UNIQUE(code)`, `INDEX(fund_account_id, tx_date DESC)`, `INDEX(include_in_pnl, tx_date)` |

---

## 3. Thiết kế Tầng Dịch vụ C#, HTTP Endpoints & Luồng Transaction

### 3.1. Chuẩn Kết quả Dịch vụ, Phản hồi HTTP & Mã lỗi Nghiệp vụ
- **Thao tác nghiệp vụ nội bộ (14 màn hình Blazor `InteractiveServer`):** Gọi trực tiếp **C# Application/Domain Services** trả `DomainResult<T>` hoặc ném `DomainException(code, message, details)` — không cần vòng qua REST JSON nội bộ.
- **HTTP Endpoints bắt buộc (Static SSR & Minimal APIs):** Phản hồi tệp tải/stream (`image/webp`, `application/pdf`, `.xlsx`, `.csv`, `.tar.gz`), redirect SSR (`/auth/login`, `/auth/logout`), hoặc JSON `{ "success": true, "data": ... }`; khi có lỗi HTTP trả `4xx` theo `{ "success": false, "error": { "code": "...", "message": "Tiếng Việt cho người dùng", "details"?: ... } }`.
- **Bộ mã lỗi nghiệp vụ chuẩn (dùng chung cho `DomainException` và HTTP `4xx`):**
  - `UNAUTHORIZED` (`401`) | `ACCOUNT_LOCKED` (`403`, kèm `locked_until`)
  - `INSUFFICIENT_STOCK` (`409`, trả danh sách `[{ product_id, name, required_base_qty, available_qty }]`)
  - `CREDIT_LIMIT_OR_OVERDUE` (`409`, trả `{ current_debt, credit_limit, new_debt, overdue_orders_count, requires_override: true }` để POS mở modal duyệt ngoại lệ `is_credit_override = true`)
  - `IMMUTABLE_DOCUMENT` (`409`) | `STOCK_BELOW_RESERVED` (`409`)

### 3.2. Danh mục Domain Services & HTTP Endpoints theo Màn hình

- **HTTP Endpoints bắt buộc (Static SSR & Minimal APIs):**
  - Auth & Health: `POST /auth/login`, `POST /auth/logout` *(Static SSR Cookie Auth)*, `GET /health`
  - File Proxy (MinIO): `GET /api/files/{**key}` *(xác thực Cookie session, chống `..` traversal, stream object)*
  - PDF Zalo: `GET /api/v1/sales-orders/{id}/pdf?size=A4|A5`
  - Xuất bảng tính & tài liệu: `GET /api/v1/products/export`, `GET /api/v1/cashbook/export` (trần `50.000` dòng), `GET /api/v1/reports/{type}/export?format=xlsx|csv`, `GET /api/v1/guide/pdf`
  - Trang phụ trợ ngoài `MH-00..13`: `/notifications` (Hòm thông báo & cảnh báo, lọc tìm kiếm không dấu), `/settings/guide` & `/guide` (Hướng dẫn sử dụng toàn màn hình)
  - Sao lưu & Khôi phục (`MH-13` Tab 5): `GET /api/v1/backup/status`, `POST /api/v1/backup/download`, `POST /api/v1/backup/restore`

| Nhóm | C# Domain Services (gọi trực tiếp từ Blazor) & HTTP Endpoints | Phục vụ MH |
| :--- | :--- | :--- |
| **Auth & Health** | HTTP `POST /auth/login`, `POST /auth/logout`, `GET /health`; `AuthService` (`GetProfileAsync`, `UpdateProfileAsync`, `ChangePasswordAsync`) | `MH-00`, `MH-13` |
| **Dashboard & Search** | `ReportService.GetDashboardAsync(period)` (`7d\|month\|quarter`), `AlertService.GetAlertsAsync()`, `InventoryService.SearchGlobalAsync(query)` | `MH-01`, Header |
| **Products & Pricing** | `InventoryService` (CRUD sản phẩm, ĐVT, trạng thái), `MediaService` (upload/xóa ảnh), `PricingService.ResolvePriceAsync(...)` *(trả `unit_price`, `price_rule_type`, `candidates`)*, `PrintExportService` (HTTP `GET /api/v1/products/export`) | `MH-02`, `MH-03`, `MH-05` |
| **Media (MinIO)** | HTTP `GET /api/files/{**key}` *(kiểm tra Cookie session, stream object từ MinIO)* | Toàn hệ thống |
| **Stock-takes** | `StockTakeService` (CRUD phiếu kiểm, `BalanceAsync`, `CancelAsync`) | `MH-04` |
| **Sales & Returns** | `SalesService` (CRUD đơn, `ConfirmAsync`, `AddDepositAsync`, `CompleteAsync`, `CancelAsync`, `GetPrintDataAsync`), `ReturnService` (CRUD & `CompleteSalesReturnAsync`), `PrintExportService` (HTTP `GET /api/v1/sales-orders/{id}/pdf?size=A4\|A5`) | `MH-05`, `MH-06` |
| **Purchases & Returns** | `PurchasingService` (CRUD phiếu nhập, `CompleteAsync`, `CancelAsync`), `ReturnService` (CRUD & `CompletePurchaseReturnAsync`) | `MH-07`, `MH-09` |
| **Customers & A/R** | `DebtService` (CRUD khách, `SaveCustomPricesAsync`, `CollectCustomerDebtAsync` theo `FIFO`/`MANUAL` + đa ví) | `MH-08`, `MH-05` |
| **Suppliers & A/P** | `DebtService` (CRUD NCC, `PaySupplierDebtAsync`) | `MH-09` |
| **Cashbook** | `CashbookService` (danh sách ví/giao dịch kèm lọc danh mục chi phí & tìm kiếm không dấu trên toàn bộ kết quả lọc SQL, trần export `50.000` dòng, `CreateIncomeAsync`, `CreateExpenseAsync`, `TransferAsync`, `ReverseTransactionAsync`), `PrintExportService` (HTTP `GET /api/v1/cashbook/export`, hỗ trợ `expenseCategoryId`) | `MH-10` |
| **Reports** | `ReportService` (`GetPnlAsync` với tỷ lệ phân bổ `SHARED` clamp trong `[0, 1]`, ghi nhận đơn `COMPLETED` theo `COALESCE(o.completed_at, o.order_date)`, `GetInventoryReportAsync`, `GetDebtAgingAsync`), `PrintExportService` (HTTP `GET /api/v1/reports/{type}/export?format=xlsx\|csv`) | `MH-11`, `MH-12` |
| **Settings & Backup** | `SettingsService` (`store_settings`, `fund_accounts`, `categories`, `storage_locations` — đồng bộ `products.storage_location` khi đổi tên kệ, `uom_templates`, `expense_categories`, `purchase_cost_types`, `vietqr_banks`, `customer_groups`), `BackupService` (`GetStatusAsync`, `CreateBackupStreamAsync`, `CreateAndSaveBackupToDiskWithDetailsAsync`, `RestoreFromStreamAsync`, `ExtractArchiveSafeAsync`, `ValidateArchiveEntryPath`, `FilterRestoreTocLines`, `IsOnlyToleratedCrossVersionRestoreError`); HTTP `GET /api/v1/backup/status`, `POST /api/v1/backup/download`, `POST /api/v1/backup/restore`, `GET /api/v1/guide/pdf` | `MH-13` |

### 3.3. Trình tự Xử lý 03 Transaction Trọng yếu
*(Mọi transaction tạo `AppDbContext` mới từ `IDbContextFactory<AppDbContext>`, mở `BeginTransactionAsync`, khóa dòng bằng Raw SQL `SELECT ... FOR UPDATE` theo `product_id ASC`, làm tròn `decimal` với `MidpointRounding.AwayFromZero` và sinh mã qua `public.next_document_code` theo ngày `Asia/Ho_Chi_Minh`.)*

1. **`SalesService.CompleteAsync` (Chốt xuất kho Bán hàng):**
   - Bắt đầu Transaction (`BEGIN`): lock `sales_orders` (`FOR UPDATE`), verify `status IN ('DRAFT', 'CONFIRMED')`.
   - Lock toàn bộ `products` trong đơn theo thứ tự `product_id ASC` (`FOR UPDATE`).
   - Nếu từ `DRAFT`: check `base_qty <= (on_hand_qty - reserved_qty)`; trừ `on_hand_qty -= base_qty`. Nếu từ `CONFIRMED`: check `on_hand_qty >= base_qty` và `reserved_qty >= base_qty`; trừ `on_hand_qty -= base_qty` & `reserved_qty -= base_qty`. Ghi `cost_price_snapshot = product.avg_cost_price` và thêm `inventory_ledger (SALES_OUT)`.
   - Kiểm tra `credit_used_amount <= customer.credit_balance`; nếu dùng thì trừ `customer.credit_balance -= credit_used_amount` (`credit_used_amount` giảm số tiền phải thu mà **không** giảm `order_total` để tránh trừ trùng doanh thu trả hàng).
   - Tính `new_paid_amount = paid_amount + SUM(payments[].amount)` và `remaining_debt = MAX(0, order_total - credit_used_amount - new_paid_amount)`. Kiểm tra nhóm `RETAIL` bắt buộc `remaining_debt == 0`. Nếu khách buôn còn `remaining_debt > 0`: kiểm tra hạn mức & đơn quá hạn; nếu vi phạm và `!is_credit_override` → `ROLLBACK`, ném `DomainException(CREDIT_LIMIT_OR_OVERDUE)` (`409`).
   - Cập nhật `customer.current_debt += remaining_debt`.
   - Với từng dòng `payments[]`: lock `fund_accounts`, cộng `current_balance += amount`, ghi `cash_transactions (INCOME, include_in_pnl = FALSE)` và `order_payments`. Sinh mã `DH-...` nếu chưa có (`COMPLETED`), `COMMIT`.

2. **`PurchasingService.CompleteAsync` (Hoàn thành Nhập kho NCC):**
   - `BEGIN`: lock `purchase_orders` (`FOR UPDATE`), tính phân bổ `alloc_order_discount` và `alloc_purchase_cost` (`MidpointRounding.AwayFromZero`, dồn phần dư vào dòng cuối theo `FSD 2.3`).
   - Lock `products` theo `product_id ASC`: tính `avg_cost_new` theo công thức Moving Average (`on_hand_old > 0` vs `<= 0`), cộng `on_hand_qty += base_qty`, cập nhật `avg_cost_price = avg_cost_new`, ghi `inventory_ledger (PURCHASE_IN)`.
   - Nếu có chi phí `paid_to = 'CARRIER'`: bắt buộc có `fund_account_id`; lock `fund_accounts`, trừ `current_balance -= cost.amount`, ghi `cash_transactions (EXPENSE, include_in_pnl = FALSE, source_type = 'AUTO_PURCHASE')`.
   - Xử lý phần trả ngay NCC (`payments[]`) và cộng `remaining_debt` vào `suppliers.current_debt`. `COMMIT`.

3. **`StockTakeService.BalanceAsync` (Cân bằng Kiểm kho):**
   - `BEGIN`: lock `stock_takes` & `products` (`product_id ASC`).
   - Với từng dòng kiểm: nếu `actual_base_qty < product.reserved_qty` → `ROLLBACK`, ném `DomainException(STOCK_BELOW_RESERVED)` (`409`).
   - Nếu `diff_base_qty != 0`: đặt `product.on_hand_qty = actual_base_qty`, ghi `inventory_ledger` (`ADJUST_IN` hoặc `ADJUST_OUT` với `unit_cost = product.avg_cost_price`). Cập nhật `status = 'BALANCED'`, `COMMIT`.

---

## 4. Thiết kế Media (MinIO), PDF Zalo, Excel/CSV & Backup (`.NET 8`)

1. **MinIO Storage Service (`MediaService`):**
   - Nhận luồng ảnh từ `InputFile` / upload stream (copy sang `MemoryStream` có giới hạn `<= 5 MB`), xác thực định dạng thực bằng magic bytes và kích thước qua **`SkiaSharp` (`SKCodec.Create`)** (`SKEncodedImageFormat.Jpeg`, `Png`, `Webp`) trước khi giải nén pixel (`<= 10000px`, `<= 25M pixels`).
   - Dùng **`SkiaSharp`** xoay ảnh theo EXIF `EncodedOrigin`, mã hóa lại WebP sạch metadata (tự loại bỏ EXIF/XMP/IPTC), xuất:
     - `products/{productId}/{uuid}.webp` (chiều rộng/cao tối đa `1200px`, giữ nguyên tỷ lệ, quality `82`).
     - `products/{productId}/{uuid}_thumb.webp` (resize cover crop vuông `300×300px`, quality `78`).
     - `store/logo_{uuid}.webp` (resize fit tối đa `400px`, giữ nguyên tỷ lệ khung hình, quality `85`).
   - Đẩy vào MinIO bucket `kiot-lite-images` (policy `Private`) qua **`Minio` .NET SDK** (`PutObjectAsync`, `GetObjectAsync`, `RemoveObjectAsync`). Khi xóa ảnh ở `MH-03`, xóa khỏi DB trước rồi gọi `RemoveObjectAsync` trên MinIO.
   - Endpoint `GET /api/files/{**key}`: kiểm tra Cookie session hợp lệ, chuẩn hóa key chống `..` traversal, stream object từ MinIO về client với `Cache-Control: private, max-age=86400`.
2. **Sinh PDF gửi Zalo & In giấy (`A4 / A5 / K80` — `PrintExportService`):**
   - Tích hợp **`QuestPDF`** *(Community License — cấu hình `QuestPDF.Settings.License = LicenseType.Community` khi khởi động, miễn phí cho doanh thu `< $1M/năm`; chạy trên Debian `glibc`, không dùng `-alpine`)* nhúng bộ font Unicode tiếng Việt (`Roboto` / `Inter` `.ttf` qua `FontManager.RegisterFont`) để sinh trực tiếp file `HoaDon_<MaDon>_<TenKhach>.pdf` khổ A4 hoặc A5 trên endpoint `GET /api/v1/sales-orders/{id}/pdf?size=A5` — tải nhanh `< 300ms` trên cả điện thoại Android/iOS lẫn PC (không phụ thuộc trình duyệt headless cồng kềnh).
   - Trình duyệt sử dụng thêm Print CSS (`@media print` + `@page` qua `window.print()` trong `wwwroot/js/kiot-interop.js`) cho nút **`In ngay`** (hỗ trợ A4, A5 và K80 80mm). Mã **VietQR** sinh SVG/PNG trực tiếp theo chuẩn NAPAS EMVCo (`bin`, `accountNo`, `amount`, `addInfo = MaDon`) bằng **`QRCoder`**.
3. **Xuất `.xlsx` & `.csv` (`PrintExportService`):**
   - Dùng **`ClosedXML`** xuất `.xlsx` chuẩn kiểu số `#,##0`, căn phải tiền tệ, `FreezeRows`, đặt độ rộng cột rõ ràng kèm cấu hình an toàn `DefaultGraphicEngine("DejaVu Sans")` (fallback tự động nếu thiếu font hệ thống) và dòng `Tổng cộng` dùng công thức `SUM(...)`. Xuất `.csv` gắn UTF-8 BOM (`0xEF 0xBB 0xBF` via `encoding.GetPreamble()`) ở đầu mảng byte để Microsoft Excel mở không lỗi tiếng Việt.
4. **Sao lưu & Khôi phục Dữ liệu (`MH-13` Tab 5 — `BackupService`):**
   - **Trạng thái (`GET /api/v1/backup/status`):** Trả thông tin bản sao lưu gần nhất (`MinioIncluded`, dung lượng, số ảnh) và trạng thái sẵn sàng của `pg_dump` / `pg_restore`.
   - **Sao lưu ngay (`POST /api/v1/backup/download` & CLI `--run-backup`):** Dùng khóa liên tiến trình (`.backup.lock` `FileShare.None` + `SemaphoreSlim`) để chống xung đột giữa Web `PID 1` và lịch tự động 23:00; CLI `--run-backup` bỏ qua `DbUp` migration. Gọi `pg_dump -Fc` *(qua `ProcessStartInfo.ArgumentList` + biến môi trường `PGPASSWORD`; cài `postgresql-client-16` trong container production)* + tải đồng bộ object từ MinIO qua `Minio` SDK, đóng gói thành 1 file `.tar.gz` bằng `System.Formats.Tar` & `GZipStream` và stream trực tiếp qua `CreateBackupStreamAsync` (không nạp toàn bộ 200 MB vào RAM). Ghi minh bạch cờ `MinioIncluded` vào `manifest.json` và `last-backup.json`.
   - **Khôi phục (`POST /api/v1/backup/restore`):** Cấu hình giới hạn upload `204 MB` (`RequestSizeLimitAttribute` & `MultipartBodyLengthLimit` cho gói tối đa `200 MB`), giải nén an toàn qua `ExtractArchiveSafeAsync` & `ValidateArchiveEntryPath` (chặn tuyệt đối `..` / đường dẫn tuyệt đối / symlink / hardlink / entry đặc biệt), kiểm tra header `PGDMP` và `pg_restore --list` rồi lọc bỏ `COMMENT - EXTENSION` / `SCHEMA - public` (`FilterRestoreTocLines`). Tự chụp bản dự phòng `safety.dump` để tự rollback nếu lỗi, ngắt các kết nối cũ (`pg_terminate_backend`), tạo lại schema `public` sạch, chạy `pg_restore --no-owner --no-privileges -L toc.list` (dùng `--single-transaction --exit-on-error` khi client `<=` server; nếu client PG `>= 17` chạy vào server `< 17` thì dùng guard `IsOnlyToleratedCrossVersionRestoreError` chỉ bỏ qua duy nhất lỗi `SET transaction_timeout = 0`), xác minh bảng `users`, sau đó khôi phục lại ảnh lên bucket `kiot-lite-images`.

---

## 5. Hiện trạng Triển khai & Chuyển tiếp sang `Deploy`

- **Từ `04_Mockup` (đã đối chiếu):** Toàn bộ 14 màn hình (`MH-00..13`) khớp hợp đồng dữ liệu tại Mục 3.2; màn hình `MH-05` thiết kế song song khung Desktop 2 cột và Mobile 2 Tab (`Giỏ hàng` / `Thanh toán`) + Sticky Footer, tái sử dụng trực tiếp `04_Mockup/_shared/styles.css` (`wwwroot/css/kiot.css`) và port biểu đồ SVG từ `04_Mockup/_shared/charts.js` sang `GroupedBarChart.razor` & `SegmentComparisonChart.razor`.
- **Từ `DB (PostgreSQL)` (đã khởi tạo):** Bộ 6 file SQL DDL migration (`db/migrations/001_init_extensions.sql` .. `006_perf_indexes.sql`) đã triển khai đầy đủ **35 bảng**, index `GIN(search_text gin_trgm_ops)`, trigger `search_text`/`updated_at`, hàm `next_document_code`, hardening constraints và dữ liệu seed mặc định.
- **Từ `Code (C# .NET 8 LTS)` & `Deploy`:** Đã hoàn thiện `KiotLite.sln` ([src/KiotLite.Web](../src/KiotLite.Web/) + [tests/KiotLite.Tests](../tests/KiotLite.Tests/)) pin `.NET 8.0.420` tại [global.json](../global.json), chạy `DbUp` (`.WithVariablesDisabled()`) trên `db/migrations/*.sql`, tuân thủ [kiot-dotnet-conventions](../.agents/skills/kiot-dotnet-conventions/SKILL.md), đạt **`142/142` tests passing**, kèm bộ Production Docker ([Dockerfile](../Dockerfile), [docker-compose.yml](../docker-compose.yml), `deploy/Caddyfile`, `deploy/windows/*`).
