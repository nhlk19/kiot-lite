# Checklist Bẫy Kỹ thuật `.NET 8 LTS` + Blazor Server + PostgreSQL 16 (`kiot-lite`)

> Nguồn đối chiếu: [SDD.md](../../../../03_SDD/SDD.md) (`SDD-QLCH-v1.1`) · [AGENTS.md](../../../../AGENTS.md) · [Deployment_Plan_Local.md](../../../../05_ProjectPlan/Deployment_Plan_Local.md).

---

## 1. Pin SDK `.NET 8` & SQL-First Migrations bằng `DbUp`

- Pin SDK trong `global.json` ở thư mục gốc repo (tránh máy cài song song `.NET 10` build nhầm toolchain):
  ```json
  {
    "sdk": {
      "version": "8.0.420",
      "rollForward": "latestFeature"
    }
  }
  ```
- **Cấm dùng `dotnet ef migrations add` / `db.Database.Migrate()`.** Bộ `db/migrations/001..004.sql` là nguồn chuẩn duy nhất.
- Khi chạy `DbUp` (`dbup-postgresql`), **bắt buộc gọi `.WithVariablesDisabled()`** vì `001_init_extensions.sql` và `003_indexes_triggers.sql` dùng dollar-quoting `$$` của PostgreSQL, đồng thời bật `.WithTransactionPerScript()` để từng file DDL chạy nguyên tử (và nhớ `COPY db/migrations ./db/migrations` trong `Dockerfile`):
  ```csharp
  var upgrader = DeployChanges.To
      .PostgresqlDatabase(connectionString)
      .WithScriptsFromFileSystem(migrationsPath)
      .WithTransactionPerScript()
      .WithVariablesDisabled()
      .LogToConsole()
      .Build();

  var result = upgrader.PerformUpgrade();
  if (!result.Successful)
      throw new InvalidOperationException("DbUp migration failed.", result.Error);
  ```

---

## 2. Tiền tệ (`decimal`), Làm tròn & Phân bổ Dồn Phần dư

- Cấm tuyệt đối `float` / `double` trong mọi entity, DTO, công thức giá, giá vốn, tồn kho và báo cáo.
- `Math.Round(x, 0)` mặc định của C# dùng `MidpointRounding.ToEven` (khác với `ROUND(x, 0)` của PostgreSQL là Half-Away-From-Zero). Luôn gọi helper tập trung:
  ```csharp
  public static class MoneyMath
  {
      public static decimal RoundVnd(decimal value) =>
          Math.Round(value, 0, MidpointRounding.AwayFromZero);

      public static decimal RoundUnitCost(decimal value) =>
          Math.Round(value, 2, MidpointRounding.AwayFromZero);

      public static decimal[] AllocateProportional(decimal totalAmount, IReadOnlyList<decimal> weights)
      {
          if (weights.Count == 0) return [];
          for (var i = 0; i < weights.Count; i++)
          {
              if (weights[i] < 0m)
                  throw new ArgumentOutOfRangeException(nameof(weights), "Weights must be non-negative.");
          }

          var result = new decimal[weights.Count];
          var totalWeight = weights.Sum();
          if (totalAmount == 0m || totalWeight <= 0m) return result;

          var lastPositiveIdx = -1;
          for (var i = weights.Count - 1; i >= 0; i--)
          {
              if (weights[i] > 0m) { lastPositiveIdx = i; break; }
          }
          if (lastPositiveIdx < 0) return result;

          decimal allocated = 0m;
          for (var i = 0; i < weights.Count; i++)
          {
              if (weights[i] <= 0m || i == lastPositiveIdx) continue;
              var share = RoundVnd(totalAmount * weights[i] / totalWeight);
              result[i] = share;
              allocated += share;
          }
          result[lastPositiveIdx] = totalAmount - allocated; // Dồn phần dư vào dòng hợp lệ cuối
          return result;
      }
  }
  ```

---

## 3. `IDbContextFactory<AppDbContext>`, Khóa dòng & `next_document_code`

