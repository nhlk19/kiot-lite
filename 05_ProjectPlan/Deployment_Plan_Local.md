# KẾ HOẠCH TRIỂN KHAI LOCAL & RIÊNG TƯ (`kiot-lite`)

| Thông tin | Chi tiết |
| :--- | :--- |
| **Mục đích** | Hướng dẫn kiến trúc mạng, đóng gói Docker và quy trình 6 bước triển khai `kiot-lite` chạy hoàn toàn **local & ẩn danh riêng tư** tại máy của Chủ cửa hàng |
| **Hạ tầng cố định** | `Reverse Proxy (Caddy/Nginx)` + `Web App (.NET 8 Blazor)` + `PostgreSQL 16 (unaccent, pg_trgm, pgcrypto)` + `MinIO (Private Bucket)` trong **Docker Compose** |
| **Tài liệu liên quan** | [BRD.md](../01_BRD/BRD.md) · [SDD.md](../03_SDD/SDD.md) · [AGENTS.md](../AGENTS.md) |
| **Giai đoạn sử dụng** | Đầu vào trực tiếp cho `03_SDD` (Kiến trúc hệ thống) và bước đóng gói `Code` |

---

## 1. So sánh 3 Mô hình Chạy Local & Ẩn danh ("Không ai biết")

| Tiêu chí | Option A: 1 Máy duy nhất (`127.0.0.1`) | Option B: Wi-Fi nội bộ tiệm (LAN Only) | Option C (Khuyên dùng): Local + VPN riêng (Tailscale) |
| :--- | :--- | :--- | :--- |
| **Phạm vi truy cập** | Chỉ 1 máy tính cài Docker (`http://localhost`) | Máy tính & điện thoại bắt cùng Wi-Fi cửa hàng | Chỉ đúng 2–3 thiết bị (PC tiệm + ĐT bạn bạn + ĐT mẹ) đăng nhập cùng Tailnet riêng |
| **Dùng điện thoại tại tiệm** | Không | Có (cần cấp HTTPS nội bộ cho camera) | Có (HTTPS tự động chuẩn) |
| **Dùng điện thoại ngoài 4G** | Không | Không | **Có** (đi giao hàng vẫn lên đơn/tải PDF gửi Zalo được) |
| **Mức độ ẩn danh** | Tuyệt đối | Cao (nhưng người bắt chung Wi-Fi tiệm có thể quét thấy IP LAN nếu không lọc Firewall) | **Tuyệt đối** (`0` port mở ra Internet và `0` port lộ ra Wi-Fi tiệm) |

> **Khuyến nghị mặc định cho dự án:** Chọn **Option C (Local + Tailscale VPN)** vì giải quyết trọn vẹn yêu cầu *"chạy local không ai biết"* lẫn nhu cầu thực tế ở `DECISION-10` (*"bấm trên máy tính và điện thoại, tải PDF gửi Zalo, in giấy A4/A5"*).

---

## 2. Kiến trúc Mạng & Cô lập Dịch vụ

```mermaid
flowchart TB
    subgraph DEVICES["Thiết bị Chủ cửa hàng"]
        PC["Máy tính tại quầy"]
        PHONE["Điện thoại (Wi-Fi / 4G)"]
    end

    subgraph HOST["Máy chạy Local tại cửa hàng / nhà (0 Open Internet Ports)"]
        TS["Tailscale VPN (Chỉ thiết bị được cấp quyền)"]
        PROXY["Caddy / Nginx Reverse Proxy (Bind 127.0.0.1 + WebSocket)"]
        subgraph DOCKER_NET["Docker Internal Network (Không expose DB/MinIO)"]
            APP["kiot-lite App (.NET 8 Blazor Web App)"]
            PG[("PostgreSQL 16 + unaccent + pg_trgm + pgcrypto")]
            MINIO[("MinIO - Private Bucket")]
        end
        VOL[("Persistent Data + Daily Backup")]
    end

    PC -->|"127.0.0.1 / Tailscale HTTPS"| PROXY
    PHONE -->|"Tailscale HTTPS"| TS --> PROXY
    PROXY --> APP
    APP --> PG
    APP -->|"MinIO .NET SDK (Mạng nội bộ)"| MINIO
    PG -.-> VOL
    MINIO -.-> VOL
```

### Quy tắc Bảo mật Bắt buộc
1. **Zero Port Forwarding:** Không mở cổng trên Modem/Router nhà mạng, không trỏ tên miền công cộng về IP tiệm.
2. **Cô lập PostgreSQL & MinIO:** Trong `docker-compose.yml`, container `postgres` (`5432`) và `minio` (`9000`/`9001`) **tuyệt đối không khai báo `ports:` ra ngoài host** — chỉ giao tiếp bên trong mạng Docker nội bộ.
3. **Bảo vệ Ảnh sản phẩm:** MinIO bucket đặt quyền `Private` (cấm public URL). Ảnh được ứng dụng phục vụ qua endpoint nội bộ (`/api/files/{**key}`) có kiểm tra Cookie session đăng nhập `MH-00`.
4. **Mật khẩu, Bí mật & Khóa Cookie cục bộ:** File `.env` chỉ tạo trên máy tiệm (không commit lên Git), dùng chuỗi ngẫu nhiên ≥ 24 ký tự cho `POSTGRES_PASSWORD`, `MINIO_ROOT_PASSWORD` và đặt `TZ=Asia/Ho_Chi_Minh`. Khóa mã hóa Cookie ASP.NET Core (DataProtection) lưu bền vững ra volume `./data/dataprotection:/app/keys` (không commit lên Git; đảm bảo quyền ghi cho user non-root `app` UID `1654` của `.NET 8` hoặc dùng Docker named volume) để phiên đăng nhập 30 ngày không bị rớt khi khởi động lại container.

