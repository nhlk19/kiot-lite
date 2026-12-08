# Hướng dẫn Sử dụng & Kiểm thử Toàn bộ Phần mềm Bán hàng Cửa hàng (`kiot`)

> Tài liệu này được viết theo ngôn ngữ bán hàng hằng ngày kèm ví dụ số tiền thực tế đang có sẵn trong bản chạy thử, giúp Chủ cửa hàng và người kiểm thử bấm đi hết toàn bộ các công việc từ mở quầy sáng đến chốt sổ cuối ngày.

---

## Thông tin bắt đầu nhanh
- **Trang mở đầu (Bản đồ tất cả màn hình):** Mở file `index.html` trong thư mục `04_Mockup/` bằng trình duyệt Chrome hoặc Microsoft Edge.
- **Tài khoản đăng nhập duy nhất của Chủ cửa hàng:**
  - Tên đăng nhập: **`admin`**
  - Mật khẩu: **`123456`**
- **Làm sao để đưa số liệu về ban đầu khi test xong?**
  - Vào mục **Cài đặt** (trên thanh menu trên cùng) → bấm nút **`Khôi phục dữ liệu mẫu`** (góc trên bên phải) → xác nhận. Tất cả hàng hóa, đơn hàng, tiền ví và mật khẩu sẽ quay lại như lúc mới mở.

---

## 1. Đăng nhập, Khóa bảo vệ & Sửa thông tin Chủ cửa hàng
- **Mục tiêu:** Đảm bảo chỉ có Chủ cửa hàng vào được phần mềm, tự khóa khi có người dò mật khẩu và đổi tên/mật khẩu dễ dàng.
- **Cách thao tác & kiểm tra:**
  1. Mở màn **Đăng nhập** (`00_Login/login.html`).
  2. Thử nhập sai mật khẩu liên tiếp **5 lần** (ví dụ gõ `111111`): phần mềm sẽ rung báo lỗi và **tạm khóa 15 phút**. Sau đó bấm nút **`Mở khóa (Demo)`** để thử tiếp.
  3. Nhập lại **`admin` / `123456`**:
     - Bấm **`Đăng nhập`** → tự chuyển sang màn **Tổng quan**.
     - Hoặc quay lại bấm **`Đăng nhập & Mở thẳng Quầy POS →`** → vào thẳng quầy tính tiền luôn để bán nhanh.
  4. Nhìn góc trên bên phải bấm vào tên **`Chủ cửa hàng`** → chọn **Tài khoản Admin**:
     - Sửa Tên hiển thị (ví dụ: `Anh Dũng`) → bấm **`Lưu thông tin Admin`** → chữ trên thanh tiêu đề đổi ngay lập tức.
     - Thử đổi mật khẩu mới (ít nhất 6 ký tự) → bấm **Đăng xuất** → đăng nhập lại bằng mật khẩu mới để kiểm tra.

---

