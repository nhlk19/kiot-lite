# TÀI LIỆU YÊU CẦU NGHIỆP VỤ (BRD) — HỆ THỐNG `kiot-lite`

**Ứng dụng Web Quản lý Bán Buôn – Bán Lẻ, Kho hàng & Sổ quỹ Cửa hàng (Single-User KiotViet-style)**

| Thông tin | Chi tiết |
| :--- | :--- |
| **Mã & Phiên bản** | `BRD-QLCH-v1.2` (**Final** — Sẵn sàng chuyển sang `02_FSD`) |
| **Nguồn nghiệp vụ** | [prjhungdung.md](../00_SD/prjhungdung.md), [trả lời lk.docx](../tr%E1%BA%A3%20l%E1%BB%9Di%20lk.docx) & Chốt quy tắc cùng Chủ cửa hàng |
| **Stack mục tiêu** | Web Responsive + **PostgreSQL** + **MinIO** + **Docker Compose** |
| **Quy ước mã truy vết** | `SM` (Phân hệ) · `YCNV` (Yêu cầu) · `BR` (Quy tắc) · `TT` (Thực thể) · `MH` (Màn hình) · `NTC` (Nghiệm thu) |

---

## 1. Mục tiêu, Phạm vi & Ranh giới

### 1.1. Tác nhân & Mục tiêu cốt lõi
- **Người dùng duy nhất (`VT-01` — Chủ cửa hàng):** Vận hành toàn bộ cửa hàng vừa bán lẻ vừa bán buôn/sỉ (lẻ B2C, thợ/gara, đại lý cấp 1, sỉ lớn) trên máy tính và điện thoại.
- **5 mục tiêu chính:**
  1. **G-01 (Hàng hóa thống nhất):** 1 mã `SKU` duy nhất quy đổi đa đơn vị (`Chai/Hộp/Thùng`), có ảnh (MinIO) và vị trí kệ kho, tìm không dấu `< 1.5s`.
  2. **G-02 (Giá & Hóa đơn nhanh):** Tự động chọn giá rẻ nhất theo cấp khách/ĐVT/bậc thang/giá riêng; chốt đơn & tải PDF/in trong `< 30s`.
  3. **G-03 (Giá vốn chuẩn & Chống bán âm):** Phân bổ CK/chi phí nhập hàng, tính Giá vốn bình quân liên hoàn tức thời; khóa hàng giữ chỗ (`Reserved`) chống bán lố `Available`.
  4. **G-04 (Công nợ chặt chẽ):** Kiểm soát hạn mức & quá hạn `A/R` (cho duyệt ngoại lệ), gạch nợ gối đầu `FIFO`, theo dõi hạn trả `A/P` nhiều đợt.
  5. **G-05 (Dòng tiền & Lãi ròng thật):** Sổ quỹ tách bạch đa ví (`Tiền mặt tại quầy`, `Ngân hàng Hộ KD`); báo cáo P&L bóc tách **Khách buôn vs Khách lẻ** và xuất Excel/CSV.

### 1.2. Phạm vi Giai đoạn 1 (`In-Scope` vs `Out-of-Scope`)
- **Trong phạm vi:** Tổng quan KPI & cảnh báo; Hàng hóa (ảnh, vị trí kệ, Multi-UOM, tồn 3 cấp, Min/Max Stock); Khách hàng (4 nhóm) & Đa bảng giá; Nhập hàng (CK dòng & tổng phiếu, phân bổ ship, Giá vốn BQ) & Trả hàng NCC; Bán hàng POS (tìm nhanh khách hàng, giữ chỗ/cọc, đa ví, duyệt ngoại lệ nợ, PDF Zalo & in A4/A5, khách trả hàng); Kiểm kho theo vị trí/toàn kho; Sổ quỹ đa ví & chi phí vận hành; Báo cáo P&L (Buôn vs Lẻ), Xuất-Nhập-Tồn, Tuổi nợ.
- **Ngoài phạm vi:** Không phân quyền nhiều nhân viên/ca làm việc hay đa chi nhánh; **không** làm màn hình nhập công nợ đầu kỳ (`A/R`, `A/P`) trước Go-live (chỉ nhập số dư ví tiền; sản phẩm mới khởi tạo tồn = `0` và nhập số lượng thực tế qua Nhập hàng hoặc Kiểm kho); **không** tích hợp trực tiếp API hóa đơn điện tử/OpenBanking hay định khoản Nợ/Có tài khoản kế toán (111, 131, 331); không làm Mobile App Native (dùng Web Responsive).