---

## 3. Khung `docker-compose.yml` chuẩn bị cho `03_SDD`

*(Khung kiến trúc dịch vụ mẫu để chi tiết hóa tại giai đoạn `03_SDD` & `Code`)*

- **`proxy` (Caddy/Nginx):** Điểm vào duy nhất, chỉ listen `127.0.0.1:8080` (hoặc IP Tailscale/LAN được phép). Bắt buộc chuyển tiếp header (`X-Forwarded-For`, `X-Forwarded-Proto`) và cấu hình WebSocket (`Upgrade`, `Connection`) cho Blazor SignalR `/_blazor` nếu dùng Nginx *(Caddy tự động hỗ trợ)*.
- **`app` (ASP.NET Core `.NET 8 LTS` Blazor Web App):** Dùng base image Debian **`mcr.microsoft.com/dotnet/aspnet:8.0-bookworm-slim`** (build stage **`mcr.microsoft.com/dotnet/sdk:8.0-bookworm`**, *không dùng Alpine*), chạy ở `ASPNETCORE_HTTP_PORTS=8080`, `TZ=Asia/Ho_Chi_Minh`, gắn volume named `kiot_keys:/app/keys` & `kiot_backups:/app/backups`; cài sẵn `tzdata`, `fontconfig`, `fonts-dejavu-core` (cho `QuestPDF`/`ClosedXML`) và `postgresql-client-16` *(qua PGDG apt repo `bookworm-pgdg`)* cho `pg_dump -Fc`/`pg_restore`. Bật `UseForwardedHeaders()`, tự chạy `DbUp` (`db/migrations/*.sql`) khi khởi động, phục vụ giao diện Responsive Desktop/Mobile, xử lý Transaction (`SELECT ... FOR UPDATE`), nén ảnh **`SkiaSharp` (MIT)** lên MinIO và xuất PDF/Excel.
- **`postgres` (PostgreSQL 16):** Lưu vào volume `kiot_pgdata`; bộ migration `DbUp` tự bật các extension `unaccent`, `pg_trgm`, `pgcrypto` khi khởi tạo DB lần đầu.
- **`minio` (MinIO):** Pin tag `minio/minio:RELEASE.2025-04-22T22-12-26Z`, lưu vào volume `kiot_miniodata`, có `healthcheck` (`mc ready local`); ứng dụng tự khởi tạo private bucket `kiot-lite-images` khi cần.
- Tất cả container đặt **`restart: unless-stopped`** và có `healthcheck` đầy đủ.

---

## 4. Quy trình 6 Bước Triển khai (Deploy) lên Máy Bạn của Bạn

### Bước 1 — Chuẩn bị máy chạy Local (Host)
- **Nếu dùng máy tính Windows tại quầy:**
  - Bật **WSL2** và cài **Docker Desktop for Windows**.
  - Trong Docker Desktop Settings: bật *Start Docker Desktop when you sign in to your computer*.
  - Trong Windows Power Settings: tắt chế độ tự động Sleep khi cắm điện (nếu cần dùng điện thoại truy cập từ xa).
- **Nếu dùng Mini PC / máy riêng chạy Linux (Khuyên dùng cho ổn định 24/7):**
  - Cài Ubuntu Server LTS + Docker Engine + Docker Compose plugin (`systemctl enable docker`).

### Bước 2 — Chép bộ cài & Tạo file `.env` riêng
- Clone repo hoặc chép gói cài đặt (hỗ trợ cả chép file Docker image `.tar` qua USB nếu máy tiệm không muốn cài môi trường build).
- Copy `.env.example` thành `.env`, sinh mật khẩu ngẫu nhiên riêng cho `POSTGRES_PASSWORD`, `MINIO_ROOT_PASSWORD`, đặt `TZ=Asia/Ho_Chi_Minh` và chuẩn bị volume `./data/dataprotection` (gắn vào `/app/keys` để lưu khóa DataProtection Cookie của ASP.NET Core).

### Bước 3 — Khởi chạy cụm Docker & Khởi tạo dữ liệu gốc
- Chạy `docker compose up -d`.
- Xác nhận toàn bộ container ở trạng thái `healthy`:
  - PostgreSQL đã bật `unaccent`, `pg_trgm`, `pgcrypto` và `DbUp` đã chạy xong bộ `db/migrations/*.sql`.
  - MinIO đã tạo xong bucket private.
  - Seed sẵn 1 tài khoản Chủ cửa hàng (`VT-01`), 4 nhóm khách hàng và 2 ví Sổ quỹ mặc định (`CASH`, `BUSINESS_BANK`).
