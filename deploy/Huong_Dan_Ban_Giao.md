# Hướng dẫn Cài đặt & Bàn giao `kiot-lite` (Laptop Windows + Điện thoại + Google Drive)

> Mục tiêu: Bạn (người cài hộ) thao tác **1 lần duy nhất** (~15–20 phút). Sau đó chủ cửa hàng **chỉ việc bấm vào icon ngoài Desktop hoặc trên Điện thoại để dùng**, không cần biết gì về máy tính hay IT.

---

## Phần 0 — Chuẩn bị trước khi đi (trên máy của bạn)

- [ ] **Đóng gói bộ cài sạch:** Chỉ chép `Dockerfile`, `docker-compose.yml`, `.env.example`, `db/`, `src/`, `deploy/` (kèm `KiotLite.sln` nếu build tại chỗ). **Không chép** `.env` dev, `bin/`, `obj/`, dữ liệu test hay file tạm.
- [ ] **Hỗ trợ từ xa (tùy chọn):** Cài sẵn **UltraViewer / AnyDesk / RustDesk** nếu không ngồi trực tiếp trước laptop chủ shop.
- [ ] **Mang sẵn Docker image (tùy chọn):** Nếu sợ mạng nơi lắp đặt chậm, export sẵn image `kiot-lite:latest` (và các image nền) để nạp trước; [CaiDat_LanDau.ps1](windows/CaiDat_LanDau.ps1) có hỗ trợ cờ `-UseLoadedImage` khi chạy với image đã nạp.

---

## Phần A — Những việc BẮT BUỘC làm tay trên Laptop chủ shop (1 lần duy nhất)

> Các bước này cần quyền Admin, khởi động lại máy (WSL2) và đăng nhập tài khoản riêng của chủ shop nên bạn cần tự làm tay (AI/script không tự làm thay được).

1. **Cài Docker Desktop for Windows** *(bắt buộc — không cần cài rời `.NET SDK`, `PostgreSQL` hay `MinIO`)*:
   - Tải và cài đặt, bật **WSL2** khi được hỏi (có thể cần **Restart máy 1 lần**).
   - Mở Docker Desktop → vào **Settings (bánh răng) → General**:
     - Tích chọn **Start Docker Desktop when you sign in to your computer** (tự chạy khi mở laptop).
     - Bỏ chọn các thông báo cập nhật gây rối nếu muốn.
2. **Chỉnh chế độ nguồn Windows (để điện thoại vẫn vào được khi laptop đang cắm điện):**
   - Vào **Control Panel / Settings → System → Power & battery**:
     - Khi cắm điện (*Plugged in*), đặt **Put my device to sleep after = Never** (riêng màn hình có thể tắt sau 10 phút cho tiết kiệm điện).
3. **Cài Google Drive for Desktop** (bằng tài khoản Gmail riêng của chủ shop):
   - Đảm bảo ổ đĩa Google Drive hiện trong File Explorer (thường là ổ `G:\My Drive` / `G:\Drive của tôi`).
4. **Cài Tailscale (để dùng trên Điện thoại mà không ai ngoài biết):**
   - Tạo 1 tài khoản Tailscale riêng cho chủ shop (hoặc dùng Gmail của chủ shop đăng nhập Tailscale).
   - Cài **Tailscale** trên Laptop này → đăng nhập tài khoản đó.
   - Cài app **Tailscale** trên Điện thoại của chủ shop → đăng nhập **cùng tài khoản đó** → bật công tắc kết nối.
   - Trên trang quản trị `login.tailscale.com/admin`:
     - Tab **Machines**: tắt tính năng chia sẻ ra ngoài và bật **Disable key expiry** cho Laptop để không bị hết hạn đăng nhập giữa chừng (6 tháng).
     - Tab **DNS**: bật sẵn **MagicDNS** và **HTTPS Certificates** để lệnh tạo đường link bảo mật (`tailscale serve --bg http://127.0.0.1:8080`) chạy thành công ngay lần đầu.
