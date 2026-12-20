# TÀI LIỆU ĐẶC TẢ CHỨC NĂNG (FSD) — HỆ THỐNG `kiot-lite`

| Thông tin | Chi tiết |
| :--- | :--- |
| **Mã & Phiên bản** | `FSD-QLCH-v1.0` |
| **Tài liệu gốc** | [BRD.md](../01_BRD/BRD.md) (`BRD-QLCH-v1.2 Final`) · [AGENTS.md](../AGENTS.md) |
| **Phạm vi** | Đặc tả đầy đủ quy tắc tính toán, validation, thao tác người dùng, trạng thái và luồng xử lý cho **14 màn hình (`MH-00` .. `MH-13`)** |
| **Đầu ra cho bước sau** | Cơ sở viết `03_SDD` (API/Architecture), `04_Mockup` (UI Desktop/Mobile) và thiết kế CSDL `PostgreSQL` + `MinIO` |

---

## 1. Quy tắc Chức năng Toàn cục (Global Rules)

1. **Xác thực & Phiên làm việc (`VT-01`):** Chỉ 01 tài khoản Chủ cửa hàng duy nhất. Mật khẩu băm bằng BCrypt; sai liên tiếp `5` lần khóa đăng nhập `15 phút`. Phiên dùng HTTP-only Cookie (hoặc JWT an toàn), có tùy chọn *Ghi nhớ đăng nhập* (`30 ngày`).
2. **Chuẩn Số học & Tiền tệ (`NUMERIC`, cấm `float`):**
   - Tiền VNĐ thanh toán, công nợ, doanh thu, chi phí: lưu `NUMERIC(18,0)` hoặc `NUMERIC(18,2)` và làm tròn nguyên đồng VNĐ (`ROUND(x, 0)` half-up) khi chốt tiền phải trả.
   - Hệ số quy đổi ĐVT, số lượng quy đổi cơ sở và Giá vốn bình quân: lưu tối đa 4 chữ số thập phân (`NUMERIC(18,4)` / `NUMERIC(18,2)`).
   - Mọi phân bổ (CK tổng phiếu, phí mua hàng, chi phí cố định `SHARED`): dòng cuối cùng luôn nhận phần dư (`Tổng - Tổng các dòng trước`) để khớp toán học 100%.
3. **Tìm kiếm Tiếng Việt không dấu (`unaccent`):**
   - Áp dụng trên thanh tìm kiếm toàn cục (Header) và các màn hình `MH-02`, `MH-04`, `MH-05`, `MH-06`, `MH-07`, `MH-08`, `MH-09`, `MH-10`.
   - Khớp chuỗi không dấu, không phân biệt hoa thường (`ILIKE '%' || unaccent(keyword) || '%'`). Do cửa hàng chưa dùng máy quét mã vạch, tìm kiếm sản phẩm ưu tiên khớp đồng thời **Tên sản phẩm**, **Mã SKU**, **Vị trí để hàng (`storage_location`)** và **Barcode** (nếu có).
4. **Xử lý Ảnh sản phẩm (MinIO):**
   - Hỗ trợ chọn ảnh từ máy hoặc mở camera điện thoại (`<input type="file" accept="image/*" capture="environment">`).
   - Giới hạn ảnh gốc `<= 5 MB` (`.jpg`, `.jpeg`, `.png`, `.webp`). Hệ thống tự nén ảnh hiển thị (VD: max width `1200px`) và tạo thumbnail (`300x300px`), lưu lên MinIO bucket `Private`; DB chỉ lưu `object_key` & `thumbnail_key`. Frontend tải ảnh qua endpoint nội bộ có kiểm tra đăng nhập (`/api/files/:key`).
5. **Responsive Desktop & Mobile (Ưu tiên thao tác tay không cần scanner):**
   - Desktop (`>= 1024px`): Sidebar trái cố định + Header tìm kiếm & chuông cảnh báo.
   - Mobile (`< 768px`): Sidebar thu vào Drawer/Bottom Nav; các bảng nhiều cột tự chuyển sang dạng Card; vùng bấm nút tối thiểu `44×44 px`; màn hình POS (`MH-05`) chuyển thành 2 Tab (`Giỏ hàng` / `Thanh toán`) với thanh tổng tiền ghim đáy màn hình.
6. **Xử lý Lỗi & Giao dịch Nguyên tử (`Atomic Transaction`):**
   - Mọi hành động chốt trạng thái (`COMPLETED`, `CONFIRMED`, `BALANCED`, `Thu/Chi nợ`, `Trả hàng`) bắt buộc chạy trong 01 Database Transaction, khóa dòng sản phẩm bằng `SELECT ... FOR UPDATE`. Nếu bất kỳ kiểm tra nào thất bại (thiếu tồn `Available`, vượt hạn mức nợ chưa duyệt ngoại lệ, tổng phân bổ lệch...) → rollback toàn bộ và trả thông báo lỗi tiếng Việt cụ thể tại trường/dòng lỗi.

---

## 2. Đặc tả Động cơ Tính toán & Logic Nghiệp vụ

### 2.1. Quy đổi Đa đơn vị & Tồn kho 3 cấp (`BR-03`, `BR-04`)
- Mỗi sản phẩm (`TT-01`) có đúng `1` ĐVT cơ sở (`is_base = TRUE`, `factor = 1`, VD: `Chai`) và `0..N` ĐVT quy đổi (`factor > 0`, VD: `Hộp = 2`, `Thùng = 24`).
- **Quy đổi số lượng:** `base_qty = input_qty × factor`.
- **Tồn kho 3 cấp (luôn tính theo ĐVT cơ sở):**
  - `on_hand_qty`: Tổng tồn vật lý hiện có.
  - `reserved_qty`: Tổng lượng đang bị khóa bởi các đơn bán trạng thái `CONFIRMED`.
  - `available_qty = on_hand_qty - reserved_qty`.
- **Hiển thị gợi nhớ trên UI:** Quy đổi ngược `on_hand_qty` theo ĐVT quy đổi lớn nhất (nếu nguyên dư) kèm tổng ĐVT cơ sở — VD: `43 Chai (1 Thùng + 19 Chai)`.

### 2.2. Thuật toán Tự động Chọn giá Bán Rẻ nhất `MIN` (`BR-05`, `DECISION-01`, `DECISION-02`)
Hàm `resolveUnitPrice(customer_id, product_id, uom_id, qty)` thực thi mỗi khi thêm dòng, đổi khách hàng, đổi ĐVT hoặc đổi số lượng (trừ dòng đã bật cờ `is_manual_price = TRUE`):