---

## 2. Kiến trúc Luồng Nghiệp vụ & Bản đồ 14 Màn hình (`MH-00` .. `MH-13`)

```mermaid
flowchart LR
    NCC["Nhập hàng NCC (CK + Ship ngoài)"] -->|"Cộng On-hand & Tính Giá vốn BQ"| KHO["Kho & Sản phẩm (On-hand / Reserved / Available)"]
    NCC -->|"Nợ NCC"| AP["Công nợ A/P"]
    NCC -.->|"Trả hàng NCC"| KHO
    AP -->|"Trả nợ nhiều đợt"| QUY["Sổ quỹ Đa Ví"]

    BAN["Bán hàng POS (Multi-UOM + Giá MIN)"] -->|"Giữ chỗ / Cọc"| KHO
    KHO -->|"Xuất kho & Chốt COGS"| PL["Báo cáo Lãi/Lỗ & Buôn vs Lẻ"]
    BAN -->|"Thu 1 hoặc nhiều ví"| QUY
    BAN -->|"Bán buôn ghi nợ"| AR["Công nợ A/R"]
    AR -->|"Gạch nợ FIFO / Cấn trừ trả hàng"| QUY

    KK["Kiểm kho (Theo kệ / Toàn kho)"] -->|"Cân bằng On-hand & Hao hụt"| KHO
    KK -->|"Chênh lệch vào P&L"| PL
    CP["Chi phí vận hành (Ship, Đóng gói, Mặt bằng)"] --> QUY
    CP -->|"Chia cố định theo Doanh thu"| PL
```

