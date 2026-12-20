# Project Rules — kiot-lite (hungdungproject)

## 1. Quy trình làm việc & Tech Stack bắt buộc
- Triển khai tuần tự theo từng giai đoạn, không nhảy cóc: `01_BRD` -> `02_FSD` -> `03_SDD` & `04_Mockup` -> `DB (PostgreSQL)` -> `Code`.
- **Tài liệu súc tích, không lặp lại:** Giữ mọi tài liệu (`BRD`, `FSD`, `SDD`) ngắn gọn, tránh lặp cùng một bảng/quy trình ở nhiều chương, nhưng vẫn đủ công thức, ràng buộc và mã truy vết để phát triển bước kế tiếp.
- **Hoãn triển khai thực tế đến bước Deploy:** Chỉ dùng `05_ProjectPlan/Deployment_Plan_Local.md` làm tham chiếu kiến trúc mạng/Docker cho `03_SDD`; **chưa** thực hiện cấu hình hay triển khai môi trường local/VPN cho đến khi hoàn thành xong `Code`.
- Tech stack cố định:
  - Web App (đề xuất trong SDD): **C# Full-Stack (`.NET 8 LTS`)** — `ASP.NET Core Blazor Web App (InteractiveServer + Static SSR Auth)` + CSS thuần kế thừa `04_Mockup` + `EF Core 8 (Npgsql)` (qua `IDbContextFactory`) + Raw SQL cho khóa dòng/báo cáo + `DbUp` SQL-first migrations, gộp trong 1 container `app` (Debian `aspnet:8.0`, không dùng Alpine). Tiền tệ/số lượng bắt buộc dùng **`decimal`** (`MidpointRounding.AwayFromZero`, cấm `float`/`double`); PDF tiếng Việt bằng **`QuestPDF`** + **`QRCoder`**, Excel bằng **`ClosedXML`**.
  - Database: **PostgreSQL** (bắt buộc dùng `NUMERIC`/`DECIMAL` cho tiền tệ/số lượng quy đổi, tuyệt đối không dùng `float`; khóa dòng `SELECT ... FOR UPDATE` trong transaction; dùng `unaccent` cho tìm kiếm tiếng Việt không dấu; phân bổ làm tròn `ROUND(x, 0)` dồn phần dư về dòng cuối).
  - File/Image Storage: **MinIO** (bucket `Private`, dùng **`SkiaSharp`** (MIT) nén WebP `<=1200px` + thumbnail `300x300` + logo giữ tỷ lệ `<=400px`, `Minio` SDK lưu `object_key` & `thumbnail_key` trong PostgreSQL, không lưu BLOB; tối đa 5 MB/ảnh, phục vụ qua `/api/files/{**key}` có xác thực phiên).
  - Triển khai: **Docker / Docker Compose** (bao gồm App + PostgreSQL + MinIO + cơ chế sao lưu đồng bộ cả DB lẫn MinIO).

## 2. Quy tắc giao tiếp với Chủ cửa hàng (bên nghiệp vụ)
- Khi soạn câu hỏi, giải thích hoặc biểu mẫu gửi cho chủ cửa hàng (không rành IT/kế toán), **tuyệt đối không nhét mã quy tắc/tài liệu hoặc thuật ngữ kỹ thuật** (`BR-xx`, `OPEN-xx`, `MH-xx`, `SKU`, `COGS`, `A/R`, `A/P`, `FIFO`, `P&L`, `UOM`, `On-hand/Reserved`).
- Luôn dùng ngôn ngữ bán hàng đời thường kèm **ví dụ con số VNĐ cụ thể** (ví dụ: chai 100k, giảm còn 80k...).