1. **Thu thập tập ứng viên giá hợp lệ cho đúng `(product_id, uom_id)`:**
   - `P_retail`: Giá bán lẻ niêm yết của `(product_id, uom_id)` *(bắt buộc tồn tại)*.
   - `P_group`: Giá cố định theo `customer.group_id` cho `(product_id, uom_id)` *(nếu có và `> 0`)*.
   - `P_tiered`: Lọc các quy tắc bậc thang của `(product_id, uom_id)` thỏa `qty >= min_qty` và (`target_group_id IS NULL` hoặc `target_group_id = customer.group_id`). Nếu quy tắc lưu `% giảm`, quy đổi theo `ROUND(P_retail × (1 - discount_pct / 100), 0)`. Lấy mức nhỏ nhất trong các bậc thang thỏa mãn.
   - `P_custom_sku`: Giá cố định riêng trong `customer_custom_prices` cho đúng `(customer_id, product_id, uom_id)` *(nếu có)*.
   - `P_cust_pct`: Nếu `customer.fixed_discount_pct > 0`, lấy giá nền `P_base = COALESCE(P_group, P_retail)` và tính `ROUND(P_base × (1 - fixed_discount_pct / 100), 0)`. *(Không nhân chồng lên `P_tiered` hay `P_custom_sku`)*.
2. **Chọn giá tốt nhất cho khách:**
   - `unit_price = MIN(P_retail, P_group, P_tiered, P_custom_sku, P_cust_pct)` (bỏ qua giá trị `NULL`).
   - Lưu `price_rule_type` tương ứng với mức giá trúng giải (`CUSTOMER_CUSTOM`, `TIERED_QTY`, `GROUP_FIXED`, `RETAIL_BASE`) để hiện nhãn nhỏ ngay dưới ô đơn giá trên POS.
3. **Tính thành tiền dòng & tổng đơn:**
   - `line_discount`: theo VNĐ hoặc `%` dòng (`ROUND(qty × unit_price × pct / 100, 0)`).
   - `line_total = MAX(0, ROUND(qty × unit_price, 0) - line_discount)`.
   - `order_total = MAX(0, SUM(line_total) - order_discount)`. *(Áp dụng giá bán trọn gói, không phát sinh bước tách VAT)*.

### 2.3. Nhập hàng NCC: Chiết khấu 2 tầng, Phân bổ Chi phí & Giá vốn Bình quân (`BR-06`, `BR-07`, `DECISION-06`)
Khi phiếu nhập có `n` dòng hàng (`i = 1..n`) và tổng chiết khấu phiếu `order_discount >= 0`:

1. **Tính tiền hàng sau chiết khấu dòng:**
   - `line_gross_i = ROUND(qty_i × vendor_cost_i, 0)`
   - `line_after_ck_i = MAX(0, line_gross_i - item_discount_i)`
   - `S = SUM(line_after_ck_i)`. (Validate: `order_discount <= S`).
2. **Phân bổ chiết khấu tổng phiếu (`order_discount`) vào từng dòng:**
   - Nếu `S > 0` và `order_discount > 0`:
     - Với `i = 1..n-1`: `alloc_ck_i = ROUND(order_discount × line_after_ck_i / S, 0)`
     - Với `i = n`: `alloc_ck_n = order_discount - SUM_{1..n-1}(alloc_ck_i)`
   - `net_goods_i = MAX(0, line_after_ck_i - alloc_ck_i)`
   - `net_goods_total = SUM(net_goods_i)` → Tiền hàng thuần phải trả NCC.
3. **Phân bổ tổng Chi phí mua hàng (`C_total = SUM(cost_amount)`):**
   - Nếu `allocation_method = 'BY_VALUE'` (mặc định nếu `net_goods_total > 0`):
     - `i = 1..n-1`: `alloc_cost_i = ROUND(C_total × net_goods_i / net_goods_total, 0)`
     - `i = n`: `alloc_cost_n = C_total - SUM_{1..n-1}(alloc_cost_i)`
   - Nếu `allocation_method = 'BY_QUANTITY'` (`Q_base = SUM(base_qty_i)`):
     - `i = 1..n-1`: `alloc_cost_i = ROUND(C_total × base_qty_i / Q_base, 0)`
     - `i = n`: `alloc_cost_n = C_total - SUM_{1..n-1}(alloc_cost_i)`
4. **Đơn giá nhập thực tế & Cập nhật Giá vốn bình quân (`Moving Average Cost`):**
   - `actual_unit_cost_i = ROUND((net_goods_i + alloc_cost_i) / base_qty_i, 2)` *(lưu theo ĐVT cơ sở)*.
   - Khi bấm `Hoàn thành nhập kho`:
     - Nếu `on_hand_old > 0`: `avg_cost_new = ROUND(((on_hand_old × avg_cost_old) + net_goods_i + alloc_cost_i) / (on_hand_old + base_qty_i), 2)`.
     - Nếu `on_hand_old <= 0`: `avg_cost_new = actual_unit_cost_i`.
     - Cộng `on_hand_qty += base_qty_i`, ghi `PURCHASE_IN` vào `inventory_ledger`.
5. **Tách luồng thanh toán NCC vs Bên vận chuyển ngoài:**
   - `supplier_payable = net_goods_total + SUM(costs where paid_to = 'SUPPLIER')`. Phần `paid_now` trả NCC cho phép tách 1 hoặc nhiều ví (sinh `EXPENSE`, `include_in_pnl = FALSE` vì trả tiền nhập hàng/nợ NCC), phần còn lại ghi nợ `A/P`.
   - Với các dòng chi phí `paid_to = 'CARRIER'` (thuê xe/bốc vác trả riêng): **bắt buộc chọn ví thanh toán ngay** trên phiếu nhập; khi hoàn thành nhập kho, tự động sinh `EXPENSE` trừ đúng ví đó với **`include_in_pnl = FALSE`** (tránh tính trùng vào P&L vì đã cộng vào giá vốn).

### 2.4. Thanh toán Kết hợp Nhiều ví, Đặt cọc & Kiểm soát Nợ / Duyệt ngoại lệ (`BR-08`, `BR-09`)
- **Cấu trúc thanh toán (`order_payments`):** Mỗi lần thu tiền (khi cọc ở `CONFIRMED` hoặc thanh toán ở `COMPLETED`) nhận danh sách `[{ fund_account_id, amount }]` (`amount > 0`). Tổng thực thu `paid_this_time = SUM(amount)`. (Nếu khách đưa tiền mặt dư để thối lại, hệ thống hiển thị `Tiền thối lại = cash_tendered - amount_applied_to_cash_wallet`, chỉ ghi vào ví phần thực nhận của đơn).
- **Quy tắc Kiểm tra Công nợ Khách buôn (tại lúc `CONFIRMED` và `COMPLETED`):**
  - Tính `new_debt_on_order = MAX(0, order_total - total_paid_on_order)`.
  - Nếu `new_debt_on_order > 0`:
    - Điều kiện vi phạm 1: `customer.credit_limit > 0` VÀ `(customer.current_debt + new_debt_on_order > customer.credit_limit)`.
    - Điều kiện vi phạm 2: Khách có ≥ 1 đơn `COMPLETED` với `payment_status != 'PAID'` và `due_date < CURRENT_DATE`.
    - Nếu dính 1 trong 2 điều kiện: API trả mã cảnh báo cần duyệt ngoại lệ (hoặc UI hiện banner đỏ + chặn nút lưu thông thường) kèm modal xác nhận **"Chủ shop đồng ý cho lấy tiếp"** (tùy chọn nhập lý do). Nếu chủ shop bấm xác nhận → lưu `is_credit_override = TRUE`, `credit_override_note` và cho phép hoàn tất đơn.