| Nhóm Menu | Mã MH | Tên màn hình & Route | Phân hệ | Chức năng cốt lõi (Sẽ đặc tả chi tiết ở `02_FSD`) |
| :--- | :---: | :--- | :---: | :--- |
| Hệ thống | `MH-00` | Đăng nhập (`/login`) | `SM-07` | Xác thực 1 tài khoản Chủ shop duy nhất, khóa tạm 15 phút nếu sai 5 lần. |
| Tổng quan | `MH-01` | Dashboard (`/dashboard`) | `SM-06` | KPI doanh thu/lãi hôm nay, số dư các ví tiền, biểu đồ Buôn vs Lẻ, 3 tab cảnh báo (Min/Max Stock, Nợ khách quá hạn, Nợ NCC đến/quá hạn). |
| Hàng hóa | `MH-02` | Danh sách Sản phẩm (`/products`) | `SM-01, 04` | Tìm nhanh không dấu theo tên/SKU/vị trí kệ, xem ảnh MinIO, tồn 3 cấp (`On-hand/Reserved/Available`), giá các cấp. |
| | `MH-03` | Thêm/Sửa Sản phẩm (`/products/:id`) | `SM-01, 04` | Upload ảnh, gắn vị trí kệ, khai báo ĐVT cơ sở & quy đổi, Min/Max Stock, bảng giá 4 nhóm + bậc thang SL theo từng ĐVT (tồn mặc định `= 0`). |
| | `MH-04` | Kiểm kho (`/inventory/stock-takes`) | `SM-04` | Lập phiếu kiểm theo Vị trí kệ hoặc Toàn kho, tự quy đổi ĐVT đếm, tính chênh lệch và cân bằng `On-hand` (chặn nếu thực tế `< Reserved`). |
| Giao dịch | `MH-05` | Bán hàng POS (`/pos`) | `SM-01, 03` | POS 2 cột (tối ưu cả Mobile): tìm hàng & tìm khách hàng không dấu, tự áp giá `MIN` theo ĐVT, thanh toán nhiều ví, cọc giữ hàng, duyệt ngoại lệ nợ, xuất PDF Zalo & in A4/A5. |
| | `MH-06` | Đơn hàng & Trả hàng (`/orders`) | `SM-03` | Lọc trạng thái đơn & thanh toán, xuất kho đơn giữ chỗ, tải PDF/in lại, lập phiếu Khách trả hàng (`Sales Return`). |
| | `MH-07` | Nhập & Trả hàng NCC (`/purchases`) | `SM-02` | Nhập hàng, CK dòng & tổng phiếu, phân bổ ship/bốc dỡ (ship ngoài trả ngay), xem trước giá vốn mới, ghi nợ `A/P`, lập phiếu Trả hàng NCC. |
| Đối tác | `MH-08` | Khách hàng & Thu nợ A/R (`/customers`) | `SM-01, 03` | 4 nhóm khách, cấu hình giá/% CK riêng & `Credit Limit`, sổ nợ & gạch nợ gối đầu (`FIFO`/chọn tay) qua nhiều ví. |
| | `MH-09` | NCC & Trả nợ A/P (`/suppliers`) | `SM-02` | Danh sách NCC, cảnh báo phiếu đến/quá hạn, trả nợ nhiều đợt đối ứng phiếu nhập, lập phiếu trả hàng NCC. |
| Sổ quỹ | `MH-10` | Sổ quỹ Đa tài khoản (`/cashbook`) | `SM-05` | Thẻ số dư các ví (`CASH`, `BUSINESS_BANK` + ví thêm mới), nhật ký thu/chi tự động & thủ công, chi phí P&L, chuyển quỹ nội bộ. |
| Báo cáo | `MH-11` | Lãi/Lỗ (P&L) & Buôn vs Lẻ (`/reports/pnl`) | `SM-06` | Báo cáo Lãi/Lỗ thực tế (gồm chênh lệch kiểm kho), so sánh Buôn vs Lẻ (chi phí cố định chia theo tỷ lệ doanh thu), xuất `.xlsx`/`.csv`. |
| | `MH-12` | Kho & Công nợ (`/reports/other`) | `SM-06` | Xuất–Nhập–Tồn & Giá trị kho, Tuổi nợ `A/R` & `A/P`, xuất `.xlsx`/`.csv`. |
| Cài đặt | `MH-13` | Cài đặt cửa hàng (`/settings`) | `SM-07` | Thông tin shop, mẫu in A4/A5/K80, VietQR, quản lý ví & số dư đầu kỳ, nhóm hàng, ĐVT, danh mục chi phí, đổi mật khẩu, Backup DB + MinIO. |

---

## 3. Danh mục Yêu cầu Nghiệp vụ (`YCNV-01` .. `YCNV-34`)