- Đăng ký `builder.Services.AddDbContextFactory<AppDbContext>(opt => opt.UseNpgsql(connStr));`.
- **Cấm inject `AppDbContext` dạng `Scoped` trực tiếp vào Blazor component** (gây lỗi đồng thời `InvalidOperationException` khi circuit chạy nhiều callback song song). Mỗi thao tác/service call mở context ngắn hạn:
  ```csharp
  // Cần gói tzdata trong Docker Linux; trên Windows .NET 8 hỗ trợ sẵn IANA ID qua ICU
  private static readonly TimeZoneInfo VietnamTz =
      TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");

  await using var db = await dbFactory.CreateDbContextAsync(ct);
  await using var tx = await db.Database.BeginTransactionAsync(ct);

  // 1. Khóa sản phẩm theo thứ tự product_id ASC chống deadlock
  // LƯU Ý: Không nối thêm .Where()/.OrderBy()/.Include() sau FromSqlInterpolated(... FOR UPDATE)
  // vì EF Core sẽ bọc thành subquery làm hỏng cú pháp/hiệu lực khóa dòng trên PostgreSQL.
  var sortedProductIds = itemProductIds.Distinct().OrderBy(id => id).ToArray();
  var products = await db.Products
      .FromSqlInterpolated(
          $"SELECT * FROM products WHERE id = ANY({sortedProductIds}) ORDER BY id ASC FOR UPDATE")
      .ToDictionaryAsync(p => p.Id, ct);

  // 2. Sinh mã chứng từ nguyên tử theo ngày Việt Nam
  var vnToday = DateOnly.FromDateTime(
      TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, VietnamTz).DateTime);
  const string docType = "DH";
  var docCode = await db.Database
      .SqlQuery<string>($@"SELECT public.next_document_code({docType}, {vnToday}) AS ""Value""")
      .SingleAsync(ct);

  await db.SaveChangesAsync(ct);
  await tx.CommitAsync(ct);
  ```

---

## 4. Ánh xạ Kiểu PostgreSQL & Tìm kiếm Không dấu (`GIN trgm`)

| Cột PostgreSQL | Kiểu C# / EF Core 8 | Lưu ý quan trọng |
| :--- | :--- | :--- |
| `BIGINT` PK/FK | `long` | Riêng `store_settings.id` là `SMALLINT` → `short` |
| `NUMERIC(18,0)` / `(18,2)` / `(5,2)` / `(18,4)` | `decimal` | Cấu hình `HasPrecision(p, s)` khớp `002_core_tables.sql` |
| `DATE` (`due_date`) | `DateOnly?` | Không dùng `DateTime` cho cột `DATE` |
| `TIMESTAMPTZ` | `DateTimeOffset` | Luôn lưu UTC (`DateTimeOffset.UtcNow`), hiển thị theo `Asia/Ho_Chi_Minh` |

- **Tận dụng `GIN(search_text gin_trgm_ops)`:** Không lọc bằng `immutable_unaccent(name)` trực tiếp ở `WHERE` (bỏ qua index). Chuẩn hóa từ khóa bằng hàm `IMMUTABLE` `public.normalize_search_text(...)` trong **cùng 1 truy vấn** (có escape ký tự wildcard `%`, `_`, `!` và chặn chuỗi rỗng) rồi đối chiếu `LIKE ... ESCAPE '!'` trên `search_text`; riêng tìm kiếm sản phẩm (`MH-02`/`MH-05`) bổ sung nhánh kiểm tra `product_uoms.barcode` vì `products.search_text` chỉ gộp `(sku, name, storage_location)` theo `003_indexes_triggers.sql`:
  ```csharp
  var trimmed = rawQuery?.Trim();
  if (string.IsNullOrEmpty(trimmed)) return [];

  var escaped = trimmed
      .Replace("!", "!!")
      .Replace("%", "!%")
      .Replace("_", "!_");

  var matched = await db.Products
      .FromSqlInterpolated($"""
          SELECT p.*
          FROM products p
          WHERE p.is_active = TRUE
            AND (
              p.search_text LIKE '%' || public.normalize_search_text({escaped}) || '%' ESCAPE '!'
              OR EXISTS (
                SELECT 1 FROM product_uoms u
                WHERE u.product_id = p.id AND u.barcode = {trimmed}
              )
            )
          ORDER BY p.name ASC
          LIMIT 30
          """)
      .AsNoTracking()
      .ToListAsync(ct);
  ```

---

## 5. Static SSR Cookie Auth, DataProtection, ForwardedHeaders & BCrypt