- Đăng nhập lần đầu (`MH-00`) và **đổi mật khẩu mặc định ngay lập tức**.

### Bước 4 — Thiết lập truy cập riêng tư cho Máy tính & Điện thoại
- **Với Option C (Tailscale — Khuyên dùng):**
  1. Cài **Tailscale** trên máy host + điện thoại bạn của bạn + điện thoại mẹ bạn bạn (đăng nhập cùng 1 tài khoản Tailnet riêng, bật khoá thiết bị/không share ra ngoài).
  2. Bật **MagicDNS** và **HTTPS Certificates** trong Tailscale Admin → **DNS**, sau đó chạy lệnh trên máy host: `tailscale serve --bg http://127.0.0.1:8080`.
  3. Trên trình duyệt máy tính & điện thoại: mở đúng link nội bộ Tailscale (có sẵn HTTPS ổ khóa xanh), bấm **Add to Home Screen / Install as App** để tạo biểu tượng mở 1 chạm như app cài sẵn.
- **Với Option A (Chỉ 1 PC):** Mở `http://127.0.0.1:8080` trên Chrome/Edge và dùng *Install as App* đưa shortcut ra Desktop.
- **Với Option B (Wi-Fi tiệm):** Gán IP tĩnh LAN cho máy host, cấu hình Caddy HTTPS nội bộ và bật Firewall chỉ mở port cho IP/MAC thiết bị của chủ shop.

### Bước 5 — Thiết lập Sao lưu Tự động (Sống còn cho Dữ liệu Tiệm)
Windows Task Scheduler **`KiotLite_AutoBackup_2300`** chạy tự động mỗi ngày lúc **23:00** qua [SaoLuu_TuDong.ps1](../deploy/windows/SaoLuu_TuDong.ps1):
1. Gọi `docker compose exec -T app dotnet KiotLite.Web.dll --run-backup` (bỏ qua `DbUp` migration và dùng khóa liên tiến trình `.backup.lock`).
2. Đóng gói đồng bộ PostgreSQL (`database.dump` via `pg_dump -Fc`), ảnh MinIO (`minio/`), và `manifest.json` thành **1 tệp duy nhất** `kiot-backup-YYYYMMDD_HHMMSS.tar.gz`.
3. Lưu cục bộ tại `C:\KiotLite_Backups` (tự dọn sau 30 ngày) và **tự động chép sang Google Drive for Desktop** (`BACKUP_GDRIVE_DIR`) để phòng hư ổ cứng.

### Bước 6 — Đóng gói thao tác 1-Click & Hướng dẫn Bàn giao
Bộ script thực tế trong `deploy/windows/` (xem hướng dẫn chi tiết tại [Huong_Dan_Ban_Giao.md](../deploy/Huong_Dan_Ban_Giao.md)):
- [CaiDat_LanDau.bat](../deploy/windows/CaiDat_LanDau.bat) / `CaiDat_LanDau.ps1`: sinh `.env` ngẫu nhiên, dựng 4 container, tạo shortcut Desktop (`Mo_Kiot.ps1`), đăng ký lịch sao lưu `23:00` và cấu hình `tailscale serve`.
- [SaoLuu_Ngay.bat](../deploy/windows/SaoLuu_Ngay.bat): chạy sao lưu thủ công (truyền cờ `-FailIfNotRunning` để báo lỗi rõ nếu Docker/app đang tắt).
- [Mo_Kiot.ps1](../deploy/windows/Mo_Kiot.ps1): kiểm tra trạng thái Docker/`/health` rồi mở trình duyệt vào app.

---

## 5. Checklist Kiểm thử Nghiệm thu Triển khai (Verification Checklist)

- [ ] **Kiểm tra cô lập mạng:** Từ máy tính/điện thoại khác (ngoài Tailscale / ngoài mạng được phép), xác nhận **không thể truy cập** ứng dụng, không quét thấy cổng `5432` (PostgreSQL) hay `9000`/`9001` (MinIO).
- [ ] **Kiểm tra khởi động lại:** Tắt hẳn máy host và mở lại → tất cả container tự lên `healthy`, dữ liệu đơn hàng/tồn kho/ảnh vẫn nguyên vẹn.
- [ ] **Kiểm tra đa thiết bị:** Trên điện thoại (thử cả Wi-Fi và 4G nếu dùng Option C), đăng nhập `MH-00`, chụp ảnh sản phẩm upload lên MinIO thành công, lên 1 đơn POS, tải file PDF gửi Zalo và in thử khổ A4/A5 từ máy tính.
- [ ] **Kiểm tra Sao lưu & Khôi phục:** Chạy script Backup, tạo thử dữ liệu rác/xóa dữ liệu test, rồi chạy Restore lại từ bản backup → xác nhận khớp 100% cả số liệu PostgreSQL lẫn ảnh sản phẩm MinIO.