| Phân hệ | Mã YCNV | Yêu cầu nghiệp vụ cốt lõi | Ưu tiên |
| :--- | :--- | :--- | :-: |
| **`SM-01`**<br>Khách hàng & Bảng giá | `YCNV-01..04` | Phân 4 nhóm khách (`RETAIL`, `MECHANIC_GARAGE`, `DEALER_L1`, `WHOLESALE_BULK`); cấu hình trên 1 SKU đa ĐVT: Giá bán lẻ niêm yết, Giá cố định theo nhóm (`YCNV-02`), Bảng giá bậc thang SL theo từng ĐVT (`YCNV-03`), Giá/% CK riêng theo khách (`YCNV-04`). | Must |
| | `YCNV-05` | Tự động tính tiền và xuất hóa đơn: xem trước, **tải PDF đẹp gửi Zalo**, in giấy **A4/A5** (dự phòng K80). | Must |
| **`SM-02`**<br>Nhập hàng, Trả NCC & Giá vốn | `YCNV-06..07` | Nhập kho theo ĐVT nhập, trừ CK NCC (**theo từng dòng hoặc tổng phiếu**); phân bổ chi phí mua hàng (ship, bốc dỡ, trung chuyển) theo **giá trị** hoặc **số lượng**; phí vận chuyển bên ngoài **trả ngay từ ví Sổ quỹ** (không nợ nhà xe). | Must |
| | `YCNV-08..10` | Tự động cập nhật **Giá vốn bình quân liên hoàn** tức thời; quản lý sổ nợ `A/P`, cảnh báo đến/quá hạn, trả nợ nhiều đợt đối ứng từng phiếu nhập. | Must |
| | `YCNV-34` | **Trả hàng cho NCC (`Purchase Return`):** Xuất trả hàng lỗi/hàng ế (kiểm tra đủ `Available`), trừ kho và giảm nợ `A/P` hoặc hoàn tiền Sổ quỹ. | Must |
| **`SM-03`**<br>Bán hàng Buôn/Lẻ & Nợ A/R | `YCNV-11..12` | Tự nhận diện bảng giá khi chọn khách; bán đa ĐVT ngay trên từng dòng đơn quy đổi về ĐVT cơ sở; khóa tồn `Reserved` chống bán âm. | Must |
| | `YCNV-13..15` | Hỗ trợ **thanh toán kết hợp nhiều ví** trên 1 đơn; Khách lẻ thu đủ 100%; Khách buôn cho **đặt cọc** ở `CONFIRMED` hoặc ghi nợ `A/R`, chặn mặc định khi vượt `Credit Limit`/quá hạn kèm nút duyệt ngoại lệ; **gạch nợ gối đầu FIFO**/chọn tay. | Must |
| | `YCNV-16..17` | **Khách trả hàng (`Sales Return`)** ưu tiên cấn trừ vào nợ cũ `A/R` / đơn mới hoặc hoàn tiền *(đã lược bỏ phân loại Xuất hóa đơn VAT theo yêu cầu Chủ shop)*. | Must |
| **`SM-04`**<br>Kho, Kiểm kê & Vị trí | `YCNV-18..22` | 1 SKU – nhiều ĐVT quy đổi về ĐVT cơ sở; tồn 3 cấp (`On-hand`, `Reserved`, `Available`); kiểm kho theo **vị trí kệ** hoặc toàn kho; cảnh báo `Min/Max-Stock`; gắn **nhiều ảnh** (nén + thumbnail) & **vị trí kệ** (`Kệ A1 - Tầng 2`). | Must |
| **`SM-05`**<br>Sổ quỹ Đa tài khoản | `YCNV-23..25` | Tách biệt các ví (`Tiền mặt`, `Ngân hàng Hộ KD` + ví mở rộng); tự động sinh thu/chi từ đơn/nhập/gạch nợ/trả hàng; lập phiếu chi vận hành P&L và **Chuyển quỹ nội bộ** (không ảnh hưởng P&L). | Must |
| **`SM-06`**<br>Báo cáo Lãi/Lỗ, Kho & Nợ | `YCNV-26..30` | Dashboard KPI & cảnh báo; Báo cáo P&L tính Lãi ròng (gồm chênh lệch kiểm kho); **bóc tách & so sánh Khách buôn vs Khách lẻ** (chi phí cố định chia theo doanh thu); báo cáo Xuất-Nhập-Tồn, Tuổi nợ; xuất `.xlsx`/`.csv`. | Must |
| **`SM-07`**<br>Cấu hình & Tìm kiếm | `YCNV-31..33` | Đăng nhập 1 tài khoản (BCrypt, khóa sai 5 lần); cấu hình shop/mẫu in/VietQR/ví/danh mục/backup; tìm kiếm tiếng Việt không dấu (`unaccent`) theo tên/SKU/vị trí kệ (không phụ thuộc máy quét mã vạch). | Must |

---

## 4. Quy tắc Nghiệp vụ Bắt buộc (`BR-01` .. `BR-15`)