- `MH-00` Login/Logout **bắt buộc chạy Static SSR** (`POST /auth/login`, `POST /auth/logout`) vì `HttpContext.SignInAsync` cần ghi HTTP header `Set-Cookie` (không chạy được trong SignalR WebSocket circuit).
- Bền vững khóa Cookie qua restart container & hỗ trợ Reverse Proxy (đọc path từ cấu hình để dev cục bộ trên Windows không lỗi quyền ghi vào `C:\app\keys`, và trên Docker đảm bảo user non-root `app` UID `1654` có quyền ghi `/app/keys`):
  ```csharp
  var keysPath = builder.Configuration["DataProtection:KeysPath"] ?? "/app/keys";
  Directory.CreateDirectory(keysPath);

  builder.Services.AddDataProtection()
      .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
      .SetApplicationName("kiot-lite");

  builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
      .AddCookie(options =>
      {
          options.LoginPath = "/login";
          options.Cookie.HttpOnly = true;
          options.Cookie.SameSite = SameSiteMode.Lax;
          // Hỗ trợ cả Option A (http://127.0.0.1) lẫn Option C (Tailscale HTTPS qua UseForwardedHeaders)
          options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
          options.ExpireTimeSpan = TimeSpan.FromDays(30);
          options.SlidingExpiration = true;
      });

  builder.Services.Configure<ForwardedHeadersOptions>(options =>
  {
      options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
      options.KnownNetworks.Clear();
      options.KnownProxies.Clear();
  });
  ```
  Gọi `app.UseForwardedHeaders();` **trước** `UseAuthentication()`, `UseAuthorization()` và `UseAntiforgery()`. Trên form Static SSR `MH-00` (`POST /auth/login`, `POST /auth/logout`), gắn `<AntiforgeryToken />` để khớp middleware `UseAntiforgery()` mặc định của `.NET 8` Blazor Web App.
- Bật `Microsoft.AspNetCore.RateLimiting` cho `POST /auth/login` song song với cột `failed_attempts` / `locked_until` trong bảng `users`.
- **Tương thích `pgcrypto`:** Seed admin trong `004_seed_defaults.sql` tạo hash `$2a$10$...` bằng `public.crypt('123456', public.gen_salt('bf', 10))`. Tầng C# bắt buộc dùng:
  - `BCrypt.Net.BCrypt.Verify(plainPassword, user.PasswordHash)`
  - `BCrypt.Net.BCrypt.HashPassword(newPassword, workFactor: 10)`
  - **Cấm** dùng `EnhancedVerify` / `EnhancedHashPassword` (pre-hash SHA-384 sẽ làm hỏng xác thực hash seed).

---

## 6. Blazor Server `.NET 8` trên Mobile/Zalo & Tái sử dụng `04_Mockup`

- `.NET 8` chưa có `[PersistentState]` cho circuit → cấu hình giữ circuit qua API Blazor Web App `.NET 8` (`AddRazorComponents().AddInteractiveServerComponents(...)`, **không** dùng `AddServerSideBlazor()` cũ) để chuyển sang Zalo trên 4G không mất giỏ hàng:
  ```csharp
  builder.Services.AddRazorComponents()
      .AddInteractiveServerComponents(options =>
      {
          options.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(10);
          options.DisconnectedCircuitMaxRetained = 20;
      });
  ```
- Tùy biến `#components-reconnect-modal` tiếng Việt và tự lưu nháp đơn POS (`MH-05`) / phiếu kiểm kho (`MH-04`) vào bản ghi `DRAFT` trong DB (hoặc `sessionStorage` qua `wwwroot/js/kiot-interop.js`).
- Sao chép/kế thừa thẳng `04_Mockup/_shared/styles.css` thành `wwwroot/css/kiot.css`; chuyển biểu đồ SVG từ `04_Mockup/_shared/charts.js` sang Razor component; `kiot-interop.js` chỉ làm các tác vụ trình duyệt tối thiểu (`window.print()`, `@page`, phím tắt `/` & `Escape`, `sessionStorage`).
- **FluentValidation:** Đăng ký `IValidator<T>` và gọi `await validator.ValidateAsync(request, ct)` tường minh trong Service/Handler (không dùng auto-validation cũ).

---

## 7. Media (`ImageSharp` + `Minio`), PDF (`QuestPDF` + `QRCoder`), Excel/CSV (`ClosedXML`) & Docker