- **Gạch nợ gối đầu `FIFO` (`A/R`):**
  - Tổng thu `R` (có thể từ 1 hoặc nhiều ví) phải `<= SUM(remaining_debt)` của khách.
  - Chế độ `FIFO` (mặc định): Sắp xếp các đơn `COMPLETED` còn nợ theo `order_date ASC, created_at ASC, id ASC`. Lần lượt trừ `alloc = MIN(R_left, order.remaining_debt)` cho tới khi `R_left = 0`.
  - Chế độ `Chọn tay`: Người dùng nhập số tiền phân bổ vào từng đơn, validate `SUM(alloc) == R` và mỗi `alloc <= order.remaining_debt`.
  - Tự động sinh `INCOME` vào `cash_transactions` theo từng ví đã thu (`include_in_pnl = FALSE` vì doanh thu đã ghi lúc bán đơn).
- **Trả nợ NCC (`A/P`):** Chọn ≥ 1 phiếu nhập còn nợ, nhập số tiền chi cho từng phiếu (hỗ trợ trả nhiều đợt), chọn 1 hoặc nhiều ví chi → giảm `remaining_debt` trên phiếu nhập, tự động sinh `EXPENSE` (`include_in_pnl = FALSE`).

### 2.5. Trả hàng Khách (`Sales Return`) & Trả hàng NCC (`Purchase Return`) (`BR-15`, `DECISION-07`)
- **Khách trả hàng (`MH-06`):**
  - Lập từ đơn `COMPLETED` gốc; với mỗi dòng: `0 < return_qty <= (sold_qty - returned_qty_before)`.
  - `return_amount`: mặc định tính theo đơn giá thực tế trên đơn gốc *(sau chiết khấu dòng/phân bổ giảm giá đơn)*.
  - Nhập lại kho (`RETURN_IN`): lấy giá vốn gốc `snap = orig_item.cost_price_snapshot` để tính lại `avg_cost_price` theo công thức Moving Average (`Tồn > 0` trộn đều, `Tồn <= 0` đặt `= snap`).
  - Xử lý tài chính khi hoàn thành (chọn 1 trong 3 hoặc kết hợp):
    1. **Cấn trừ nợ (`OFFSET_AR` — mặc định nếu khách đang nợ):** Ưu tiên trừ vào `remaining_debt` của chính đơn bán gốc trước; nếu dư, tiếp tục trừ `FIFO` vào các đơn nợ cũ khác của khách.
    2. **Giữ làm tiền cấn trừ đơn giao mới (`CUSTOMER_CREDIT`):** Cộng phần tiền chưa trừ hết vào ví cọc/số dư trả trước của khách (`customer.credit_balance`), để khi lên đơn giao mới trên POS chủ shop bấm chọn **"Dùng tiền trả hàng cấn trừ"** thanh toán trực tiếp.
    3. **Hoàn tiền (`REFUND`):** Chi tiền từ 1 hoặc nhiều ví Sổ quỹ (tạo `EXPENSE`, `include_in_pnl = FALSE`).
- **Trả hàng cho NCC (`MH-07` / `MH-09`):**
  - Có thể tạo từ phiếu nhập gốc (validate `return_qty <= imported_qty - returned_qty_before`) hoặc chọn NCC + danh sách SKU tự do.
  - Validate bắt buộc khi hoàn thành: `return_base_qty <= product.available_qty`.
  - Trừ tồn kho `on_hand_qty -= return_base_qty`, ghi `PURCHASE_RETURN_OUT` vào `inventory_ledger`.
  - Tính giá trị vốn xuất kho `cost_out = ROUND(return_base_qty × product.avg_cost_price, 0)`; giữ ổn định `avg_cost_price` của lượng tồn còn lại; nếu giá NCC nhận lại (`return_value`) chênh lệch với `cost_out`, ghi nhận `return_variance = return_value - cost_out` vào báo cáo P&L.
  - Xử lý tài chính: ưu tiên **Giảm trừ nợ `A/P`** của phiếu nhập đối ứng (hoặc FIFO phiếu nhập còn nợ của NCC), phần dư/hoặc nếu đã trả hết thì **Thu tiền hoàn từ NCC** vào ví Sổ quỹ (`INCOME`, `include_in_pnl = FALSE`).

