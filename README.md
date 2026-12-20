# kiot-lite

Hệ thống quản lý bán hàng **sỉ & lẻ (Single-User)**, đa đơn vị tính (`Multi-UOM`), giá vốn bình quân gia quyền (`Moving Average`), công nợ 2 chiều (`A/R`, `A/P`) và sổ quỹ đa ví bằng **100% C# (`.NET 8 LTS` Blazor Web App)** + **PostgreSQL 16** + **MinIO**.

- **Trạng thái hiện tại:** Đã hoàn thiện `01_BRD` → `02_FSD` → `03_SDD` (`v1.2`) → `04_Mockup` → `DB (35 bảng, 6 migrations)` → **`Code (Phase 0–5, đủ 14 màn hình MH-00..13 + Thông báo + Hướng dẫn tích hợp)`** (`142/142` tests passing) → Đã dựng sẵn gói **`Deploy`** (`Dockerfile`, `docker-compose.yml`, `deploy/`, chờ smoke-test thực tế trên Docker Desktop + Tailscale máy đích).
- **Tech Stack:**
  - Web App: `.NET 8 LTS` (pin `8.0.420` tại [global.json](global.json)), ASP.NET Core Blazor Web App (`InteractiveServer` + Static SSR Cookie Auth), CSS thuần từ `04_Mockup`, `EF Core 8 (Npgsql)` qua `IDbContextFactory<AppDbContext>`, Raw SQL (`SELECT ... FOR UPDATE`), `DbUp` SQL-first migrations, `FluentValidation`, `QuestPDF` + `QRCoder` (PDF Zalo + VietQR), `ClosedXML` (`.xlsx`) & `SkiaSharp` (MIT, WebP + thumb + logo).
  - Database & Storage: **PostgreSQL 16** (`unaccent`, `pg_trgm`, `pgcrypto`, `NUMERIC`/`decimal`) + **MinIO** (Private bucket `kiot-lite-images`).

---

## 1. Khởi chạy Môi trường Phát triển Cục bộ

### Yêu cầu
- [.NET 8 SDK](global.json) (`8.0.420`, `rollForward: latestFeature`)
- Docker Desktop (hoặc Docker Engine)

### Các bước chạy nhanh
1. **Bật PostgreSQL 16 & MinIO cục bộ (chỉ dùng cho dev):**
   ```powershell
   docker compose -f docker-compose.dev.yml up -d
   ```
   *(Postgres chạy trên `127.0.0.1:5433`, MinIO S3 API `localhost:9000`, MinIO Console `localhost:9001`.)*

2. **Chạy ứng dụng:**
   - **Cách A — Dữ liệu sạch Go-live (`DECISION-09`: tồn `0`, nợ `0`, ví `0đ`):**
     ```powershell
     dotnet run --project src/KiotLite.Web
     ```
   - **Cách B — Nạp kèm dữ liệu mẫu thực tế (`Development` only, 40+ ngày lịch sử khớp `Huong_Dan_Su_Dung_Va_Test.md`):**
     ```powershell
     dotnet run --project src/KiotLite.Web -- --seed-demo
     ```
     *(Hoặc chỉ nạp DB rồi thoát: `--seed-demo-only`; trong Visual Studio có thể chọn profile **`KiotLite.Web (Seed Demo)`** tại [launchSettings.json](src/KiotLite.Web/Properties/launchSettings.json).)*

3. **Đăng nhập mặc định:** `admin` / `123456` (khuyến nghị đổi ngay sau khi đăng nhập tại `/settings?tab=admin`).

---

## 2. Lệnh Build, Kiểm thử & Kiểm tra Quy chuẩn

```powershell
# Build Release toàn solution
dotnet build KiotLite.sln --configuration Release --no-restore -p:UseSharedCompilation=false -m:1

# Chạy toàn bộ Unit & PostgreSQL Integration Tests (142 tests via Testcontainers / local PG)
dotnet test KiotLite.sln --configuration Release --no-build -m:1

# Kiểm tra quy tắc SQL migration PostgreSQL
powershell -ExecutionPolicy Bypass -File .agents\skills\kiot-db-migration\scripts\validate-sql-rules.ps1 -TargetPath db\migrations
```

---

## 3. Cấu trúc Kho mã & Tài liệu Nguồn (Source of Truth)

| Thành phần | Đường dẫn | Vai trò |
| :--- | :--- | :--- |
| **Quy chuẩn dự án** | [AGENTS.md](AGENTS.md) | Quy trình làm việc, 10 quyết định nghiệp vụ & tiến độ tổng thể |
| **Tài liệu nghiệp vụ** | [01_BRD/BRD.md](01_BRD/BRD.md) · [02_FSD/FSD.md](02_FSD/FSD.md) | Yêu cầu nghiệp vụ (`v1.2 Final`) & đặc tả công thức/14 màn hình (`v1.0`) |
| **Thiết kế hệ thống** | [03_SDD/SDD.md](03_SDD/SDD.md) | Kiến trúc `.NET 8`, 35 bảng PostgreSQL, 15 Domain Services & Endpoints (`v1.2`) |
| **Mockup & Kịch bản test** | [04_Mockup/Huong_Dan_Su_Dung_Va_Test.md](04_Mockup/Huong_Dan_Su_Dung_Va_Test.md) | Bản đối chiếu giao diện tĩnh `1:1` và 10 kịch bản kiểm thử nghiệp vụ |
| **Kế hoạch triển khai** | [05_ProjectPlan/Deployment_Plan_Local.md](05_ProjectPlan/Deployment_Plan_Local.md) | Kiến trúc Docker Production + Reverse Proxy + Tailscale VPN (bước `Deploy`) |
| **SQL Migrations** | [db/migrations/](db/migrations/) | Bộ 6 script SQL-first (`001_init_extensions.sql` .. `006_perf_indexes.sql`) |
| **Gói Triển khai (`Deploy`)** | [Dockerfile](Dockerfile) · [docker-compose.yml](docker-compose.yml) · [deploy/](deploy/) | Production Docker (`postgres:16`, `minio`, `app`, `caddy`), Tailscale HTTPS & Auto-Backup 23:00 |
| **Ứng dụng Web (.NET 8)** | [src/KiotLite.Web/](src/KiotLite.Web/) | Blazor Web App (`MH-00..13`), Services, Validators, Endpoints & `DevDemoSeeder` |
| **Kiểm thử tự động** | [tests/KiotLite.Tests/](tests/KiotLite.Tests/) | xUnit Unit Tests + Testcontainers PostgreSQL 16 Integration Tests |