| Mã | Tên quy tắc | Ràng buộc logic cốt lõi |
| :--- | :--- | :--- |
| **`BR-01`** | **Xóa mềm dữ liệu** | Danh mục đã phát sinh giao dịch (`products`, `customers`, `suppliers`, `fund_accounts`) chỉ chuyển `INACTIVE`, cấm `DELETE` cứng. |
| **`BR-02`** | **Sinh mã & Transaction** | Tự sinh mã liên tục (`DH-...`, `PN-...`, `KK-...`, `PT-...`, `PC-...`, `TH-...`, `TN-...`). Mọi thao tác chốt tồn/giá vốn/nợ/quỹ chạy trong 01 Transaction kèm `SELECT ... FOR UPDATE`. |
| **`BR-03`** | **Quy đổi ĐVT cơ sở** | 1 SKU có 01 ĐVT cơ sở (`factor = 1`) và 0..N ĐVT quy đổi (`factor > 0`). Tồn kho và giá vốn luôn tính theo ĐVT cơ sở (`SL quy đổi = Q × factor`). |
| **`BR-04`** | **Tồn kho 3 cấp** | `Available = On-hand - Reserved`. Cấm `CONFIRMED`/`COMPLETED` nếu `SL quy đổi > Available`. Khi `CONFIRMED -> COMPLETED`, trừ đồng thời cả `On-hand` và `Reserved`. |
| **`BR-05`** | **Áp giá `MIN` theo ĐVT** | Mỗi ĐVT có bảng giá & bậc thang riêng. Tính tất cả mức giá hợp lệ khách được hưởng *(giá riêng SKU+ĐVT, giá sau `% CK riêng`, giá bậc thang SL của ĐVT đang chọn, giá nhóm, giá niêm yết)* và tự động chọn **01 mức thấp nhất (`MIN`)**, tuyệt đối không cộng dồn (trừ khi chủ shop sửa tay `MANUAL_OVERRIDE`). |
| **`BR-06`** | **CK NCC & Phí mua hàng** | Trừ CK dòng & phân bổ giảm CK tổng phiếu trước khi cộng phân bổ chi phí mua hàng (theo `BY_VALUE` hoặc `BY_QUANTITY`; dư làm tròn dồn vào dòng cuối). Phí xe ngoài trả riêng bắt buộc chọn ví chi ngay khi nhập kho và đặt **`include_in_pnl = FALSE`**. |
| **`BR-07`** | **Giá vốn BQ & Snapshot** | Nhập kho khi `Tồn cũ > 0`: `Giá vốn mới = ((Tồn cũ × Giá vốn cũ) + (SL mới × Đơn giá nhập thực tế)) / (Tồn cũ + SL mới)`; khi `Tồn cũ ≤ 0`: `Giá vốn mới = Đơn giá nhập thực tế`. Bán hàng bắt buộc chốt cứng `cost_price_snapshot` tại lúc `COMPLETED`. Khách trả hàng nhập lại kho theo `cost_price_snapshot` đơn gốc. |
| **`BR-08`** | **Đa ví, Cọc & Duyệt nợ** | Cho phép tách thanh toán nhiều ví trên 1 đơn. Khách lẻ trả đủ 100%. Khách buôn cho thu cọc khi `CONFIRMED` (`>= 0đ`) và ghi nợ khi `COMPLETED`. Nếu vượt `Credit Limit` hoặc có đơn quá hạn → **Cảnh báo đỏ & chặn mặc định**, cho phép bấm **"Chủ shop đồng ý cho lấy tiếp"** (lưu vết `is_credit_override = TRUE`). |
| **`BR-09`** | **Gạch nợ FIFO & A/P** | Thu nợ khách mặc định gạch tự động từ đơn nợ cũ nhất (`FIFO`) hoặc chọn tay. Trả nợ NCC hỗ trợ nhiều đợt đối ứng ≥ 01 phiếu nhập. Đều tự động sinh giao dịch Sổ quỹ. |
| **`BR-10`** | **Hóa đơn trọn gói (Bỏ VAT)** | Đã lược bỏ luồng xuất hóa đơn VAT & thu thập MST/tên công ty theo cập nhật từ Chủ shop; đơn bán hàng dùng trực tiếp giá bán niêm yết trọn gói. |
| **`BR-11`** | **Kiểm kho & Min/Max** | Cân bằng kiểm kho đặt `On-hand = Thực tế`, ghi thẻ kho (`ADJUST_IN`/`ADJUST_OUT`); chặn cân bằng nếu `Thực tế < Reserved`. Cảnh báo `Available <= Min-Stock` và `On-hand >= Max-Stock`. |
| **`BR-12`** | **Sổ quỹ & Tách P&L** | Chỉ phiếu chi có `include_in_pnl = TRUE` mới trừ vào Lãi ròng. Chuyển quỹ nội bộ, Rút tiền cá nhân và Ship nhập hàng đã vào giá vốn đặt `include_in_pnl = FALSE`. |
| **`BR-13`** | **P&L & Chia chi phí** | `Lãi ròng = (Doanh thu thuần - COGS) - Chi phí vận hành P&L +/- Chênh lệch kiểm kho (mặc định bật)`. Khi so sánh Buôn vs Lẻ, chi phí trực tiếp trừ theo phân khúc; **chi phí cố định `SHARED` phân bổ theo tỷ lệ doanh thu thuần**. |
| **`BR-14`** | **Ảnh & Vị trí kệ** | Ảnh ≤ 5 MB lưu trên MinIO (`object_key` + thumbnail); `storage_location` hiển thị đồng bộ ở Hàng hóa, POS và Kiểm kho. |
| **`BR-15`** | **Trả hàng Khách & NCC** | Khách trả hàng (`RETURN_IN`) ưu tiên cấn trừ vào nợ cũ `A/R` / đơn mới hoặc hoàn quỹ. Trả hàng NCC kiểm tra `<= Available`, trừ `On-hand` (`PURCHASE_RETURN_OUT`), giảm trừ nợ `A/P` hoặc thu hoàn quỹ. |

