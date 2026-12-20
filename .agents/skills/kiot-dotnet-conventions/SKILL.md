---
name: kiot-dotnet-conventions
description: >-
  Enforce .NET 8 LTS Blazor Web App, EF Core 8 (Npgsql), Raw SQL, DbUp, MinIO,
  QuestPDF, and ClosedXML engineering conventions for the kiot-lite repository.
  Use whenever scaffolding, writing, refactoring, or reviewing C# backend/UI
  code, Dockerfiles, or integration tests in this project.
---

# `kiot-dotnet-conventions`

Bộ quy trình và ràng buộc kỹ thuật bắt buộc khi phát triển mã nguồn **100% C# (`.NET 8 LTS`)** cho dự án **kiot-lite**, đồng bộ với [SDD.md](../../../03_SDD/SDD.md) và [AGENTS.md](../../../AGENTS.md).

## Khi nào áp dụng
- Khởi tạo solution/project `.NET 8` (`global.json`, `.csproj`, `Program.cs`, `Dockerfile`).
- Viết hoặc review Domain Services, `AppDbContext`, Raw SQL transaction (`SELECT ... FOR UPDATE`), Blazor components (`MH-00..13`), xử lý ảnh MinIO, PDF Zalo, Excel/CSV và Backup/Restore.
- Kiểm tra chất lượng trước khi kết thúc tác vụ code C#.

## Quy trình bắt buộc

1. **Đối chiếu bảng bẫy kỹ thuật trước khi viết code:**
   - Đọc [dotnet8-pg-checklist.md](./references/dotnet8-pg-checklist.md) để áp dụng đúng cấu hình `IDbContextFactory`, `DbUp`, `BCrypt`, `Npgsql`, `Blazor Server` mobile resilience và Docker Linux fonts.

2. **Áp dụng 8 bất biến kỹ thuật (không được vi phạm):**
   - **Tiền tệ & Làm tròn:** Luôn dùng `decimal` (cấm `float`/`double`). Mọi phép làm tròn VNĐ gọi helper tập trung dùng `MidpointRounding.AwayFromZero` (không dùng mặc định `ToEven` của C#); phân bổ CK/ship dồn phần dư vào dòng hợp lệ cuối.
   - **Vòng đời `DbContext` trong Blazor Server:** Luôn đăng ký và dùng `IDbContextFactory<AppDbContext>` (`await using var db = await dbFactory.CreateDbContextAsync(ct)`). Cấm inject `AppDbContext` dạng `Scoped` trực tiếp vào component dùng song song.
   - **SQL-First & Khóa dòng:** `db/migrations/001..006.sql` là nguồn schema duy nhất — chạy qua `DbUp` với `.WithTransactionPerScript()` và `.WithVariablesDisabled()` (vì SQL dùng `$$`), cấm `ef migrations`. Khóa `products` theo thứ tự `product_id ASC` (`SELECT ... FOR UPDATE`) trong `BeginTransactionAsync`.
   - **Kiểu dữ liệu PostgreSQL:** PK dùng `long` (riêng `store_settings.id` dùng `short`); cột `DATE` dùng `DateOnly`; cột `TIMESTAMPTZ` dùng `DateTimeOffset` và truyền ngày Việt Nam (`Asia/Ho_Chi_Minh`) tường minh vào `public.next_document_code(p_doc_type, p_doc_date)`.
   - **Auth & BCrypt:** `MH-00` Login/Logout dùng Static SSR Cookie Auth (lưu DataProtection key ra `/app/keys`, bật `UseForwardedHeaders()`). Dùng `BCrypt.Net.BCrypt.Verify` / `HashPassword(pwd, workFactor: 10)` — cấm `EnhancedVerify`/`EnhancedHashPassword` để tương thích hash `$2a$10$` từ `pgcrypto`.
   - **Blazor `.NET 8` trên Mobile/Zalo:** Cấu hình `CircuitOptions.DisconnectedCircuitRetentionPeriod` (5–10 phút), tùy biến UI reconnect tiếng Việt và tự lưu nháp đơn POS (`MH-05`) / kiểm kho (`MH-04`) vào `DRAFT` DB hoặc `sessionStorage`.
   - **Media, PDF, Excel trên Docker Linux:** Base image bắt buộc Debian `mcr.microsoft.com/dotnet/aspnet:8.0-bookworm-slim` (build stage `sdk:8.0-bookworm`, cấm `-alpine`), cài `tzdata`, `fontconfig`, `fonts-dejavu-core`, và `postgresql-client-16` (qua PGDG apt repo `bookworm-pgdg`). Dùng **`SkiaSharp` (MIT) + `SkiaSharp.NativeAssets.Linux.NoDependencies`** cho nén ảnh WebP & logo (tránh split-license `ImageSharp 3.2+`). Khởi tạo `QuestPDF.Settings.License = LicenseType.Community`, nhúng font `Roboto`/`Inter` `.ttf` cho `QuestPDF`, và cấu hình `ClosedXML` dùng `DefaultGraphicEngine("DejaVu Sans")`.
   - **Tái sử dụng `04_Mockup`:** Kế thừa trực tiếp `04_Mockup/_shared/styles.css` vào `wwwroot/css/kiot.css` (không thêm build pipeline JS/CSS bên ngoài); chỉ dùng JS Interop tối thiểu cho `window.print()`, `@page`, phím tắt `/` & `Escape`.

3. **Kiểm tra tự động trước khi báo xong (Verification Gate):**
   - Chạy `dotnet build --no-restore` (hoặc `dotnet build`) và `dotnet test` phải đạt exit code `0`.
   - Quét mã nguồn C# mới/sửa đảm bảo không sót `Console.WriteLine`, `Debugger.Break`, kiểu `float`/`double` trong nghiệp vụ tài chính/tồn kho, và không có `Math.Round(...)` thiếu `MidpointRounding.AwayFromZero`.