## 2. Thêm mới, Nhân bản, Chỉnh sửa Hàng hóa & Cài nhiều Đơn vị tính
- **Mục tiêu:** Quản lý gọn nhiều cách đóng gói cho cùng 1 món hàng (ví dụ vừa bán lẻ từng Chai, vừa bán Hộp 2 Chai, vừa bán Thùng 24 Chai) và tìm nhanh theo kệ không cần gõ dấu tiếng Việt.
- **Cách thao tác & kiểm tra:**
  1. Mở mục **Hàng hóa → Danh sách Sản phẩm**. Gõ không dấu `ke a1` hoặc `castrol` vào ô tìm kiếm → danh sách lọc ra đúng dầu nhớt Castrol ở *Kệ A1 - Tầng 2*.
  2. Bấm vào hình ảnh nhỏ của sản phẩm để xem ảnh phóng to; bấm vào con số màu vàng ở cột **Giữ chỗ** để xem khách nào đang đặt giữ hàng.
  3. Bấm nút **`+ Thêm sản phẩm`**:
     - Nhập Tên sản phẩm mới (ví dụ: `Nhớt hộp số Motul Scooter 120ml`), chọn Nhóm hàng, chọn Vị trí kệ `Kệ A1 - Tầng 2`, thử chọn 1 tấm ảnh từ máy tính/điện thoại → ảnh hiện ngay trên khung xem trước *(hàng mới mặc định tồn = 0, sẽ tự tăng khi bạn lập Phiếu nhập hàng hoặc Kiểm kho)*.
     - Sang tab **2. Đơn vị tính & Quy đổi**: bấm **`+ Thêm ĐVT quy đổi`**, chọn `Thùng` quy đổi `24` (tức `1 Thùng = 24 Chai`).
     - Sang tab **3. Đa bảng giá**: nhập giá bán lẻ `65.000đ` cho đơn vị nhỏ và `1.440.000đ` cho `Thùng`; bấm **`+ Thêm mốc bậc thang`** (ví dụ mua từ `10` trở lên tính giá `58.000đ`).
  4. Bấm **`Lưu & Về danh sách`** → phần mềm tự nhảy về **Danh sách Sản phẩm**, hiện khung thông báo xanh trên đầu và **tô sáng dòng hàng vừa thêm**. Thử nhấn `F5` tải lại trang để chắc chắn hàng mới vẫn còn nguyên.
  5. Bấm nút **`Nhân bản`** ở 1 món có sẵn (`Dầu nhớt Castrol`) → kiểm tra mã tự gắn `-COPY` (tồn mặc định = `0`); khi bấm **`Sửa`** ở hàng đã từng bán/nhập thì **Đơn vị bán lẻ nhỏ nhất** được khóa để giữ đúng tồn kho & giá vốn.

---

## 3. Bán hàng tại Quầy: Tự lấy giá rẻ nhất, thêm VNĐ, Quét mã, Chia nhiều ví & Xuất Hóa đơn
- **Mục tiêu:** Tính tiền nhanh trong vài chục giây, tự động chọn đúng 1 mức giá rẻ nhất có lợi cho khách (không giảm chồng 2 lần), hỗ trợ chia nhiều ví và gửi hóa đơn qua Zalo.
- **Dữ liệu có sẵn khi mới mở Quầy Bán hàng:**
  - Khách đang chọn: **Gara Tuấn Phát** (đang nợ `14.500.000đ`, hạn mức tối đa `30.000.000đ`).
  - Trong giỏ có sẵn: `5 Chai` *Castrol Power 1 10W-40* đơn giá `92.000 VNĐ` và `10 Cái` *Lọc nhớt Honda Winner* đơn giá `41.000 VNĐ` (đang báo đỏ vượt số còn bán được là `8 Cái`).