---

## 5. Thực thể Dữ liệu, Trạng thái & Toàn vẹn Single-User (Cơ sở sang `02_FSD` & `DB`)

### 5.1. Danh mục 10 nhóm thực thể (`TT-01` .. `TT-10`)
- **`TT-01` Sản phẩm & Kho:** `products`, `product_uoms`, `product_images`, `categories` (ảnh lưu `object_key` MinIO).
- **`TT-02` Đa bảng giá:** `product_group_prices`, `product_tiered_prices`, `customer_custom_prices` (gắn theo `uom_id`).
- **`TT-03` Khách hàng:** `customers`, `customer_groups` (`RETAIL`, `MECHANIC_GARAGE`, `DEALER_L1`, `WHOLESALE_BULK`).
- **`TT-04` Nhà cung cấp:** `suppliers`.
- **`TT-05` Nhập & Trả NCC:** `purchase_orders`, `purchase_order_items`, `purchase_order_costs`, `purchase_returns`, `purchase_return_items`.
- **`TT-06` Bán & Trả khách:** `sales_orders`, `sales_order_items`, `sales_returns`, `sales_return_items`.
- **`TT-07` Thanh toán & Công nợ:** `order_payments` (1-N nhiều ví cho đơn/cọc), `debt_payments`, `debt_payment_allocations`.
- **`TT-08` Kiểm kho & Thẻ kho:** `stock_takes`, `stock_take_items`, `inventory_ledger` (`PURCHASE_IN`, `PURCHASE_RETURN_OUT`, `SALES_OUT`, `RETURN_IN`, `ADJUST_IN`, `ADJUST_OUT`).
- **`TT-09` Sổ quỹ Đa ví:** `fund_accounts` (`CASH`, `BUSINESS_BANK`, `E_WALLET`), `cash_transactions` (`INCOME`, `EXPENSE`, `TRANSFER_IN`/`OUT`), `expense_categories` (`segment_scope`: `SHARED`/`RETAIL`/`WHOLESALE`).
- **`TT-10` Cấu hình:** `users` (1 Chủ shop), `store_settings`, `uom_templates`.

### 5.2. Máy trạng thái (FSM) & Khóa toàn vẹn dữ liệu
- **Đơn bán hàng (`sales_orders`):** `DRAFT` → `CONFIRMED` *(khóa `Reserved`, cho cọc trước)* / `COMPLETED` *(xuất kho, chốt `COGS`, thu quỹ/ghi `A/R`)* / `CANCELLED` *(nhả `Reserved`, hoàn cọc nếu có)*. Kèm `payment_status` (`UNPAID`/`PARTIAL`/`PAID`) và cờ quá hạn động `is_overdue`.
- **Phiếu nhập (`purchase_orders`) & Phiếu trả (`sales_returns`, `purchase_returns`):** `DRAFT` → `COMPLETED` | `CANCELLED`.
- **Phiếu kiểm kho (`stock_takes`):** `DRAFT` → `BALANCED` | `CANCELLED`.
- **Danh mục (`TT-01`, `TT-03`, `TT-04`, `fund_accounts`):** `ACTIVE` ↔ `INACTIVE`.
- **Khóa toàn vẹn Single-User:** Chứng từ sau khi `COMPLETED` / `BALANCED` và dòng `cash_transactions` **bất biến** (sai sót xử lý qua Phiếu trả hàng, Kiểm kho hoặc Phiếu thu/chi đảo ngược); `avg_cost_price` và `On-hand` chỉ đọc trên màn hình sản phẩm; không xóa cứng bản ghi đã có giao dịch.

