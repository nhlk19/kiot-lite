-- ============================================================================
-- kiot-lite (PostgreSQL 16)
-- Migration 004: Default Seed Data (Idempotent — ON CONFLICT DO NOTHING)
-- Tham chiếu: 03_SDD/SDD.md, 02_FSD/FSD.md, 05_ProjectPlan/Deployment_Plan_Local.md
-- ============================================================================

-- 1. Cấu hình cửa hàng mặc định (single-row id = 1)
INSERT INTO store_settings (
  id,
  store_name,
  phone,
  address,
  default_print_size,
  ap_due_soon_days,
  footer_note
)
VALUES (
  1,
  'Cửa hàng Kiot-Lite',
  '',
  '',
  'A5',
  2,
  'Cảm ơn Quý khách đã ủng hộ!'
)
ON CONFLICT (id) DO NOTHING;

-- 2. 4 nhóm khách hàng chuẩn (TT-03)
INSERT INTO customer_groups (code, name, default_credit_limit, default_payment_days, sort_order, is_active)
VALUES
  ('RETAIL',          'Khách lẻ (B2C)',        0,         0,  1, TRUE),
  ('MECHANIC_GARAGE', 'Thợ / Gara dịch vụ',    20000000,  15, 2, TRUE),
  ('DEALER_L1',       'Đại lý cấp 1',          50000000,  15, 3, TRUE),
  ('WHOLESALE_BULK',  'Khách sỉ số lượng lớn', 100000000, 30, 4, TRUE)
ON CONFLICT (code) DO NOTHING;

-- 3. Khách hàng vãng lai mặc định cho màn hình POS (MH-05)
INSERT INTO customers (
  code,
  name,
  group_id,
  fixed_discount_pct,
  credit_limit,
  default_payment_days,
  current_debt,
  credit_balance,
  is_active
)
SELECT
  'KH-LE',
  'Khách lẻ (B2C)',
  cg.id,
  0,
  0,
  0,
  0,
  0,
  TRUE
FROM customer_groups cg
WHERE cg.code = 'RETAIL'
ON CONFLICT (code) DO NOTHING;

-- 4. 2 ví Sổ quỹ mặc định (Số dư đầu kỳ = 0 để Chủ shop tự nhập lúc Go-live: DECISION-09)
INSERT INTO fund_accounts (code, name, account_type, opening_balance, current_balance, is_active)
VALUES
  ('CASH',          'Tiền mặt tại quầy',       'CASH',          0, 0, TRUE),
  ('BUSINESS_BANK', 'Ngân hàng Hộ kinh doanh', 'BUSINESS_BANK', 0, 0, TRUE)
ON CONFLICT (code) DO NOTHING;

-- 5. Danh mục chi phí vận hành & hệ thống (BR-12, BR-13)
INSERT INTO expense_categories (name, default_include_in_pnl, default_segment_scope, is_system, is_active)
VALUES
  ('Ship nội thành / Giao hàng',      TRUE,  'SHARED',    FALSE, TRUE),
  ('Bao bì / Thùng carton đóng gói',  TRUE,  'WHOLESALE', FALSE, TRUE),
  ('Thuê mặt bằng & Điện nước',       TRUE,  'SHARED',    FALSE, TRUE),
  ('Chi phí bán lẻ tại quầy',         TRUE,  'RETAIL',    FALSE, TRUE),
  ('Rút tiền cá nhân (Chủ shop)',     FALSE, 'SHARED',    TRUE,  TRUE)
ON CONFLICT (name) DO NOTHING;

-- 6. Loại chi phí mua hàng mặc định (MH-07, DECISION-06)
INSERT INTO purchase_cost_types (name, default_paid_to, is_active)
VALUES
  ('Cước xe tải / Chành xe',      'CARRIER',  TRUE),
  ('Phí bốc xếp / Vận chuyển',    'CARRIER',  TRUE),
  ('Phí trung chuyển NCC thu hộ', 'SUPPLIER', TRUE)
ON CONFLICT (name) DO NOTHING;

-- 7. Đơn vị tính mẫu gợi ý (MH-03, MH-13)
INSERT INTO uom_templates (name, default_factor, is_active)
VALUES
  ('Chai',  1,  TRUE),
  ('Cái',   1,  TRUE),
  ('Bộ',    1,  TRUE),
  ('Hộp',   2,  TRUE),
  ('Can',   4,  TRUE),
  ('Thùng', 24, TRUE)
ON CONFLICT (name) DO NOTHING;

-- 8. Danh mục ngân hàng VietQR phổ biến (chuẩn BIN NAPAS)
INSERT INTO vietqr_banks (bin, short_name, name, is_active)
VALUES
  ('970418', 'BIDV', 'BIDV - NH Đầu tư & Phát triển VN',  TRUE),
  ('970436', 'VCB',  'Vietcombank - Ngoại thương VN',     TRUE),
  ('970407', 'TCB',  'Techcombank - Kỹ thương VN',        TRUE),
  ('970422', 'MB',   'MB Bank - Quân đội',                TRUE),
  ('970416', 'ACB',  'ACB - Á Châu',                      TRUE),
  ('970415', 'VTB',  'VietinBank - Công thương VN',       TRUE),
  ('970405', 'AGR',  'Agribank - Nông nghiệp & PTNT VN',  TRUE),
  ('970432', 'VPB',  'VPBank - Việt Nam Thịnh Vượng',     TRUE),
  ('970423', 'TPB',  'TPBank - Tiên Phong',               TRUE),
  ('970403', 'STB',  'Sacombank - Sài Gòn Thương Tín',    TRUE)
ON CONFLICT DO NOTHING;

-- 9. 1 tài khoản Chủ cửa hàng duy nhất (VT-01)
-- CẢNH BÁO BẢO MẬT: Mật khẩu khởi tạo mặc định là '123456' (khớp 04_Mockup);
-- bắt buộc đổi mật khẩu ngay ở lần đăng nhập đầu tiên tại MH-00 / MH-13.
INSERT INTO users (username, display_name, password_hash, failed_attempts)
VALUES (
  'admin',
  'Chủ cửa hàng',
  public.crypt('123456', public.gen_salt('bf', 10)),
  0
)
ON CONFLICT (username) DO NOTHING;