## 3. Quy tắc nghiệp vụ đã chốt (Cơ sở cho FSD, DB & Code)
1. **Ưu tiên áp giá (Câu 1):** Không cộng dồn giảm giá chồng 2 lần. So sánh tất cả các mức giá hợp lệ khách được hưởng (giá riêng, % CK riêng, giá bậc thang, giá nhóm, giá niêm yết) và tự động chọn **1 mức giá rẻ nhất có lợi cho khách** (`MIN`) để khuyến khích mua nhiều (trừ khi chủ shop sửa tay trên đơn).
2. **Bảng giá theo đơn vị tính (Câu 2):** Mỗi ĐVT (`Chai`, `Hộp`, `Thùng`) có cấu hình giá và mốc mua nhiều riêng theo ĐVT đó (càng mua nhiều/đơn vị lớn giá càng rẻ).
3. **Kiểm soát công nợ (Câu 3):** Khi khách buôn vượt hạn mức hoặc có nợ quá hạn, hệ thống **cảnh báo đỏ & chặn mặc định**, nhưng cho phép nút **"Chủ shop đồng ý cho lấy tiếp"** (ghi nhận vết ngoại lệ).
4. **Hóa đơn bán hàng (Cập nhật bỏ VAT):** Đã lược bỏ toàn bộ tính năng *Xuất hóa đơn VAT* & báo cáo tách *VAT vs Nội bộ* theo yêu cầu tinh gọn của Chủ cửa hàng; bán hàng POS có ô tìm kiếm nhanh Khách hàng không dấu và xuất hóa đơn bán hàng thường (PDF Zalo / in A4-A5).
5. **Thanh toán nhiều ví & Đặt cọc (Câu 5):**
   - Hỗ trợ **thanh toán kết hợp nhiều phương thức/ví trong 1 đơn** (ví dụ: một phần Tiền mặt + một phần Chuyển khoản) -> thiết kế bảng thanh toán `1-N` thay vì 1 cột `fund_account_id` đơn.
   - Đơn giữ hàng (`CONFIRMED`) mặc định không bắt buộc cọc (`0đ`), nhưng **phải hỗ trợ thu tiền đặt cọc trước** nếu khách chuyển khoản trước.
6. **Nhập hàng NCC & Chi phí mua hàng (Câu 6):**
   - Hỗ trợ nhập chiết khấu NCC theo **cả 2 cách**: trên từng dòng hàng VÀ giảm 1 cục trên tổng phiếu nhập (phân bổ giảm theo giá trị trước khi chia phí ship).
   - Phí vận chuyển/bốc dỡ thuê bên ngoài trả riêng nhà xe: **thanh toán ngay từ ví Sổ quỹ** khi hoàn thành nhập kho (không tạo công nợ nhà xe), và phiếu chi này bắt buộc đặt `include_in_pnl = FALSE` vì đã phân bổ vào Giá vốn bình quân.
7. **Trả hàng khách & Trả hàng NCC (Câu 7):**
   - Khách trả hàng (`Sales Return`): Ưu tiên **cấn trừ thẳng vào công nợ cũ** của khách (hoặc khấu trừ trực tiếp vào đơn giao hàng mới / hoàn tiền nếu không nợ).
   - **Bổ sung nghiệp vụ Trả lại hàng lỗi/hàng ế cho Nhà cung cấp (Purchase Return)** để trừ tồn kho, trừ nợ `A/P` hoặc hoàn tiền vào Sổ quỹ.
8. **Tính Lãi ròng thực tế & Hao hụt kho (Câu 8):**
   - Chi phí cố định dùng chung (mặt bằng, điện nước...) được **phân bổ theo tỷ lệ doanh thu** vào phân khúc Khách buôn và Khách lẻ khi tính Lãi ròng thực tế.
   - Chênh lệch kiểm kho (hao hụt/dư thừa) được **tính mặc định vào Lãi ròng (`P&L`)**.
9. **Số dư đầu kỳ khi Go-live (Câu 9):** Chỉ cần nhập Số dư đầu kỳ các ví tiền; **không cần** làm màn hình/luồng nhập công nợ cũ `A/R`, `A/P` từ trước khi dùng phần mềm và **bỏ ô nhập Tồn kho ban đầu** khi tạo sản phẩm (sản phẩm mới mặc định tồn = `0`, cập nhật tồn & giá vốn qua Phiếu nhập hàng hoặc Kiểm kho).
10. **Thiết bị & Trải nghiệm sử dụng (Câu 10):** Quầy chưa dùng máy quét mã vạch và máy in nhiệt K80 (chủ yếu thao tác trên máy tính + điện thoại). Phải ưu tiên **UI Mobile Responsive mượt**, tìm kiếm tiếng Việt không dấu nhanh theo tên/ảnh/vị trí kệ, **tải PDF gửi Zalo đẹp**, và **in giấy vật lý A4/A5**.