### 2.6. Kiểm kho (`MH-04`) & Báo cáo Lãi/Lỗ Phân khúc (`MH-11`) (`BR-11`, `BR-13`, `DECISION-08`)
- **Kiểm kho:** Cho nhập `actual_qty` theo bất kỳ ĐVT nào của SKU → tự quy đổi `actual_base_qty`. `diff_qty = actual_base_qty - on_hand_qty`; `diff_value = ROUND(diff_qty × avg_cost_price, 0)`. Khi bấm `Hoàn thành & Cân bằng`: nếu `actual_base_qty < reserved_qty` → **chặn tuyệt đối** và liệt kê các đơn đang giữ chỗ; ngược lại cập nhật `on_hand_qty = actual_base_qty` và ghi `ADJUST_IN` / `ADJUST_OUT`.
- **Công thức Báo cáo Lãi/Lỗ (`P&L`) theo kỳ `[from_date, to_date]`:**
  - `Doanh thu bán hàng` = `SUM(sales_orders.order_total)` (`status = COMPLETED`, ghi nhận theo ngày hoàn thành giao hàng `COALESCE(completed_at, order_date)` để đơn giữ hàng giao sang tháng sau không làm lệch sổ tháng trước đã chốt).
  - `Hàng bán bị trả lại` = `SUM(sales_returns.return_amount)` (`status = COMPLETED`).
  - `Doanh thu thuần (Net_Rev)` = `Doanh thu bán hàng - Hàng bán bị trả lại`.
  - `COGS thuần` = `SUM(sales_order_items.base_qty × cost_price_snapshot)` − `SUM(sales_return_items.base_qty × orig_cost_snapshot)`.
  - `Lãi gộp (Gross_Profit)` = `Net_Rev - COGS thuần`.
  - `Chi phí trực tiếp phân khúc`: `SUM(cash_transactions.amount)` (`EXPENSE`, `include_in_pnl = TRUE`, `segment_scope IN ('RETAIL', 'WHOLESALE')`).
  - `Chi phí cố định dùng chung (Shared_Exp)`: `SUM(cash_transactions.amount)` (`EXPENSE`, `include_in_pnl = TRUE`, `segment_scope = 'SHARED'`).
  - `Chênh lệch kiểm kho & trả NCC (Stock_Adj)`: `SUM(stock_take_items.diff_value)` (`BALANCED` trong kỳ) `+ SUM(purchase_returns.return_variance)` *(âm là hao hụt trừ lãi, dương là dư thừa cộng lãi)*.
  - **`Lãi ròng thực tế toàn tiệm`** = `Gross_Profit - Direct_Retail - Direct_Wholesale - Shared_Exp + Stock_Adj`.
  - **Phân bổ cho Buôn vs Lẻ (`Net_Rev_Total = Net_Rev_Retail + Net_Rev_Wholesale`):**
    - Nếu `Net_Rev_Total > 0`:
      - `Shared_Retail = ROUND(Shared_Exp × Net_Rev_Retail / Net_Rev_Total, 0)`; `Shared_Wholesale = Shared_Exp - Shared_Retail`.
      - `Stock_Adj_Retail = ROUND(Stock_Adj × Net_Rev_Retail / Net_Rev_Total, 0)`; `Stock_Adj_Wholesale = Stock_Adj - Stock_Adj_Retail`.
    - `Lãi ròng Khách lẻ` = `Gross_Profit_Retail - Direct_Retail - Shared_Retail + Stock_Adj_Retail`.
    - `Lãi ròng Khách buôn` = `Gross_Profit_Wholesale - Direct_Wholesale - Shared_Wholesale + Stock_Adj_Wholesale`.
    - Hiển thị thêm breakdown chi tiết nhóm Buôn (*Thợ/Gara*, *Đại lý cấp 1*, *Sỉ lớn*) ở mức Doanh thu, COGS, Lãi gộp, `% Biên lãi`.

---

## 3. Đặc tả Chi tiết 14 Màn hình (`MH-00` .. `MH-13`)

### `MH-00` — Đăng nhập (`/login`)
- **UI & Input:** Form trung tâm gồm `Tên đăng nhập` (bắt buộc), `Mật khẩu` (có nút hiện/ẩn), checkbox `Ghi nhớ đăng nhập`, nút `Đăng nhập`.
- **Logic & Validation:** Kiểm tra mật khẩu BCrypt. Sai `< 5` lần báo số lần còn lại; sai lần `5` khóa tài khoản `15 phút` và đếm ngược trên màn hình. Đăng nhập thành công chuyển thẳng `/dashboard` (hoặc `/pos` nếu đang mở từ shortcut POS).

### `MH-01` — Tổng quan Cửa hàng (`/dashboard`)
- **Khối 1 — 4 Thẻ KPI:** (1) Doanh thu thuần hôm nay (tách phụ Lẻ / Buôn + `%` so với hôm qua), (2) Lãi gộp ước tính hôm nay, (3) Tổng nợ Phải thu `A/R` (kèm số tiền quá hạn màu đỏ), (4) Tổng nợ Phải trả `A/P` (kèm số tiền sắp đến/quá hạn).
- **Khối 2 — Thẻ số dư Sổ quỹ:** Các thẻ ví đang dùng (`Tiền mặt tại quầy`, `Ngân hàng Hộ KD`) + `Tổng quỹ`. Click vào thẻ chuyển sang `/cashbook?accountId=...`.
- **Khối 3 — Biểu đồ (Lọc: `7 ngày` / `Tháng này` / `Quý này`):** Biểu đồ Doanh thu vs Lãi gộp vs Chi phí P&L theo ngày; Biểu đồ so sánh tỷ trọng Doanh thu & Lãi gộp **Khách buôn vs Khách lẻ**.
- **Khối 4 — 3 Tab Cảnh báo Hành động nhanh:**
  - *Tab 1 (Kho):* SKU có `available_qty <= min_stock` (màu đỏ/cam) và `on_hand_qty >= max_stock` (màu xanh dương) + nút `Nhập hàng`.
  - *Tab 2 (Nợ khách quá hạn/chạm hạn mức):* Tên khách, nợ hiện tại, số ngày quá hạn + nút `Thu nợ`.
  - *Tab 3 (Nợ NCC đến/quá hạn):* Mã phiếu nhập, NCC, ngày đến hạn, còn nợ + nút `Trả nợ`.

### `MH-02` — Danh sách Sản phẩm (`/products`)
- **Tìm kiếm & Lọc:** Ô search tiếng Việt không dấu (Tên, SKU, Barcode, Vị trí kệ); Lọc theo Nhóm hàng, Tình trạng tồn (`Tất cả`, `Dưới Min-Stock`, `Vượt Max-Stock`, `Hết khả dụng`, `Đang giữ chỗ`), Trạng thái (`Đang bán`, `Ngừng bán`).
- **Bảng dữ liệu & Thao tác:**
  - Cột: Thumbnail `48×48px` (click xem ảnh lớn), Mã SKU + Tên hàng, Vị trí kệ, ĐVT cơ sở & tóm tắt quy đổi, Giá vốn BQ (chỉ đọc), Giá bán niêm yết (hover/mở rộng xem nhanh giá Thợ/Đại lý/Sỉ lớn), Tồn thực tế (`On-hand` + gợi nhớ Thùng/Chai), Giữ chỗ (`Reserved` — click mở popup các đơn `CONFIRMED` đang giữ hàng), Tồn khả dụng (`Available` — tô đỏ nếu `<= Min-Stock`), Hành động (`Sửa`, `Nhân bản`, `Ngừng bán` / `Kích hoạt lại`).
  - Nút góc phải: `+ Thêm sản phẩm`, `Xuất Excel (.xlsx)`.
- **Ràng buộc:** Nút `Ngừng bán` chuyển `status = INACTIVE` (không xóa cứng nếu đã phát sinh giao dịch theo `BR-01`).

### `MH-03` — Thêm & Chỉnh sửa Sản phẩm (`/products/create`, `/products/:id`)
- **Tab 1 — Thông tin chung & Ảnh:**
  - Trường: `Mã SKU` (tự sinh `SP-xxxx` nếu bỏ trống, kiểm tra trùng), `Tên sản phẩm*`, `Nhóm hàng`, `Vị trí để hàng` (autocomplete từ các vị trí đã dùng), `Min-Stock`, `Max-Stock`, `Mô tả`.
  - **Upload nhiều ảnh:** Kéo thả hoặc chụp từ điện thoại (`<= 5MB/ảnh`), chọn 1 ảnh làm `Ảnh đại diện`, xóa ảnh.
  - **Khởi tạo mặc định:** Sản phẩm mới bắt đầu với tồn kho `= 0`, giá vốn `= 0` (không nhập tồn kho ban đầu trên màn tạo sản phẩm; tồn kho và giá vốn tự động cập nhật khi lập Phiếu nhập hàng `MH-07` hoặc Kiểm kho `MH-04`).