---

## 6. Yêu cầu Kỹ thuật, Hạ tầng & Trải nghiệm (`NFR + Stack`)

- **PostgreSQL:** Bắt buộc dùng `NUMERIC`/`DECIMAL` cho mọi cột tiền, hệ số quy đổi, tồn kho và giá vốn (cấm `float`); dùng `unaccent` để tìm kiếm tiếng Việt không dấu (`< 500ms` trên POS, `< 1.5s` tìm chung); transaction + `SELECT ... FOR UPDATE`.
- **MinIO:** Lưu ảnh sản phẩm ≤ 5 MB/ảnh (tự nén & tạo thumbnail), chỉ lưu `object_key` vào PostgreSQL; phục vụ qua Reverse Proxy / Presigned URL an toàn.
- **Docker Compose:** Đóng gói trọn bộ `Web App + PostgreSQL + MinIO` kèm cơ chế sao lưu đồng bộ cả DB dump lẫn dữ liệu MinIO (`MH-13`).
- **Bảo mật & Xuất file:** Mật khẩu BCrypt, HTTPS, khóa sai 5 lần/15 phút; xuất `.xlsx` (định dạng tiền tệ) và `.csv` (UTF-8 BOM) `< 3s`.
- **UX thực tế tại quầy:** Ưu tiên **Mobile Responsive** thao tác mượt trên điện thoại & máy tính (không phụ thuộc máy quét mã vạch & máy in K80); tải **PDF gửi Zalo** và **in giấy A4/A5** (giữ K80 & VietQR sẵn sàng).

---

## 7. Quyết định đã chốt (`DECISION-01..10`) & Tiêu chí nghiệm thu (`NTC-01..13`)

### 7.1. 10 Quyết định nghiệp vụ đã chốt với Chủ cửa hàng
| Mã | Nội dung chốt | Hướng triển khai sang `02_FSD` & `PostgreSQL` |
| :--- | :--- | :--- |
| `DECISION-01` | Trùng giảm giá riêng & bậc thang → **Không cộng dồn, lấy `MIN` rẻ nhất** | Hàm tính giá POS lấy `MIN(...)` các chính sách hợp lệ (`BR-05`). |
| `DECISION-02` | Bậc thang theo Thùng/Chai → **Mỗi ĐVT có bảng giá & mốc SL riêng** | Giữ `uom_id` trên mọi bảng giá & bậc thang. |
| `DECISION-03` | Khách vượt hạn mức/quá hạn → **Cảnh báo đỏ + nút chủ shop duyệt ngoại lệ** | Thêm `is_credit_override`, `credit_override_note` ở `sales_orders`. |
| `DECISION-04` | Hóa đơn VAT → **Đã lược bỏ toàn hệ thống** *(theo yêu cầu Chủ shop)* | Bỏ công tắc VAT trên POS, bỏ trường VAT & báo cáo tách VAT/Nội bộ. |
| `DECISION-05` | Trả tiền → **Kết hợp nhiều ví** & **cho cọc trước khi giữ hàng** | Dùng bảng `order_payments` (`1-N`) gắn từng ví thu. |
| `DECISION-06` | Nhập hàng → **CK dòng & tổng phiếu**; **ship ngoài trả ngay** | Có discount ở cả header & items; ship ngoài trả ví `include_in_pnl = FALSE`. |
| `DECISION-07` | Trả hàng → Khách trả **cấn trừ nợ cũ/đơn mới**; **thêm Trả hàng NCC** | Bổ sung `purchase_returns`, `purchase_return_items`, `PURCHASE_RETURN_OUT`. |
| `DECISION-08` | Lãi ròng Buôn vs Lẻ → **Chia chi phí cố định theo doanh thu + tính hao hụt kho** | Báo cáo P&L phân bổ `SHARED` theo `revenue_ratio` & cộng/trừ kiểm kho. |
| `DECISION-09` | Nợ cũ trước Go-live & Tồn ban đầu → **Bỏ nhập tay khi tạo SP** | Chỉ nhập Số dư đầu kỳ các ví tiền; sản phẩm mới khởi tạo `on_hand_qty = 0` và nhập tồn qua Nhập hàng / Kiểm kho. |
| `DECISION-10` | Thiết bị → **Chưa có scanner/K80**, dùng PC/điện thoại + **PDF Zalo + in A4/A5** | Ưu tiên Mobile Responsive, tìm kiếm `unaccent`, mẫu PDF/A4-A5. |