## 4. Bản đồ Tài liệu hiện có (Source of Truth) & Tiến độ
- **Tài liệu nghiệp vụ đầu vào (`00_SD` & gốc):**
  - `00_SD/prjhungdung.md`: Yêu cầu nghiệp vụ gốc từ phía Chủ cửa hàng.
  - `00_SD/Mo_Ta_Du_An_Va_Nghiep_Vu_De_Hieu.md`: Bản giải thích nghiệp vụ bình dân kèm ví dụ VNĐ cho người phát triển.
  - `question.docx` & `trả lời lk.docx`: Bộ 10 câu hỏi chốt nghiệp vụ và câu trả lời gốc từ Chủ cửa hàng (Câu 1 chốt riêng: Đáp án A + lấy giá rẻ hơn).
- **Tài liệu đã hoàn thiện (Baseline hiện tại):**
  - `01_BRD/BRD.md` (`BRD-QLCH-v1.2 Final`): Ranh giới Single-User (`VT-01`), `YCNV-01..34`, `BR-01..15`, `TT-01..10`, `MH-00..13`, `DECISION-01..10`, `NTC-01..13`.
  - `02_FSD/FSD.md` (`FSD-QLCH-v1.0`): Đặc tả chi tiết công thức tính giá `MIN`, nhập hàng CK 2 tầng + phân bổ ship + Moving Average, đa ví `order_payments`, cọc `CONFIRMED`, duyệt ngoại lệ nợ, gạch nợ `FIFO`, `Sales Return` (cấn trừ `A/R` hoặc `customer.credit_balance` sang đơn mới), `Purchase Return`, P&L chia chi phí cố định theo doanh thu + kiểm kho, đặc tả đủ 14 màn hình (`MH-00..13`), POS Mobile 2 Tab + Sticky Footer, PDF Zalo & `.xlsx`/`.csv`.
  - `03_SDD/SDD.md` (`SDD-QLCH-v1.2`): Kiến trúc 4 services (`proxy` + `app` + `postgres` + `minio`) chạy **100% C# `.NET 8 LTS` Blazor Web App**, ERD & **35 bảng PostgreSQL** (`unaccent` + `pg_trgm` + `pgcrypto`, `document_sequences`, lock `product_id ASC`), 15 Domain Services + Minimal APIs (Auth SSR, File Proxy, PDF/Excel/CSV, Backup/Restore 204 MB) & mã lỗi nghiệp vụ (`INSUFFICIENT_STOCK`, `CREDIT_LIMIT_OR_OVERDUE`, `STOCK_BELOW_RESERVED`), quy tắc `credit_used_amount` không trừ `order_total`, pipeline `SkiaSharp` -> MinIO, `QuestPDF` + `QRCoder` & `ClosedXML`.
  - `04_Mockup/`: Bản chạy thử giao diện tĩnh 14 màn hình (`index.html`, `00_Login` .. `06_Cai_dat_He_thong`, `_shared/`) kèm `Huong_Dan_Su_Dung_Va_Test.md`.
  - `05_ProjectPlan/Deployment_Plan_Local.md`: Thiết kế kiến trúc deploy local ẩn danh (`Docker + PostgreSQL + MinIO`, khuyên dùng Local + Tailscale VPN, backup đồng bộ).
  - `db/migrations/`: Bộ 6 file SQL DDL PostgreSQL 16 (`001_init_extensions.sql` .. `006_perf_indexes.sql`) đã khởi tạo & kiểm tra rule (`validate-sql-rules.ps1`).
  - `KiotLite.sln` (`src/KiotLite.Web/`, `tests/KiotLite.Tests/`, `docker-compose.dev.yml`, `DevDemoSeeder`): Đã hoàn thành toàn bộ Phase 0–5 (đủ 14 màn hình `MH-00..13` + `Notifications` + `UserGuide`, `142/142` tests passing gồm `103` Unit + `39` Integration trên PostgreSQL) & đã kiểm tra `/boost` + `/code-quality-and-verify` + `/debug-and-root-cause`.
- **Gói `Deploy` đã dựng sẵn (chờ test thực tế trên máy đích Docker Desktop + Tailscale):** `Dockerfile`, `docker-compose.yml`, `deploy/Caddyfile`, `deploy/windows/*` (`CaiDat_LanDau.ps1`, `SaoLuu_TuDong.ps1`, `SaoLuu_Ngay.bat`, `Mo_Kiot.ps1`), `deploy/Huong_Dan_Ban_Giao.md`.