- **`SixLabors.ImageSharp` (v3+) + `Minio`:**
  - Giới hạn `<= 5 MB` (`IBrowserFile.OpenReadStream(maxAllowedSize: 5 * 1024 * 1024)`), copy sang seekable `MemoryStream` rồi tua `ms.Position = 0`.
  - Xác thực định dạng thực bằng magic bytes qua `var format = await Image.DetectFormatAsync(ms, ct);` (chỉ cho phép `format?.DefaultMimeType` thuộc `image/jpeg`, `image/png`, `image/webp`), tùy chọn gọi `ms.Position = 0; var info = await Image.IdentifyAsync(ms, ct);` để chặn ảnh kích thước pixel quá lớn, rồi **bắt buộc tua lại `ms.Position = 0`** trước khi `await Image.LoadAsync(ms, ct)`.
  - Xóa EXIF: `image.Metadata.ExifProfile = null;`.
  - Xuất bản chính WebP `<= 1200px` (`Quality = 82`) và thumbnail cover `300x300` (`Quality = 78`), upload vào private bucket `kiot-lite-images`.
  - Endpoint `GET /api/files/{**key}`: gắn `.RequireAuthorization()`, từ chối key chứa `..`, `\` hoặc tiền tố không hợp lệ, trả `Cache-Control: private, max-age=86400`.
- **`QuestPDF` + `QRCoder`:**
  - Khởi tạo 1 lần lúc startup: `QuestPDF.Settings.License = LicenseType.Community;` và đăng ký font tiếng Việt `.ttf` (`Roboto`/`Inter`) qua `FontManager.RegisterFont(stream)`.
  - Mã VietQR NAPAS EMVCo sinh bằng `QRCoder` (PNG/SVG nhúng trực tiếp vào PDF & giao diện in).
- **`ClosedXML` + CSV:**
  - Khởi tạo 1 lần lúc startup để `AdjustToContents()` không lỗi thiếu font Windows trên Docker Linux:
    ```csharp
    ClosedXML.Excel.LoadOptions.DefaultGraphicEngine =
        new ClosedXML.Graphics.DefaultGraphicEngine("DejaVu Sans");
    ```
  - Định dạng cột tiền tệ `#,##0`, cố định dòng tiêu đề `ws.SheetView.FreezeRows(1)`, dòng tổng dùng công thức `SUM(...)`.
  - Xuất `.csv` bắt buộc dùng `new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)` (UTF-8 BOM `\uFEFF`).
- **Docker Base Image (Bắt buộc Debian/Ubuntu `glibc`, cấm `-alpine`):**
  ```dockerfile
  FROM mcr.microsoft.com/dotnet/aspnet:8.0
  # Debian 12 (Bookworm) không có sẵn postgresql-client-16 trong apt mặc định -> thêm PGDG apt repo
  # (Hoặc dùng tag Ubuntu 24.04 mcr.microsoft.com/dotnet/aspnet:8.0-noble có sẵn postgresql-client-16).
  RUN apt-get update \
      && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends ca-certificates curl gnupg tzdata fontconfig fonts-dejavu-core \
      && install -d /usr/share/keyrings \
      && curl -fsSL https://www.postgresql.org/media/keys/ACCC4CF8.asc | gpg --dearmor -o /usr/share/keyrings/postgresql-keyring.gpg \
      && echo "deb [signed-by=/usr/share/keyrings/postgresql-keyring.gpg] https://apt.postgresql.org/pub/repos/apt bookworm-pgdg main" > /etc/apt/sources.list.d/pgdg.list \
      && apt-get update \
      && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends postgresql-client-16 \
      && rm -rf /var/lib/apt/lists/*
  WORKDIR /app
  RUN mkdir -p /app/keys && chown -R $APP_UID:$APP_UID /app/keys
  # COPY --from=build /app/publish .
  # COPY db/migrations ./db/migrations
  ENV ASPNETCORE_HTTP_PORTS=8080
  ENV TZ=Asia/Ho_Chi_Minh
  USER $APP_UID
  ```
- **Backup & Restore (`BackupService`):** Gọi `pg_dump -Fc` (định dạng custom bắt buộc để `pg_restore` đọc được; **không** dùng plain SQL mặc định) và `pg_restore --clean --if-exists --no-owner --no-privileges` bằng `ProcessStartInfo.ArgumentList` (không nối chuỗi shell; truyền `PGPASSWORD` qua `Environment` của tiến trình con), đồng bộ ảnh qua `Minio` SDK, nén/giải nén `.tar.gz` bằng `System.Formats.Tar` (`TarWriter`/`TarReader`) + `GZipStream` kèm kiểm tra chống Tar-Slip (`Path.GetFullPath` phải nằm trong thư mục đích, từ chối `..` và đường dẫn tuyệt đối).