- **Tab 2 — Đơn vị tính & Quy đổi (`Multi-UOM`):**
  - `ĐVT cơ sở*` (mặc định `factor = 1`). **Khóa đổi ĐVT cơ sở** nếu SKU đã có phát sinh giao dịch.
  - Bảng thêm nhiều ĐVT quy đổi: `Tên ĐVT*`, `Hệ số quy đổi (> 0)*`, `Barcode riêng` (optional), checkbox `Cho phép bán`, checkbox `Mặc định khi nhập`. Validate không trùng tên ĐVT trên cùng SKU.
- **Tab 3 — Đa bảng giá (Cấu hình theo từng ĐVT):**
  - *Bảng A (Giá theo Nhóm khách & ĐVT):* Dòng = các ĐVT (`Chai`, `Hộp`, `Thùng`); 4 cột = `Giá lẻ B2C*`, `Giá Thợ/Gara`, `Giá Đại lý C1`, `Giá Sỉ lớn`.
  - *Bảng B (Bảng giá bậc thang SL theo ĐVT):* Nút `+ Thêm mốc` với các trường `ĐVT áp dụng*`, `Từ số lượng >=*`, `Tên mức giá`, `Loại (Đơn giá / % giảm)`, `Giá trị*`, `Phạm vi nhóm khách` (Tất cả hoặc chọn nhóm). Validate trên cùng `(ĐVT, nhóm)` không trùng mốc `min_qty`.

### `MH-04` — Kiểm kho & Điều chỉnh Tồn (`/inventory/stock-takes`)
- **Danh sách Phiếu kiểm:** Mã phiếu (`KK-...`), Ngày kiểm, Phạm vi (`Toàn kho` / `Theo vị trí` / `Tùy chọn`), Tổng SL lệch, Tổng giá trị lệch, Trạng thái (`Đang kiểm`, `Đã cân bằng`, `Đã hủy`), nút `+ Tạo phiếu kiểm kho`.
- **Chi tiết / Tạo Phiếu kiểm:**
  - Chọn phạm vi: `Toàn kho`, `Theo Vị trí kệ` (VD: lọc đúng `Kệ A1`), hoặc chọn từng SKU. Nút `Tải danh sách hàng`.
  - Bảng kiểm đếm: Ảnh, SKU, Tên, Vị trí, ĐVT nhập đếm (cho chọn `Thùng`/`Hộp`/`Chai`), `Tồn phần mềm (On-hand)`, `SL thực tế đếm được*`, `Chênh lệch` (tự tính theo ĐVT cơ sở), `Giá trị lệch`, `Ghi chú lý do`.
  - Nút: `Lưu tạm (DRAFT)` | `Hoàn thành & Cân bằng kho (BALANCED)` | `Hủy phiếu`.
  - Validation: Chặn cân bằng nếu có bất kỳ SKU nào có `actual_base_qty < reserved_qty`.

### `MH-05` — Bán hàng POS & Xuất Hóa đơn (`/pos`)
- **Bố cục 2 cột trên Desktop / 2 Tab + Sticky Footer trên Mobile:**
  - **Khối Chọn hàng (Trái):**
    - Thanh tìm kiếm nhanh không dấu (Tên SP, SKU, Vị trí kệ, Barcode). Dropdown gợi ý hiện: `Thumbnail + Tên + Vị trí + Tồn khả dụng + Giá áp dụng theo khách đang chọn`. Nếu `available_qty <= 0`, làm mờ dòng & hiện badge `Hết khả dụng`.
    - Bảng dòng hàng: Tên & Vị trí, **Dropdown ĐVT bán** (chỉ hiện các ĐVT bật `Cho phép bán`), Bộ đếm SL (`-` / ô nhập / `+`), Đơn giá (tự chạy hàm `resolveUnitPrice` lấy giá `MIN`, kèm tag nguồn giá như *Giá riêng*, *Bậc thang*, *Giá thợ*, *Niêm yết*; cho sửa tay), Chiết khấu dòng (`VNĐ` hoặc `%`), Thành tiền, nút Xóa.
    - Nút bật nhanh `Quét mã vạch` chỉ hiển thị như tùy chọn nếu sau này tiệm cắm scanner.
  - **Khối Khách hàng & Thanh toán (Phải):**
    - **Tìm & chọn khách hàng** nhanh tiếng Việt không dấu theo Tên / SĐT / Mã khách hàng (mặc định `Khách lẻ B2C`), nút `+` mở modal thêm nhanh khách.
    - Khi chọn Khách buôn: hiện thẻ **Nhóm khách**, **`Nợ hiện tại / Hạn mức`**, **Số dư cấn trừ trả hàng (`credit_balance`)** (nếu `> 0`), và **Banner cảnh báo đỏ** nếu khách đang quá hạn hoặc sắp/đã vượt hạn mức.
    - Tổng kết: Tổng tiền hàng, Chiết khấu toàn đơn (`VNĐ` hoặc `%`), Cấn trừ từ tiền trả hàng (`nếu chọn`), **Khách cần trả**.
    - **Khối Thanh toán Đa ví:**
      - Mặc định hiển thị 1 dòng: Chọn ví (`Tiền mặt tại quầy`, `Ngân hàng Hộ KD`) + Ô nhập số tiền + nút chuyển chế độ **`Trả đủ`** / **`Ghi nợ`** (khi chọn `Ghi nợ`, nút sáng nổi bật và cho nhập số tiền khách đã nộp trước vào ô tiền để tự trừ ra phần còn thiếu ghi nợ).
      - Nút **`+ Thêm ví thanh toán`** để tách thanh toán (VD: 500k Tiền mặt + 500k Bank).
      - Nếu có dòng ví Tiền mặt: ô phụ `Tiền khách đưa` → tự tính `Tiền thối lại`.
      - Nếu là Khách buôn và `Còn thiếu > 0`: hiện ô `Ngày hẹn trả nợ` (mặc định `Hôm nay + default_payment_days`).
    - **3 Nút hành động:**
      - `Lưu nháp (DRAFT)` — không giữ tồn, không ghi quỹ/nợ.
      - `Xác nhận giữ hàng (CONFIRMED)` — khóa `Reserved`, ghi nhận tiền đặt cọc nếu `paid > 0`, kiểm tra hạn mức nợ.
      - `Hoàn thành & Xuất hóa đơn (COMPLETED)` — trừ tồn kho, chốt `COGS`, ghi Sổ quỹ/nợ `A/R`, mở Modal In/PDF.
    - **Xử lý Ngoại lệ Hạn mức/Quá hạn:** Nếu vi phạm `BR-08`, hiện modal cảnh báo đỏ nêu rõ số nợ vượt/số ngày quá hạn; nút chính là `Quay lại thu thêm tiền`, nút phụ là **`Chủ shop đồng ý cho lấy tiếp`** (bắt buộc tick xác nhận + nhập ghi chú nếu muốn).