5. **Chép bộ cài sạch vào `C:\KiotLite\`** trên laptop chủ shop.

---

## Phần B — Chạy cài đặt tự động (chọn 1 trong 2 cách)

- **Cách 1 — Khuyên dùng (1-Click, gọn nhất, không cần cài thêm công cụ lên máy chủ shop):**
  1. Nhấp đúp chuột vào [CaiDat_LanDau.bat](windows/CaiDat_LanDau.bat) (nếu đã nạp sẵn Docker image offline thì chạy `CaiDat_LanDau.ps1 -UseLoadedImage`).
  2. Chờ hoàn tất: script sẽ tự sinh `.env` mật khẩu ngẫu nhiên, dựng container, tạo icon **"Quản lý Cửa hàng"** ngoài Desktop, đăng ký lịch sao lưu tự động **23:00 mỗi ngày** (`KiotLite_AutoBackup_2300`), cấu hình Tailscale Serve và in ra **đường link HTTPS riêng tư cho điện thoại** (dạng `https://ten-laptop.tailxxxx.ts.net`).
  3. **Kiểm tra nhanh:** Bấm thử [SaoLuu_Ngay.bat](windows/SaoLuu_Ngay.bat) một lần để xác nhận file `.tar.gz` đã tự chép vào cả `C:\KiotLite_Backups\` lẫn thư mục `KiotLite_Backups` trên Google Drive.
  4. *(Nếu có lỗi trên cửa sổ đen, chụp/copy thông báo gửi lại để xử lý ngay.)*

- **Cách 2 — Nếu muốn Antigravity trực tiếp thao tác / gỡ lỗi trên máy chủ shop:**
  1. Cài tạm **Antigravity** lên máy chủ shop và đăng nhập tài khoản của bạn.
  2. Mở thư mục `C:\KiotLite\` rồi nhờ Antigravity chạy cài đặt, kiểm tra dịch vụ và bản sao lưu.
  3. **Quan trọng:** Bàn giao xong phải **đăng xuất và gỡ Antigravity** khỏi máy chủ shop cho sạch và bảo mật.

---

## Phần C — Cài sẵn dữ liệu ban đầu cùng chủ shop trước khi giao máy

1. Bấm đúp icon **"Quản lý Cửa hàng"** ngoài Desktop.
2. Đăng nhập lần đầu bằng tài khoản mặc định `admin` / `123456` (tích chọn **Ghi nhớ đăng nhập**).
3. Vào mục **Cài đặt Hệ thống**:
   - **Đổi ngay mật khẩu đăng nhập** sang mật khẩu riêng do chủ shop tự chọn.
   - Điền **Tên cửa hàng, Số điện thoại, Địa chỉ, lời cảm ơn cuối hóa đơn** và **logo cửa hàng** (nếu có).
   - Điền **Ngân hàng & Số tài khoản VietQR** để in hóa đơn có sẵn mã QR chuyển khoản.
   - Nhập **Số dư đầu kỳ** cho 2 ví (`Tiền mặt tại quầy` và `Ngân hàng Hộ kinh doanh`).
4. **Trên Điện thoại của chủ shop:**
   - Mở Chrome (Android) hoặc Safari (iPhone) → vào đúng link `https://ten-laptop.tailxxxx.ts.net` → đăng nhập (tích **Ghi nhớ đăng nhập**).
   - Chọn **Thêm vào Màn hình chính (Add to Home Screen)** để có biểu tượng mở 1 chạm giống hệt app cài sẵn.

---

## Phần D — 4 gạch đầu dòng gửi chủ shop sử dụng hằng ngày

> *(Có thể in ra tờ giấy nhỏ hoặc nhắn qua Zalo cho chủ cửa hàng)*

1. **Mở phần mềm trên Laptop:** Mở máy lên → bấm đúp vào biểu tượng **Quản lý Cửa hàng** ngoài màn hình. Nếu vừa bật máy mà hiện bảng *"Đang khởi động..."*, chỉ cần đợi 15–30 giây phần mềm sẽ tự mở.
2. **Mở trên Điện thoại:** Đảm bảo công tắc **Tailscale** đang bật xanh, rồi bấm vào biểu tượng **Quản lý Cửa hàng** trên màn hình chính để chụp ảnh sản phẩm, xem nợ hoặc xuất hóa đơn gửi Zalo cho khách. *(Lưu ý: laptop ở nhà/tiệm cần đang mở máy và có mạng).*
3. **Sao lưu dữ liệu:** Phần mềm tự sao lưu lúc **23:00 mỗi tối** và tự lưu lên Google Drive (nếu tối đó tắt laptop sớm, hôm sau bật máy lên phần mềm sẽ tự sao lưu bù). Trước khi nghỉ dài ngày hoặc mang máy đi sửa, có thể vào **Cài đặt → 5. Sao lưu dữ liệu** bấm **Tải bản sao lưu về máy** cất thêm một bản.
4. **Khi đổi Laptop mới về sau:** Chỉ cần lấy file sao lưu gần nhất (`kiot-backup-...tar.gz`) từ Google Drive, cài lại bộ phần mềm lên máy mới rồi vào **Cài đặt → 5. Sao lưu dữ liệu → Phục hồi từ tệp đã lưu** chọn file đó là toàn bộ hàng hóa, ảnh, công nợ và sổ sách quay lại nguyên vẹn 100%.