- **Cách thao tác & kiểm tra:**
  1. **Kiểm tra chống bán quá số hàng còn:** Để nguyên `10 Cái` Lọc nhớt Winner bấm **`Hoàn thành & Xuất Hóa đơn`** → phần mềm chặn lại báo không đủ hàng bán (`18` trong kho trừ `10` giữ cho khách khác = chỉ còn `8` cái bán được). Hạ xuống **`5 Cái`** → hết báo đỏ.
  2. **Kiểm tra tự chọn giá rẻ nhất (không giảm chồng):**
     - Tăng Castrol lên `24 Chai`: bảng giá chung từ 24 Chai là `94.000 VNĐ`, nhưng Gara Tuấn Phát có giá riêng `92.000 VNĐ` rẻ hơn → giữ nguyên `92.000 VNĐ`.
     - Đổi khách sang **Khách lẻ**: từ `120.000 VNĐ` tự giảm xuống **`94.000 VNĐ`** nhờ mua từ 24 Chai.
     - Chọn lại **Gara Tuấn Phát**, đổi đơn vị Castrol sang **`Thùng (24 Chai)`**, gõ SL **`5 Thùng`** → giá tự hạ về **`2.063.600 VNĐ/Thùng`** (mức ôm từ 5 Thùng giảm 23%, rẻ hơn giá Gara `2.400.000đ` và giá ôm 3 Thùng `2.100.000đ`).
  3. **Sửa giá tay ngay trên đơn:** Bấm vào ô **`Đơn giá`** (ví dụ `92.000 VNĐ`), gõ `88000` rồi nhấn `Enter` → đổi thành `88.000 VNĐ` có nhãn vàng `Giá sửa tay`. Bấm chữ **`Auto`** bên dưới để trả về giá tự động.
  4. **Tìm bằng mã vạch / Tìm & Thêm nhanh khách:** Thử gõ tên hoặc SĐT vào ô tìm khách hàng bên phải để đổi khách nhanh. Gạt bật nút **`Mã vạch`** ở góc phải khung tìm hàng, gõ `BG-NGK-IRD` (hoặc `893501120201`) rồi nhấn `Enter` → *Bugi NGK* tự nhảy vào giỏ. Thử bấm **`+ Thêm nhanh khách`** để tạo khách mới ngay tại quầy.
  5. **Chia nhiều ví:** Bấm **`+ Thêm ví thanh toán`** → chia 1 phần vào `Tiền mặt tại quầy`, 1 phần vào `Ngân hàng Hộ KD (BIDV)`.
  6. Bấm **`Hoàn thành & Xuất Hóa đơn (PDF / In)`**:
     - Cửa sổ xem trước hóa đơn bật lên: bấm thử 3 nút **`Khổ A5 / A4 / K80`**, kiểm tra dòng **Nợ cũ `14.500.000đ`** và **Tổng nợ hiện tại**, kiểm tra mã QR chuyển khoản.
     - Bấm **`Tải file PDF (Gửi Zalo)`** → trình duyệt mở hộp thoại chọn **"Lưu dưới dạng PDF"** có sẵn tên file `HoaDon_DH-...`.
     - Đóng cửa sổ hóa đơn hoặc bấm **`Xem danh sách đơn →`**: giỏ bán hàng đã dọn sạch để bán tiếp cho người sau; vào **Đơn hàng** thấy đơn vừa tạo nằm trên đầu bảng, và tồn kho ở **Danh sách Sản phẩm** đã tự trừ đúng số lượng.

---

## 4. Đặt giữ hàng, Sửa lại Đơn nháp & Cho phép Khách vượt hạn mức nợ
- **Mục tiêu:** Giữ chỗ hàng cho khách buôn hẹn ngày lấy (có thể đặt cọc hoặc `0đ`), lưu nháp đơn lớn sửa sau và kiểm soát khách đang nợ xấu/vượt hạn mức.
- **Cách thao tác & kiểm tra:**
  1. **Kiểm soát khách nợ xấu / quá hạn:** Tại quầy bán hàng, chọn **Đại lý Minh Phát** (đang nợ `48.500.000đ / 50.000.000đ`, có nợ quá hạn 7 ngày). Lấy hàng trên `2.000.000đ` và bấm **`Ghi nợ`** (để `0` nếu nợ hết, hoặc nhập số tiền trả trước) → bấm **`Hoàn thành`** → màn hình hiện cảnh báo đỏ chặn xuất đơn. Tick vào ô **"Chủ shop đồng ý cho lấy tiếp"** → bấm **`Duyệt ngoại lệ & Xuất đơn`** → sang **Đơn hàng** thấy đơn gắn nhãn đỏ xác nhận đã duyệt ngoại lệ.
  2. **Lưu nháp rồi mở lại sửa tiếp:** Tại quầy bán hàng bấm **`Lưu nháp`** (hoặc vào **Đơn hàng** mở chi tiết đơn nháp sẵn `DH-20261207-001` của *NPP Sỉ Hoàng Long*) → bấm **`Sửa tại POS`** → giỏ hàng tự mở lại đúng các món của đơn nháp đó → sửa số lượng rồi bấm **`Xác nhận giữ hàng (Cọc)`**.
  3. **Xử lý đơn đang giữ hàng trong mục Đơn hàng:** Bấm `Chi tiết` ở đơn `DH-20261207-004`:
     - Thử bấm **`+ Thu thêm cọc`** để thu thêm `1.000.000đ` tiền mặt.
     - Hoặc bấm **`Xuất kho Hoàn thành`** khi giao hàng cho khách.
     - Hoặc bấm **`Hủy giữ hàng & Hoàn cọc`** → xác nhận → hàng giữ chỗ tự nhả lại thành hàng bán được trong kho.