- **Modal Xem trước, Tải PDF & In Hóa đơn:**
  - Cho chuyển mẫu `A4`, `A5` (mặc định cho máy in văn phòng & PDF Zalo) và `K80` (dự phòng); checkbox tùy chọn `Hiện công nợ cũ & mới trên bill` (cho khách buôn) và `Hiện mã VietQR thanh toán`.
  - Nút: **`Tải file PDF (Gửi Zalo)`** | **`In ngay`**.

### `MH-06` — Danh sách Đơn hàng & Khách Trả hàng (`/orders`)
- **Bộ lọc:** Từ khóa (Mã đơn, Tên/SĐT khách), Nhóm khách, Trạng thái đơn (`DRAFT`/`CONFIRMED`/`COMPLETED`/`CANCELLED`), Trạng thái thanh toán (`PAID`/`PARTIAL`/`UNPAID`/`Quá hạn`), Khoảng ngày.
- **Chi tiết đơn & Thao tác:**
  - Xem danh sách dòng hàng (hiển thị `COGS` & `Lãi gộp ước tính` riêng cho chủ shop), danh sách các lần thu tiền/đặt cọc theo ví, vết duyệt ngoại lệ nợ (`nếu có`).
  - Nút theo trạng thái:
    - `DRAFT`: `Sửa tại POS`, `Xác nhận giữ hàng`, `Hoàn thành`, `Hủy đơn`.
    - `CONFIRMED`: `Thu thêm cọc`, `Xuất kho Hoàn thành` (mở chọn thanh toán nốt phần còn lại), `Hủy giữ hàng` (nếu đã thu cọc thì chọn ví hoàn trả cọc).
    - `COMPLETED`: `Tải PDF / In lại`, `Thu nợ đơn này`, **`Khách trả hàng`**.
- **Modal / Trang Khách trả hàng (`Sales Return`):** Tải các dòng của đơn gốc (hiện `Đã mua` / `Đã trả` / `Còn trả tối đa`), nhập SL trả, chọn hình thức hoàn (`Cấn trừ nợ A/R` / `Giữ cấn trừ đơn mới` / `Hoàn tiền từ ví Sổ quỹ`) → bấm `Hoàn thành Trả hàng`.

### `MH-07` — Nhập hàng & Trả hàng Nhà cung cấp (`/purchases`)
- **2 Tab chính:** `Phiếu nhập kho (PN-...)` và `Phiếu trả hàng NCC (TN-...)`.
- **Form Tạo / Chi tiết Phiếu nhập kho:**
  - *Thông tin chung:* Chọn NCC*, Ngày nhập*, Kỳ hạn thanh toán (`Payment Terms`, tự tính `Ngày đến hạn`), Ghi chú.
  - *Bảng dòng hàng nhập:* Chọn SKU*, ĐVT nhập*, SL nhập*, `Vendor Cost*`, `Chiết khấu dòng (VNĐ hoặc %)`. Các cột tự tính read-only: `SL quy đổi cơ sở`, `Phí mua hàng phân bổ`, **`Giá vốn cuối cùng`** *(tự động tính sau CK dòng, phân bổ CK tổng phiếu & chi phí mua hàng)*.
  - *Chiết khấu tổng phiếu:* Ô `Chiết khấu toàn phiếu (VNĐ hoặc %)` — phân bổ tỷ lệ theo giá trị trước khi chia phí ship.
  - *Khối Chi phí mua hàng:* Bảng thêm dòng chi phí (`Loại chi phí`, `Số tiền*`, `Bên nhận`: `Trả cùng NCC` hoặc `Trả riêng nhà xe/bốc vác`). Nếu chọn `Trả riêng nhà xe/bốc vác`, **bắt buộc chọn `Ví chi tiền` ngay trên dòng/khối này** (`include_in_pnl = FALSE`); nếu chọn **`Trả cùng NCC`**, khung Tổng kết bên phải sẽ tự động tạo dòng **`Phí chênh lệch (... — trả cùng NCC)`**, cộng vào `Tổng phải trả NCC` và phân bổ vào Giá vốn hàng nhập. Chọn tiêu chí phân bổ: `Theo giá trị` (mặc định) hoặc `Theo số lượng`.
  - *Khối Thanh toán NCC:* Hiện `Tổng phải trả NCC`, nhập `Trả ngay NCC` (hỗ trợ tách nhiều ví), hiển thị `Còn nợ NCC`.
  - *Nút:* `Lưu nháp` | `Hoàn thành nhập kho` | `Tạo phiếu trả hàng NCC` (với phiếu đã `COMPLETED`).
- **Form Tạo / Chi tiết Phiếu trả hàng NCC:** Chọn NCC (hoặc nạp từ phiếu nhập gốc), chọn SKU, ĐVT trả, SL trả (check `<= Available`), Đơn giá NCC nhận lại, hình thức xử lý tiền (`Trừ thẳng nợ A/P` hoặc `Thu hoàn tiền về ví`) → bấm `Hoàn thành trả NCC`.

### `MH-08` — Khách hàng & Quản lý Công nợ Phải thu (`/customers`)
- **Danh sách:** Tìm theo tên/SĐT; Lọc theo 4 nhóm khách & Tình trạng nợ (`Tất cả`, `Đang nợ`, `Quá hạn`, `Vượt hạn mức`). *(Không có chức năng nhập nợ cũ trước Go-live theo `DECISION-09`)*.
- **Chi tiết Khách hàng (4 Tab):**
  - *Tab 1 (Hồ sơ & Hạn mức):* Tên*, SĐT*, Nhóm khách*, Địa chỉ, `Hạn mức nợ tối đa (Credit Limit)`, `Kỳ hạn nợ mặc định (ngày)`.
  - *Tab 2 (Chính sách giá riêng):* Ô `% Chiết khấu cố định` (áp dụng toàn bộ hàng, chọn `MIN` với các chính sách khác không cộng chồng) + Bảng `Đơn giá riêng` gán đích danh `(SKU + ĐVT -> Đơn giá riêng)`.
  - *Tab 3 (Sổ nợ A/R & Đơn hàng):* Hiện `Tổng nợ hiện tại`, `Nợ quá hạn`, `Tiền cấn trừ trả hàng đang có`; bảng các đơn hàng (có nút **`+ Thu nợ / Gạch nợ`**).
  - *Tab 4 (Lịch sử Thanh toán & Trả hàng):* Nhật ký các đợt thu nợ và chi tiết phân bổ vào từng hóa đơn.
