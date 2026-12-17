-- ============================================================================
-- kiot-lite (PostgreSQL 16)
-- Migration 001: Extensions & Vietnamese Unaccent Helpers
-- Tham chiếu: 03_SDD/SDD.md (Mục 2.2), AGENTS.md
-- ============================================================================

-- Tìm kiếm tiếng Việt không dấu và tìm kiếm gần đúng (trigram GIN)
CREATE EXTENSION IF NOT EXISTS unaccent;
CREATE EXTENSION IF NOT EXISTS pg_trgm;

-- Dùng cho băm mật khẩu BCrypt khi seed tài khoản Admin mặc định (VT-01)
CREATE EXTENSION IF NOT EXISTS pgcrypto;

-- Hàm IMMUTABLE bọc public.unaccent để dùng an toàn trong index/trigger.
-- Map bổ sung 'đ'/'Đ' -> 'd'/'D' nhằm đảm bảo ổn định trên mọi bản rules.
CREATE OR REPLACE FUNCTION public.immutable_unaccent(text)
RETURNS text
LANGUAGE sql
IMMUTABLE PARALLEL SAFE STRICT
AS $$
  SELECT replace(replace(public.unaccent('public.unaccent', $1), 'đ', 'd'), 'Đ', 'D');
$$;

-- Chuẩn hóa chuỗi tìm kiếm: gộp nhiều trường, bỏ dấu tiếng Việt, hạ chữ thường, gọn khoảng trắng.
CREATE OR REPLACE FUNCTION public.normalize_search_text(VARIADIC parts text[])
RETURNS text
LANGUAGE sql
IMMUTABLE PARALLEL SAFE
AS $$
  SELECT COALESCE(
    btrim(
      regexp_replace(
        public.immutable_unaccent(lower(array_to_string(parts, ' '))),
        '\s+',
        ' ',
        'g'
      )
    ),
    ''
  );
$$;