---

## 5. Khách trả lại hàng & Dùng tiền trả hàng trừ sang đơn mới
- **Mục tiêu:** Khi khách trả lại hàng hóa nguyên vẹn, nhập lại vào kho và giải quyết tiền theo 3 cách rõ ràng.
- **Cách thao tác & kiểm tra:**
  1. Vào **Bán hàng → Đơn hàng & Khách Trả hàng**, bấm nút **`Trả hàng`** ở 1 đơn đã `Hoàn thành` (ví dụ đơn của *Gara Tuấn Phát* hoặc *Đại lý Minh Phát*).
  2. Nhập số lượng khách trả → chọn 1 trong 3 cách xử lý tiền:
     - **Cách 1:** *Cấn trừ thẳng vào công nợ* (giảm ngay số nợ của khách).
     - **Cách 2:** *Giữ làm tiền cấn trừ đơn giao mới*.
     - **Cách 3:** *Hoàn tiền mặt / chuyển khoản* (chọn ví chi tiền trả lại khách).
  3. Bấm **`Hoàn thành Trả hàng & Nhập lại kho`** → kiểm tra tồn kho tăng lại và tiền nợ/sổ quỹ cập nhật đúng.
  4. Quay lại **Quầy Bán hàng POS**, chọn khách *NPP Sỉ Hoàng Long* (đang có sẵn `2.400.000đ` tiền trả hàng giữ cấn trừ) → tick vào dòng xanh **`Dùng tiền trả hàng cấn trừ đơn mới`** → thấy số tiền `Khách cần trả` giảm đi đúng `2.400.000đ`.

---

## 6. Nhập hàng từ Nhà cung cấp (Chiết khấu 2 tầng + Phí xe trả riêng) & Trả hàng NCC
- **Mục tiêu:** Tính chính xác giá vốn bình quân từng món sau khi trừ cả chiết khấu dòng lẫn chiết khấu tổng phiếu và cộng chia phí vận chuyển; trả tiền xe riêng từ Sổ quỹ mà không làm lệch báo cáo lãi/lỗ.
- **Cách thao tác & kiểm tra:**
  1. Mở **Đối tác → Nhập hàng & Trả hàng NCC**.
  2. Thử bấm **`+ Thêm dòng hàng`**, bấm dấu **`✕`** để xóa bớt 1 dòng, thử đổi ngày nhập / kỳ hạn xem ngày hẹn trả tự tính theo.
  3. Nhập **Chiết khấu dòng** (`100.000đ`) và **Chiết khấu tổng phiếu** (`500.000đ` hoặc đổi nút sang `%`).
  4. Ở khung **Chi phí mua hàng**: giữ hoặc thêm phí `Cước xe tải / Chành xe` (`450.000đ`). Thử đổi bên nhận sang **`Trả cùng NCC`** để thấy khung Tổng kết bên phải tự hiện dòng **`Phí chênh lệch (trả cùng NCC)`** cộng vào `Tổng phải trả NCC`, rồi đổi lại **`Trả riêng nhà xe`** (chọn ví `Tiền mặt tại quầy`). Đổi thử cách chia phí (`Theo giá trị tiền hàng` ↔ `Theo số lượng`) để xem cột **Giá vốn cuối cùng** tự tính lại.
  5. Chọn ví trả ngay và nhập `10.000.000đ` → thử **`Lưu nháp`** (hoặc `Xóa nháp` trong bảng lịch sử bên dưới) → bấm **`Hoàn thành nhập kho`**:
     - Phiếu nhập mới nháy xanh trên đầu bảng lịch sử; khung thông báo hiện 3 nút nhảy thẳng tới **Tồn kho mới**, **Nợ Nhà cung cấp** và **Sổ quỹ** (kiểm tra phiếu chi tiền xe tải ghi là *Không tính vào Lãi/Lỗ* vì đã tính vào giá vốn món hàng).
  6. Chuyển sang tab **2. Phiếu Trả hàng cho NCC** → nhập trả `1 Thùng` *Motul 7100* → chọn trừ vào nợ hoặc thu tiền hoàn về ví → bấm **`Hoàn thành Trả hàng NCC`**.