- **Modal Thu nợ gối đầu (`A/R`):** Nhập `Số tiền thực thu*`, chọn 1 hoặc nhiều `Ví nhận tiền`, chọn chế độ **`Gạch nợ gối đầu tự động (FIFO)`** (mặc định) hoặc **`Chọn đơn thủ công`**, xem trước bảng nợ mới của từng đơn → `Xác nhận thu nợ`.

### `MH-09` — Nhà cung cấp, Trả nợ `A/P` & Trả hàng NCC (`/suppliers`)
- **Danh sách:** Tìm theo tên/SĐT; Lọc `Đang nợ`, `Sắp đến hạn (<= 2 ngày)` (mặc định báo trước `2 ngày`, cấu hình tại Cài đặt cửa hàng), `Quá hạn`. Hiện Tổng nhập, Nợ phải trả hiện tại, Số phiếu sắp/quá hạn.
- **Chi tiết NCC:** Thông tin liên hệ, số tài khoản ngân hàng NCC; Sổ phụ từng phiếu nhập còn nợ (`Tổng phải trả`, `Đã trả`, `Còn nợ`, `Ngày đến hạn`); nút **`Trả nợ`** (mở modal nhập số tiền chi cho từng phiếu nhập, hỗ trợ trả nhiều đợt + chọn 1 hoặc nhiều ví chi); nút **`+ Trả hàng NCC`**.

### `MH-10` — Sổ quỹ Thu – Chi Đa tài khoản (`/cashbook`)
- **Khối trên cùng:** Thẻ số dư từng ví (`Tiền mặt tại quầy`, `Ngân hàng Hộ KD` + ví thêm mới) hiện `Tồn đầu kỳ + Tổng thu - Tổng chi = Số dư hiện tại`.
- **Nhật ký Thu – Chi:** Thanh lọc gọn 1 hàng chính trên desktop (**Tìm kiếm** + **Ví tiền** + **Loại phiếu** + **Mốc ngày nhanh**: `Mọi ngày`/`Hôm nay`/`7 ngày qua`/`Tháng này`/`Tùy chọn ngày` + nút **`Lọc thêm`** và `Xóa lọc`); bấm **`Lọc thêm`** để mở các bộ lọc phụ (**Nguồn tạo**, **Danh mục chi phí**, **Tính Lãi/Lỗ**, **Từ ngày → Đến ngày**). Bảng hiện Mã phiếu (`PT-...`/`PC-...`), Thời gian, Ví, Số tiền (`+`/`-`), Cờ `Tính vào P&L`, Link chứng từ gốc, Số dư sau giao dịch.
- **3 Nút thao tác thủ công:**
  - `+ Lập Phiếu chi`: Chọn Ví*, Số tiền*, Ngày*, Danh mục chi phí* (`Ship nội thành`, `Đóng gói`, `Mặt bằng`, `Điện nước`, `Rút tiền cá nhân`, ...), checkbox **`Tính vào chi phí vận hành (P&L)`** (tự động tích cho chi phí kinh doanh, tự bỏ tích cho `Rút tiền cá nhân`), `Phạm vi phân khúc` (`Dùng chung SHARED` / `Khách lẻ RETAIL` / `Khách buôn WHOLESALE`), Ghi chú.
  - `+ Lập Phiếu thu`: Thu khác ngoài bán hàng (tùy chọn tính P&L).
  - `Chuyển quỹ nội bộ`: Chọn `Ví nguồn*`, `Ví đích*` (khác ví nguồn), `Số tiền*`, `Ghi chú` → sinh cặp giao dịch `TRANSFER_OUT` và `TRANSFER_IN` (`include_in_pnl = FALSE`).
- **Quy tắc Bất biến:** Giao dịch Sổ quỹ đã ghi nhận không được sửa số tiền hay xóa; nếu lập nhầm phiếu thủ công, bấm **`Hủy / Tạo phiếu đảo ngược`**.

### `MH-11` — Báo cáo Lãi/Lỗ thực tế & Phân tích Buôn vs Lẻ (`/reports/pnl`)
- **Thanh công cụ:** Chọn nhanh kỳ báo cáo (`Hôm nay`, `7 ngày`, `Tháng này`, `Quý này`, `Năm nay`, `Tùy chọn`) + Nút **`Xuất Excel (.xlsx)`** & **`Xuất CSV`**.
- **Khối 1 — Bảng Báo cáo Lãi/Lỗ Tổng hợp (`P&L`):** Trình bày từng dòng đúng công thức Mục 2.6 (`Doanh thu bán hàng`, `(-) Khách trả hàng`, `(=) Doanh thu thuần`, `(-) Giá vốn COGS`, `(=) Lãi gộp & % Biên`, `(-) Chi phí vận hành theo từng hạng mục`, `(+/-) Chênh lệch kiểm kho & trả NCC`, `(=) Lãi ròng thực tế`).
- **Khối 2 — So sánh Hiệu quả Khách buôn vs Khách lẻ:**
  - Bảng đối chiếu + Biểu đồ cột song song giữa **Khách lẻ (B2C)** và **Khách buôn** (mở rộng cấp 2 xem *Thợ/Gara*, *Đại lý cấp 1*, *Sỉ lớn*): Số đơn, Doanh thu thuần, Giá vốn, Lãi gộp, `% Biên lãi`, Chi phí trực tiếp phân khúc, **Chi phí cố định `SHARED` chia theo tỷ lệ doanh thu**, Chênh lệch kiểm kho phân bổ, **Lãi ròng thực tế**.
  - Thẻ tóm tắt kết luận tự động: *"Phân khúc đang tạo Lãi ròng thực tế cao hơn trong kỳ: ... (chiếm ...% tổng lãi ròng)"*.

### `MH-12` — Báo cáo Kho & Tuổi nợ (`/reports/other`)
- **Tab 1 — Xuất – Nhập – Tồn & Giá trị kho:** Lọc kỳ + Nhóm hàng + Vị trí kệ. Cột: SKU, Tên, Vị trí, ĐVT cơ sở, Tồn đầu kỳ, Nhập trong kỳ, Xuất trong kỳ (bán + trả NCC + hủy), Điều chỉnh kiểm kho, Tồn cuối kỳ (`On-hand`), Giá vốn BQ cuối kỳ, **Tổng giá trị tồn kho**.
- **Tab 2 — Tuổi nợ Phải thu (`A/R`) & Phải trả (`A/P`):** Chuyển đổi xem `Nợ Khách hàng` hoặc `Nợ Nhà cung cấp`; phân nhóm cột tuổi nợ: `Trong hạn`, `Quá 1–15 ngày`, `Quá 16–30 ngày`, `Quá > 30 ngày`, `Tổng nợ`.
- Mọi tab đều có nút **`Xuất Excel (.xlsx)`** và **`Xuất CSV`**.