### 7.2. Tiêu chí nghiệm thu cốt lõi (`NTC-01` .. `NTC-13`)
- **`NTC-01` (ĐVT & Quy đổi):** Nhập 2 Thùng (`1 Thùng = 12 Hộp = 24 Chai`), bán 5 Chai → `On-hand = 43 Chai (1 Thùng + 19 Chai)`.
- **`NTC-02` (Áp giá `MIN`):** Đủ 4 nhóm giá, bậc thang theo ĐVT, giá/% CK riêng → POS tự chọn giá thấp nhất, không giảm chồng.
- **`NTC-03` (Nhập & Phân bổ):** CK dòng + CK tổng phiếu + ship phân bổ *theo giá trị/SL* khớp 100%; ship ngoài trừ ví ngay (`include_in_pnl = FALSE`).
- **`NTC-04` (Giá vốn BQ):** Nhập mới cập nhật tức thời `Moving Average Cost` (`Tồn > 0` và `Tồn ≤ 0`); đơn cũ giữ nguyên `COGS`.
- **`NTC-05` (Tồn 3 cấp):** `CONFIRMED` khóa `Reserved`, giảm `Available`, cho đặt cọc; chặn bán lố `Available`; hủy nhả `Reserved`.
- **`NTC-06` (Thanh toán & Nợ):** Khách lẻ trả đủ (hỗ trợ đa ví); Khách buôn vượt hạn mức/quá hạn cảnh báo đỏ & duyệt được ngoại lệ.
- **`NTC-07` (In/PDF):** Xuất PDF gửi Zalo & in A4/A5 chuẩn tiếng Việt rõ công nợ và mã VietQR (không hiện mục VAT).
- **`NTC-08` (Gạch nợ):** Thu nợ `FIFO` trừ từ đơn cũ nhất; Trả nợ `A/P` nhiều đợt đối ứng phiếu nhập, đồng bộ Sổ quỹ.
- **`NTC-09` (Kiểm kho):** Kiểm theo vị trí kệ, cân bằng khớp `On-hand` & ghi log điều chỉnh; chặn nếu thực tế `< Reserved`.
- **`NTC-10` (MinIO & Tìm kiếm):** Ảnh trên MinIO hiển thị rõ; tìm kiếm không dấu theo tên/SKU/vị trí `< 1.5s`.
- **`NTC-11` (Sổ quỹ Đa ví):** Tách đúng số dư từng ví (`Tiền mặt`, `Ngân hàng Hộ KD`); chuyển quỹ, rút tiền cá nhân, ship nhập hàng không làm sai P&L.
- **`NTC-12` (P&L & Xuất file):** Tính đúng Lãi ròng (gồm kiểm kho, chia cố định theo doanh thu) Buôn vs Lẻ; xuất `.xlsx`/`.csv` chuẩn font tiếng Việt.
- **`NTC-13` (Trả hàng):** Khách trả hàng hoàn kho theo `cost_price_snapshot` & ưu tiên cấn trừ `A/R`; Trả hàng NCC chặn vượt `Available`, trừ kho & giảm `A/P`/hoàn quỹ.