---

## 7. Quản lý Khách hàng, Cài giá riêng, Thu nợ Khách & Trả nợ Nhà cung cấp
- **Mục tiêu:** Thiết lập giá ưu đãi riêng cho từng khách quen, thu nợ chia vào nhiều đơn từ cũ tới mới, và trả nợ nhà cung cấp nhiều đợt bằng nhiều ví.
- **Cách thao tác & kiểm tra:**
  1. Mở **Đối tác → Khách hàng & Thu nợ**: bấm **`+ Thêm khách hàng`**, chọn đổi nhóm khách xem ô hạn mức nợ tự gợi ý theo nhóm → Lưu.
  2. Bấm **`Chi tiết`** khách *Gara Tuấn Phát*:
     - Tab 1: Sửa SĐT hoặc hạn mức nợ rồi bấm **`Lưu hồ sơ`**.
     - Tab 2: Bấm **`+ Thêm giá riêng`** đặt giá riêng cho 1 mặt hàng bất kỳ (hoặc bấm `Xóa` 1 dòng giá riêng) → sang **Quầy Bán hàng POS** chọn *Gara Tuấn Phát* và thêm món đó để kiểm chứng giá mới tự áp dụng.
  3. Bấm **`Thu nợ`** ở *Đại lý Minh Phát* (hoặc bấm thẳng từ **Trang Tổng quan**):
     - Thử đổi giữa **`Gạch nợ gối đầu tự động (từ cũ nhất)`** và **`Chọn đơn thủ công`**, chọn ví nhận tiền → bấm **`Xác nhận thu nợ & Cộng Sổ quỹ`** → kiểm tra nợ khách giảm và phiếu thu tự cộng tiền vào **Sổ quỹ**.
  4. Mở **Đối tác → NCC & Trả nợ**: thử bấm **`+ Thêm Nhà cung cấp`**, sau đó bấm **`Sổ nợ & Trả nợ`** ở *Công ty Phụ tùng Á Châu* (`quá hạn 5 ngày`), bấm **`+ Thêm ví chi kết hợp`** để trả từ 2 ví → xác nhận → kiểm tra nợ giảm và Sổ quỹ trừ tiền.

---

## 8. Kiểm kho theo Vị trí kệ & Ngăn cân bằng dưới số hàng Khách đặt giữ
- **Mục tiêu:** Đếm hàng trực tiếp trên từng kệ theo bất kỳ đơn vị nào (Thùng/Hộp/Chai) và tránh sai sót xóa mất phần hàng khách đã đặt giữ chỗ.
- **Cách thao tác & kiểm tra:**
  1. Mở **Hàng hóa → Kiểm kho & Điều chỉnh Tồn**. Chọn phạm vi `Theo Vị trí kệ` → **`Kệ B1 - Tầng 2`** → bấm `Tải danh sách hàng` (*Lọc nhớt Honda Winner* đang có `18 Cái` trong máy, giữ chỗ `10 Cái`).
  2. Gõ số đếm thực tế = **`7`** (nhỏ hơn `10` cái đang giữ) → bấm **`Hoàn thành & Cân bằng kho`** → phần mềm báo khung đỏ **chặn không cho cân bằng**, kèm đường dẫn mở đúng đơn đang giữ hàng để xử lý trước.
  3. Bấm **`+ Tạo phiếu kiểm kho mới`**, chọn **`Kệ C1 - Tầng 3`** (*Mỡ bò SKF*, tồn `9`, giữ chỗ `0`), sửa số đếm được = **`8`** → bấm **`Lưu tạm`** (thấy phiếu nháy sáng ở bảng bên trái) → bấm **`Hoàn thành & Cân bằng kho`** → tồn kho cập nhật thành `8`, hiện nút nhảy sang **Danh sách Sản phẩm** xem ngay.

---