### `MH-13` — Cài đặt Cửa hàng (`/settings`)
- **Tab 1 — Tài khoản Admin (`VT-01`):** Sửa tên hiển thị, SĐT và đổi mật khẩu tài khoản Chủ shop duy nhất.
- **Tab 2 — Danh mục dùng chung:** Quản lý `Nhóm hàng`, `Vị trí kệ kho`, `ĐVT mẫu`, `Danh mục chi phí cửa hàng` (kèm mặc định `include_in_pnl` & `segment_scope`), `Loại phí mua hàng`, `Nhóm khách hàng` (hạn mức & kỳ hạn mặc định), `Ngân hàng VietQR`.
- **Tab 3 — Ví tiền Sổ quỹ:** Xem/thêm/sửa tên, số tài khoản và **Số dư đầu kỳ** các ví (`CASH`, `BUSINESS_BANK`, `E_WALLET`), hoặc chuyển `INACTIVE` ví không dùng nữa (không xóa cứng nếu đã có giao dịch).
- **Tab 4 — Cửa hàng, Mẫu in & VietQR:** Tên shop, SĐT, Địa chỉ, Logo (upload lên MinIO), Khổ in mặc định (`A4`, `A5`, `K80`), Lời cảm ơn cuối bill, Cấu hình tài khoản nhận **VietQR** (Ngân hàng, Số TK, Tên chủ TK).
- **Tab 5 — Sao lưu dữ liệu:** Nút **`Tải bản sao lưu về máy`** (tạo gói `.tar.gz` đồng bộ PostgreSQL + MinIO theo luồng stream), hiển thị trạng thái bản sao lưu gần nhất (thời gian, dung lượng, số ảnh và cảnh báo nếu tạo lúc kho ảnh chưa sẵn sàng) và nút **`Phục hồi từ tệp đã lưu`** có hộp thoại xác nhận + tự chụp dự phòng rollback.
- **Tab 6 — Hướng dẫn sử dụng:** Tài liệu hướng dẫn thao tác tích hợp ngay trong app (`/settings?tab=guide` hoặc toàn màn hình `/settings/guide`, `/guide`) kèm nút tải bản PDF (`/api/v1/guide/pdf`).

---

## 4. Đặc tả Đầu ra In ấn, PDF Zalo & Xuất Bảng tính

### 4.1. Mẫu Hóa đơn Bán hàng (`A4 / A5` — PDF Zalo & In giấy)
- **Header:** Logo (nếu có), Tên cửa hàng, SĐT, Địa chỉ, Mã đơn (`DH-...`), Ngày giờ lập, Nhãn trạng thái (`ĐÃ THANH TOÁN` / `CÒN NỢ` / `GIỮ HÀNG`).
- **Thông tin khách:** Tên khách, SĐT, Địa chỉ.
- **Bảng chi tiết hàng hóa:** `STT | Tên hàng | ĐVT | SL | Đơn giá | Chiết khấu | Thành tiền` *(hiển thị đúng đơn giá theo cấp/bậc thang đã áp cho khách)*.
- **Tổng kết & Thanh toán:** Tổng tiền hàng, Chiết khấu đơn, **Tổng thanh toán**, Chi tiết đã thanh toán theo từng ví (VD: *Tiền mặt: 500.000đ; Chuyển khoản: 500.000đ*), Còn nợ đơn này, *(tùy chọn bật)* Nợ cũ + Tổng nợ hiện tại, Mã **VietQR** (tự động nhúng số tiền cần trả/còn thiếu nếu có), Chữ ký & Lời cảm ơn.
- **Xuất PDF:** Sinh trực tiếp định dạng `.pdf` chuẩn khổ A4/A5 tên file `HoaDon_<MaDon>_<TenKhach>.pdf` tối ưu để nhấn tải và gửi qua Zalo trên cả điện thoại lẫn máy tính.

### 4.2. Chuẩn Xuất Excel (`.xlsx`) & CSV (`.csv`)
- Encoding: `.csv` bắt buộc có `UTF-8 BOM (\uFEFF)` để mở trực tiếp trên Microsoft Excel không bị lỗi font tiếng Việt.
- `.xlsx`: Có dòng tiêu đề báo cáo + khoảng ngày lọc ở đầu sheet, header in đậm, tự động căn độ rộng cột, cột tiền tệ/số lượng định dạng số `#,##0` (không xuất thành chuỗi text có chữ `"đ"` để chủ shop sum/lọc được trên Excel), có dòng `Tổng cộng` ở cuối bảng.

---

## 5. Ma trận Phủ Nghiệp vụ `BRD -> FSD`

| Nhóm BRD | Phạm vi đã đặc tả trong `FSD.md` |
| :--- | :--- |
| **`YCNV-01..05` (`SM-01`)** | Mục 2.2 (áp giá `MIN` theo ĐVT), Mục 3 (`MH-02`, `MH-03`, `MH-05`, `MH-08`), Mục 4.1 (PDF Zalo & A4/A5). |
| **`YCNV-06..10, 34` (`SM-02`)** | Mục 2.3 (CK dòng & tổng phiếu, phân bổ ship, ship ngoài trả ngay `include_in_pnl = FALSE`, Moving Average), Mục 2.4 (`A/P`), Mục 2.5 (`Purchase Return`), Mục 3 (`MH-07`, `MH-09`). |
| **`YCNV-11..17` (`SM-03`)** | Mục 2.1, 2.2, 2.4 (đa ví, đặt cọc `CONFIRMED`, duyệt ngoại lệ nợ, `FIFO`), Mục 2.5 (`Sales Return` cấn trừ nợ), Mục 3 (`MH-05`, `MH-06`, `MH-08`). |
| **`YCNV-18..22` (`SM-04`)** | Mục 1.3–1.4 (`unaccent`, MinIO), Mục 2.1 (Multi-UOM, tồn 3 cấp), Mục 2.6 (Kiểm kho), Mục 3 (`MH-02`, `MH-03`, `MH-04`). |
| **`YCNV-23..25` (`SM-05`)** | Mục 2.3–2.5 (tự động sinh thu/chi chuẩn `include_in_pnl`), Mục 3 (`MH-10`, `MH-13`). |
| **`YCNV-26..30` (`SM-06`)** | Mục 2.6 (`P&L` chia chi phí cố định theo doanh thu + kiểm kho), Mục 3 (`MH-01`, `MH-11`, `MH-12`), Mục 4.2 (`.xlsx`/`.csv`). |
| **`YCNV-31..33` (`SM-07`)** | Mục 1 (`VT-01`, `unaccent`, MinIO, Responsive), Mục 3 (`MH-00`, `MH-13`). |