## 9. Sổ quỹ Đa ví, Chuyển tiền nội bộ & Báo cáo Lãi/Lỗ – Xuất file Excel
- **Mục tiêu:** Tách rõ tiền mặt tại quầy và tài khoản ngân hàng hộ kinh doanh; tách chi tiêu gia đình khỏi chi phí cửa hàng để biết đúng lãi ròng giữa nhóm Khách buôn và Khách lẻ.
- **Cách thao tác & kiểm tra:**
  1. Mở **Sổ quỹ**:
     - Bấm **`+ Lập Phiếu chi`**: chọn loại `Ship nội thành` (ô *Tính vào Lãi/Lỗ* tự tích) rồi đổi thử sang `Rút tiền cá nhân` (ô *Tính vào Lãi/Lỗ* tự bỏ tích!) → bấm Lưu → số dư ví trừ ngay và dòng mới nháy sáng trên đầu bảng.
     - Bấm **`⇄ Chuyển quỹ nội bộ`**: chuyển `2.000.000đ` từ `Tiền mặt tại quầy` sang `Ngân hàng Hộ KD (BIDV)` → quay lại **Tổng quan** kiểm tra *Tổng Quỹ toàn cửa hàng* vẫn không thay đổi.
     - Thử bấm **`Đảo ngược`** trên 1 phiếu thu/chi thủ công → xác nhận → sinh ra 1 phiếu đối ứng hoàn lại tiền vào ví mà vẫn giữ nguyên lịch sử cũ.
  2. Mở **Báo cáo → Lãi/Lỗ & Buôn vs Lẻ**:
     - Bấm đổi giữa `Hôm nay / 7 ngày / Tháng này / Quý này`, bật/tắt `Tính hao hụt kiểm kho`, bấm **`Mở rộng 3 nhóm Buôn`** (nhãn tự đổi sang `Thu gọn`).
     - Bấm **`Xuất Excel`** và **`Xuất CSV`** → trình duyệt tải xuống file bảng tính mở thẳng được trên Excel có dấu tiếng Việt chuẩn.
  3. Mở **Báo cáo → Báo cáo Kho & Công nợ**: kiểm tra 2 tab (Xuất–Nhập–Tồn, Tuổi nợ) và thử xuất file ở từng tab.

---

## 10. Cài đặt Danh mục Dùng chung, Mã QR, Sao lưu & Khôi phục File dự phòng
- **Mục tiêu:** Không bị gò bó danh mục cố định — chủ cửa hàng tự thêm/sửa/tắt nhóm hàng, vị trí kệ, ví tiền, chi phí; sao lưu toàn bộ dữ liệu ra file máy tính để phòng sự cố.
- **Cách thao tác & kiểm tra:**
  1. Mở **Cài đặt** → Tab **2. Danh mục Dùng chung**: thử thêm 1 `Nhóm hàng` mới hoặc `Vị trí kệ` mới; sang Tab **3. Ví tiền Sổ quỹ** bấm **`+ Thêm ví tiền mới`** (ví dụ: `Ví Momo cửa hàng`). Mở sang màn Bán hàng POS & Thêm sản phẩm kiểm tra các mục mới đã tự hiện sẵn trong ô chọn. Thử tắt 1 mục hoặc bấm **`Xóa`** mục mới tạo (sẽ có hộp thoại hỏi xác nhận trước khi xóa).
  2. Tab **4. Cửa hàng, Mẫu in & VietQR**: gõ thử sửa Số tài khoản hoặc đổi Ngân hàng thấy dòng xem trước QR nhảy ngay theo từng chữ; tải thử Logo shop; bấm **`Lưu cấu hình Cửa hàng & VietQR`**.
  3. Tab **5. Sao lưu & Dữ liệu**:
     - Bấm **`Sao lưu dữ liệu ngay & Tải về (.json)`** → tải 1 file dự phòng về máy tính.
     - Bấm **`Khôi phục dữ liệu mẫu`** (góc phải trên) để xóa toàn bộ các dữ liệu test vừa tạo về mặc định.
     - Bấm **`Khôi phục từ file (.json)`** và chọn lại file dự phòng vừa tải → xác nhận → toàn bộ dữ liệu test (sản phẩm mới, ví mới, đơn hàng vừa bán...) được khôi phục lại nguyên vẹn.
