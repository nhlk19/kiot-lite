# GIẢI THÍCH DỰ ÁN & NGHIỆP VỤ CỬA HÀNG (BẢN DỄ HIỂU NHẤT)

> **Tài liệu này dành cho ai?**
> Dành cho người đang code / làm dự án (`kiot-lite`) nhưng chưa rành về nghiệp vụ bán buôn – bán lẻ, kho bãi và kế toán cửa hàng. Toàn bộ thuật ngữ chuyên ngành khô khan trong [prjhungdung.md](./prjhungdung.md) và [BRD.md](../01_BRD/BRD.md) được dịch sang **tiếng Việt bình dân**, kèm ví dụ con số cụ thể để đọc một lần là hiểu ngay dự án đang giải quyết chuyện gì.

---

## 1. Tóm tắt trong 30 giây: Dự án này làm cái gì?

Hãy tưởng tượng bạn của bạn đang mở một **cửa hàng kinh doanh hàng hóa vừa bán lẻ vừa bán sỉ** (nhìn qua nhóm khách hàng *Thợ / Gara dịch vụ*, *Đại lý*, và đơn vị tính *Chai / Hộp / Thùng* trong tài liệu, khả năng cao là hàng phụ tùng, dầu nhớt, vật tư kỹ thuật hoặc hàng tiêu dùng đóng kiện).

Thay vì dùng sổ giấy hoặc file Excel rời rạc dễ quên giá, nhầm nợ và không biết lãi thật, dự án này xây dựng một **ứng dụng web quản lý cửa hàng "KiotViet phiên bản tinh gọn" dành riêng cho 1 người dùng duy nhất (chủ shop)**.

Phần mềm giúp chủ shop trả lời và kiểm soát trọn vẹn **5 câu hỏi sống còn mỗi ngày**:
1. **Bán cho ai, giá nào?** → Tự nhớ giá riêng cho từng loại khách (khách lẻ, thợ/gara, đại lý, khách sỉ lớn) và xuất/in hóa đơn nhanh gọn.
2. **Trong kho còn bao nhiêu hàng, để ở đâu?** → Nhập theo thùng, bán theo chai vẫn tự quy đổi chuẩn; biết món nào đã có khách đặt giữ chỗ để không bán lố; có ảnh và vị trí kệ để tìm hàng nhanh.
3. **Món này vốn thực sự hết bao nhiêu?** → Tự cộng cả tiền ship, tiền bốc vác và trừ chiết khấu từ nhà cung cấp để ra đúng giá vốn, không bị "ảo lãi".
4. **Ai đang nợ mình & mình đang nợ ai?** → Biết chính xác khách sỉ nào nợ quá hạn hoặc vượt hạn mức để chặn kịp; thu nợ tới đâu tự gạch trừ từ đơn cũ tới đơn mới; biết khi nào phải trả nợ nhà cung cấp.
5. **Tiền nằm ở ví nào & rốt cuộc lãi thật bao nhiêu?** → Tách bạch tiền mặt, tài khoản ngân hàng hộ kinh doanh và các ví mở rộng; và quan trọng nhất: biết **bán buôn (sỉ) hay bán lẻ đang đem lại tiền lãi thật cao hơn**.

> **Lưu ý ranh giới (Những thứ KHÔNG làm để tránh code thừa):**
> - **Chỉ có 1 người dùng (Chủ shop):** Không làm phân quyền nhiều nhân viên, không chấm công/chia ca, không làm nhiều chi nhánh.
> - **Không nối API phức tạp bên ngoài ở bản đầu:** Chưa cần tích hợp tự động đọc biến động số dư ngân hàng (OpenBanking) hay phát hành hóa đơn điện tử trực tiếp sang cổng Viettel/MISA/VNPT.
> - **Không phải phần mềm kế toán thuế chuyên sâu:** Không cần định khoản Nợ/Có kiểu tài khoản 111, 131, 331. Chỉ cần tính đúng tiền hàng, giá vốn, công nợ và lãi/lỗ thực tế dễ hiểu cho chủ shop.

---

## 2. Bức tranh luồng chảy của Hàng & Tiền trong cửa hàng

```mermaid
flowchart LR
    NCC["1. Nhà cung cấp (NCC)"] -->|"Nhập hàng + Trả ship/bốc dỡ"| KHO["2. Kho hàng (Quy đổi Thùng/Hộp/Chai)"]
    NCC -->|"Nếu chưa trả hết tiền"| AP["Nợ phải trả NCC (A/P)"]
    KHO -->|"Tính lại Giá vốn bình quân"| GIAVON["Giá vốn thực tế của hàng"]

    KHACH["3. Khách hàng (Lẻ / Thợ / Đại lý / Sỉ)"] -->|"Đặt giữ hàng hoặc Mua luôn"| KHO
    KHO -->|"Xuất hàng ra khỏi kho"| LAILO["5. Báo cáo Lãi/Lỗ thật"]
    GIAVON --> LAILO

    KHACH -->|"Khách lẻ: Trả đủ 100%"| QUY["4. Sổ quỹ Đa ví"]
    KHACH -->|"Khách buôn: Được ghi nợ"| AR["Nợ phải thu Khách (A/R)"]
    AR -->|"Khách trả góp/gối đầu"| QUY
    AP -->|"Mình trả nợ cho NCC"| QUY
    CHIPHI["Chi phí vận hành (Ship, Đóng gói, Mặt bằng)"] --> QUY
    CHIPHI --> LAILO
```

---

## 3. "Từ điển tiếng người": Giải mã mọi thuật ngữ khó hiểu

Dưới đây là toàn bộ các từ tiếng Anh / thuật ngữ kế toán trong tài liệu gốc được giải thích bằng ví dụ đời thực.

### 3.1. Nhóm thuật ngữ về Hàng hóa & Kho bãi

| Thuật ngữ trong tài liệu | Nói nôm na là gì? | Ví dụ cho dễ hình dung |
| :--- | :--- | :--- |
| **SKU** | **1 mã hàng cụ thể** trong cửa hàng. | "Dầu nhớt X loại 1 lít" là 1 SKU. "Dầu nhớt X loại 4 lít" là 1 SKU khác. |
| **ĐVT cơ sở (Base UOM)** & **Multi-UOM (Đa đơn vị tính)** | **Đơn vị nhỏ nhất** để đếm hàng trong kho, và khả năng **nhập/bán bằng nhiều đơn vị lớn nhỏ khác nhau** trên cùng 1 mã hàng. | Bạn nhập về `1 Thùng` (gồm 12 Hộp, tổng 24 Chai), nhưng có khách lẻ mua `1 Chai`, thợ mua `2 Hộp`, đại lý mua `3 Thùng`. Thay vì tạo 3 mã hàng khác nhau gây loạn kho, phần mềm chỉ lưu **1 SKU** theo đơn vị nhỏ nhất là **Chai** (`1 Thùng = 24 Chai`, `1 Hộp = 2 Chai`). Nhập 2 Thùng → kho tự cộng `+48 Chai`. Bán 5 Chai → kho tự còn `43 Chai (1 Thùng + 19 Chai)`. |
| **Vị trí để hàng (`storage_location`)** | Chỗ cất món hàng đó trong kho/tiệm để khỏi đi tìm mỏi mắt. | Ghi chú kiểu `Kệ A1 - Tầng 2`. Khi có đơn hoặc khi đi kiểm kho, nhìn màn hình biết ngay chạy ra kệ nào lấy, kèm ảnh chụp món hàng cho khỏi lấy nhầm chai giống nhau. |
| **Tồn thực tế (`On-hand`)** | Tổng số hàng **đang nằm vật lý** trong kho lúc này. | Đếm trên kệ thấy có `100 Chai` → `On-hand = 100`. |
| **Hàng giữ chỗ (`Reserved`)** | Hàng vẫn nằm trong kho nhưng **đã có khách chốt đơn đặt trước**, không được bán cho người khác nữa. | Sáng nay ông Gara B gọi điện chốt lấy `30 Chai`, chiều cho xe qua chở. Bạn bấm **Xác nhận giữ hàng** → `Reserved = 30`. |
| **Tồn khả dụng (`Available`)** | Số hàng **còn tự do để bán tiếp** (`Available = On-hand - Reserved`). | Kho có `100`, đã giữ cho ông Gara `30` → chỉ còn bán được tối đa `70 Chai` thôi. Nếu có khách mới đòi mua `80 Chai`, phần mềm **chặn ngay** để tránh bán lố, chiều ông Gara qua lấy lại không có hàng giao. |
| **Min-Stock / Max-Stock** | **Mức báo động thiếu hàng** và **mức cảnh báo tồn quá nhiều**. | Đặt `Min = 20`, `Max = 200`. Khi `Available` tụt xuống `<= 20`, chuông trên màn hình báo đỏ nhắc "Sắp hết, nhập thêm đi!". Khi `On-hand >= 200`, báo nhắc "Hàng đang ứ nhiều, đừng nhập thêm!". |
| **Kiểm kho (`Stock-take`)** | Đếm hàng thật ngoài kệ rồi so với số trên máy xem có bị mất trộm, vỡ hỏng hay nhập nhầm không. | Cuối tháng chọn kiểm riêng `Kệ A1`. Máy báo còn 50 chai, đếm thật chỉ còn 48 chai (vỡ 2 chai) → Bấm **Cân bằng kho**, máy tự sửa tồn về 48 và ghi nhận hao hụt 2 chai vào lịch sử. |

---

### 3.2. Nhóm thuật ngữ về Khách hàng & Bảng giá

Trong cửa hàng này, khách không mua cùng 1 giá. Có **4 nhóm khách hàng**:
1. **Khách lẻ (B2C):** Khách vãng lai mua dùng trực tiếp, mua ít, **phải trả đủ 100% tiền** ngay lúc mua.
2. **Thợ / Gara dịch vụ:** Thợ sửa chữa hay ghé mua linh kiện/vật tư thường xuyên → có giá ưu đãi hơn khách lẻ, có thể cho nợ.
3. **Đại lý cấp 1:** Cửa hàng tuyến dưới nhập về bán lại → chiết khấu sâu, có kỳ hạn nợ định kỳ.
4. **Khách sỉ số lượng lớn:** Khách ôm cả lô lớn → giá theo khối lượng lớn.

| Thuật ngữ trong tài liệu | Nói nôm na là gì? | Ví dụ cho dễ hình dung |
| :--- | :--- | :--- |
| **Bảng giá đa cấp (Pricing Tiers)** | Trên 1 sản phẩm cài sẵn nhiều mức giá tương ứng với từng loại khách & từng đơn vị (Chai/Hộp/Thùng). | Cùng 1 chai dầu: Khách lẻ giá `120k`, Thợ/Gara giá `105k`, Đại lý C1 giá `95k`, Sỉ lớn giá `90k`. |
| **Bảng giá bậc thang (`Tiered Pricing`)** | "Mua càng nhiều giá càng rẻ" theo ngưỡng số lượng. | Mua dưới 10 chai giá `120k`; mua từ `10 chai` trở lên tự giảm còn `105k`; mua từ `50 chai` tự giảm còn `95k`. |
| **Chính sách giá riêng (`Custom Price Matrix`)** | Giá "người quen / hợp đồng riêng" gán đích danh cho 1 ông khách ruột nào đó. | Anh Hùng Gara là khách VIP, riêng món lọc nhớt mã X lúc nào cũng bán cho anh ấy `88k` (hoặc giảm cố định `5%`), không theo bảng giá chung. |
| **Nguyên tắc áp giá rẻ nhất (`BR-05`)** | Khi lên đơn bán hàng, phần mềm **không cộng dồn giảm giá 2 lần**, mà tính tất cả mức giá hợp lệ khách được hưởng theo đúng Đơn vị tính đang bán và tự chọn **1 mức giá rẻ nhất có lợi cho khách (`MIN`)**. | Cùng món hàng cho ông Gara A: giá riêng là `92k`, mua số lượng lớn đạt mốc bậc thang `90k`, giá nhóm Gara là `95k` → phần mềm tự chọn **`90k`** (không giảm chồng thêm lên `92k`). *(Nếu cần, chủ shop vẫn sửa tay trực tiếp trên đơn được).* |

---

### 3.3. Nhóm thuật ngữ về Nhập hàng & Tính Giá vốn (Phần hay nhầm nhất!)

| Thuật ngữ trong tài liệu | Nói nôm na là gì? | Ví dụ cho dễ hình dung |
| :--- | :--- | :--- |
| **Vendor Cost** | Giá gốc ghi trên hóa đơn của Nhà cung cấp (chưa tính ship, chưa trừ chiết khấu). | Nhà cung cấp báo giá `100k/chai`. |
| **Chiết khấu thương mại NCC** | Tiền nhà cung cấp giảm giá cho mình khi nhập hàng. | Hóa đơn tổng `10 triệu`, NCC bớt cho `500k` → Tiền hàng thực tế chỉ còn `9.5 triệu`. |
| **Phân bổ chi phí mua hàng** | Tiền xe tải chở hàng về, tiền thuê bốc vác... phải **cộng chia đều vào giá từng món hàng** để biết giá vốn thật. | Nhập 100 chai hết `10 triệu` tiền hàng, cộng thêm `400k` tiền xe tải chở về và `100k` bốc xếp = tổng chi `10.5 triệu`. Chia ra mỗi chai thực tế có giá nhập là **`105k/chai`** (chứ không phải `100k`!). Có 2 cách chia chi phí này vào từng món trên cùng 1 phiếu nhập: chia **Theo số lượng** hoặc chia **Theo giá trị tiền hàng** (món đắt tiền gánh nhiều phí ship hơn). |
| **Giá vốn bình quân liên hoàn (`Moving Average Cost`)** | Công thức "trộn đều" giá vốn của hàng cũ còn trong kho với lô hàng mới nhập về. | Trong kho đang còn **10 chai** giá vốn cũ `100k/chai` (tổng vốn `1 triệu`). Hôm nay bạn nhập thêm **10 chai** với giá nhập thực tế (đã cộng ship) là `120k/chai` (tổng `1.2 triệu`).<br>→ Cộng dồn: Kho có `20 chai` với tổng vốn `2.2 triệu` → **Giá vốn mới = `110k/chai`**. Từ giây phút này trở đi, bán chai nào ra thì tính vốn chai đó là `110k`. |
| **COGS (Cost of Goods Sold)** | **Tổng tiền vốn** của những món hàng đã bán ra cho khách (dùng để lấy `Doanh thu - COGS = Lãi gộp`). | Bán 5 chai thu về `700k`, giá vốn lúc bán là `110k/chai` → `COGS = 550k` → Lãi gộp = `150k`. |
| **Snapshot COGS** | **Chốt cứng giá vốn ngay tại thời điểm bán**, không cho thay đổi ngược về quá khứ. | Hôm qua bán 5 chai lúc giá vốn đang là `110k` (đã chốt lãi `150k`). Ngày mai bạn nhập lô mới giá cao hơn làm giá vốn tăng lên `130k`. Nhờ có `Snapshot`, báo cáo lãi của ngày hôm qua **vẫn giữ nguyên chuẩn xác** (vốn `110k`), không bị nhảy số sai lịch sử! |

---

### 3.4. Nhóm thuật ngữ về Công nợ & Trả hàng

| Thuật ngữ trong tài liệu | Nói nôm na là gì? | Ví dụ cho dễ hình dung |
| :--- | :--- | :--- |
| **Công nợ Phải thu (`A/R` - Accounts Receivable)** | **Tiền khách hàng đang nợ mình** (bán buôn cho lấy hàng trước, trả tiền sau). | Ông Gara A lấy 2 đơn hàng chưa trả tiền → Sổ `A/R` ghi ông A đang nợ mình `25 triệu`. |
| **Công nợ Phải trả (`A/P` - Accounts Payable)** | **Tiền mình đang nợ Nhà cung cấp** (mình nhập hàng về bán trước, cuối tháng mới trả tiền NCC). | Nhập lô hàng `50 triệu`, trả trước `20 triệu` → Sổ `A/P` ghi mình đang nợ NCC `30 triệu`, kèm ngày hẹn phải trả (`Payment Terms`). |
| **Hạn mức nợ (`Credit Limit`) & Nợ quá hạn** | **Trần nợ tối đa** cho phép 1 khách buôn được nợ. | Cài cho ông Gara A hạn mức `30 triệu`, hạn trả `15 ngày`. Nếu ông đang nợ `25 triệu` mà đòi mua nợ thêm `10 triệu` (vượt trần `30 triệu`), HOẶC có đơn từ tháng trước quá hạn chưa trả → Phần mềm **báo đỏ chặn xuất hàng** để chủ shop không bị ôm nợ xấu. |
| **Gạch nợ gối đầu (FIFO)** | Khách nợ nhiều hóa đơn, nay trả 1 cục tiền lẻ thì **tự động trừ hết từ hóa đơn nợ cũ nhất trước, dư bao nhiêu trừ tiếp sang hóa đơn sau**. | Ông A đang nợ 3 đơn: Đơn 1 (`10tr` - ngày 01), Đơn 2 (`15tr` - ngày 10), Đơn 3 (`8tr` - ngày 20). Nay ông A chuyển khoản `18tr` trả nợ. Phần mềm tự gạch sạch Đơn 1 (`10tr` → Đã trả đủ), gạch bớt `8tr` vào Đơn 2 (Đơn 2 còn nợ `7tr`), Đơn 3 giữ nguyên. *(Nếu khách dặn trả đích danh cho Đơn 3 thì vẫn bấm chọn tay được).* |
| **Trả nợ nhiều đợt (`A/P`)** | Mình trả góp từng phần cho một phiếu nhập hàng của NCC. | Phiếu nhập `30tr`, tuần này trả `10tr`, tuần sau trả `10tr`, tuần sau nữa trả nốt `10tr`. Mỗi lần trả đều đối chiếu đúng vào phiếu nhập đó và tự trừ tiền ở Sổ quỹ. |
| **Trả hàng Khách & Trả hàng NCC** | **Khách trả hàng (`Sales Return`)**: nhập lại kho và ưu tiên cấn trừ vào nợ cũ (hoặc giữ trừ đơn mới / hoàn tiền). **Trả hàng NCC (`Purchase Return`)**: xuất trả hàng lỗi/hàng ế để giảm nợ NCC hoặc thu hoàn tiền. | Khách quen trả lại 2 chai hàng `200k` → trừ thẳng `200k` vào sổ nợ đang thiếu của khách (nếu không nợ thì giữ cấn trừ đơn sau hoặc hoàn tiền mặt). |

---

### 3.5. Nhóm thuật ngữ về Sổ quỹ & Báo cáo Lãi/Lỗ (Phần cực quan trọng!)

| Thuật ngữ trong tài liệu | Nói nôm na là gì? | Ví dụ cho dễ hình dung |
| :--- | :--- | :--- |
| **Sổ quỹ đa tài khoản** | Theo dõi **tiền nằm ở từng chỗ riêng biệt**, không gộp chung một cục. | Mặc định có **(1) Tiền mặt tại quầy** và **(2) Ngân hàng Hộ kinh doanh**, đồng thời chủ shop có thể tự mở thêm ví mới (như ví điện tử hay ngân hàng khác). Khách chuyển khoản vào đâu thì chọn đúng ví đó để cuối ngày đối chiếu số dư trên app ngân hàng khớp 100% với phần mềm. |
| **Chuyển quỹ nội bộ** | Chuyển tiền từ ví này sang ví khác của chính mình. | Cuối ngày cầm `20 triệu` tiền mặt ở quầy ra cây ATM nộp vào tài khoản ngân hàng cá nhân. Tiền mặt giảm `20tr`, Ngân hàng tăng `20tr` — **đây KHÔNG phải doanh thu cũng KHÔNG phải chi phí**, nên không được tính vào báo cáo Lãi/Lỗ. |
| **Chi phí vận hành (tính vào `P&L`)** vs **Rút tiền cá nhân** | Phân biệt tiền **chi cho việc làm ăn** và tiền **chủ shop rút ra tiêu riêng**. | Trả `500k` tiền ship cho khách, `300k` mua băng keo thùng carton, `10 triệu` tiền thuê mặt bằng → **Chi phí vận hành** (bị trừ vào lãi).<br>Lấy `5 triệu` trong két đi siêu thị cho gia đình → **Rút tiền cá nhân** (trừ số dư ví tiền mặt, nhưng **KHÔNG** trừ vào lãi kinh doanh). |
| **Lãi gộp (Gross Profit)** vs **Lãi ròng thực tế (Net Profit / P&L)** | **Lãi gộp** = chỉ mới lấy Giá bán trừ Giá vốn hàng.<br>**Lãi ròng thực tế** = lấy Lãi gộp **trừ hết tiền ship, đóng gói, mặt bằng, điện nước, hao hụt kiểm kho**. | Tháng này bán hàng thu `200 triệu`, giá vốn hàng là `150 triệu` → **Lãi gộp = `50 triệu`**. Nhưng trừ đi tiền mặt bằng `15tr`, tiền ship hỗ trợ khách `5tr`, tiền thùng đóng gói & hao hụt `2tr` → **Lãi ròng thật bỏ túi = `28 triệu`**. |
| **Báo cáo phân khúc Buôn vs Lẻ** | So kè xem **nhóm khách sỉ/thợ** hay **nhóm khách lẻ** đang kiếm ra nhiều tiền thật hơn. | Nhìn doanh thu, khách sỉ mua tới `150tr` còn khách lẻ chỉ mua `50tr`. Nhưng trừ giá vốn rẻ và tiền hỗ trợ ship giao sỉ đi, có khi nhóm khách sỉ chỉ lãi ròng `12tr`, còn khách lẻ mua ít nhưng lãi dày mang về tận `16tr`! Báo cáo này giúp chủ shop nhìn ra sự thật đó để điều chỉnh chiến lược bán hàng. |

---

## 4. Một ngày làm việc của chủ shop trên phần mềm sẽ thế nào?

Để dễ hình dung các màn hình phối hợp với nhau ra sao, hãy xem kịch bản 1 ngày vận hành bình thường:

1. **Thiết lập ban đầu (làm 1 lần cho mỗi món hàng mới — `MH-02`, `MH-03`):**
   - Chủ shop chụp ảnh món hàng bằng điện thoại/máy tính up lên, gõ tên hàng, vị trí `Kệ B2 - Tầng 1`.
   - Khai báo `ĐVT cơ sở = Chai`, thêm quy đổi `1 Hộp = 2 Chai`, `1 Thùng = 24 Chai`.
   - Nhập 4 cột giá (Lẻ, Thợ/Gara, Đại lý C1, Sỉ lớn) và bậc thang (VD: mua `>= 10` giảm thêm). Đặt `Min-Stock = 12` để sắp hết còn biết đường nhập.

2. **Sáng sớm: Xe tải giao lô hàng mới từ Nhà cung cấp (`MH-07`):**
   - Mở **Nhập hàng NCC**, chọn nhà cung cấp, điền nhập `10 Thùng` giá `2.000.000đ/Thùng`, trừ chiết khấu dòng / chiết khấu tổng phiếu `500.000đ`, cộng thêm `300.000đ` cước xe tải trả riêng nhà xe (trừ ngay từ ví tiền mặt, không tính trùng vào P&L).
   - Phần mềm tự quy đổi ra `240 Chai`, chia tiền ship vào từng chai và **tự tính lại Giá vốn bình quân liên hoàn** mới.
   - Chủ shop chuyển khoản trả trước `10 triệu` từ *Ngân hàng Hộ kinh doanh*, phần còn lại tự động ghi vào sổ **Nợ phải trả NCC (`A/P`)** với ngày hẹn trả sau 15 ngày.

3. **Trong ngày: Có 2 kiểu khách mua hàng tại màn hình POS (`MH-05`):**
   - **Tình huống A — Khách vãng lai vào mua lẻ 2 chai:**
     - Để mặc định là `Khách lẻ (B2C)`, chọn sản phẩm, chọn ĐVT `Chai`, gõ SL `2` → tự lấy giá niêm yết.
     - Phần mềm **bắt buộc trả đủ 100%** (có thể trả kết hợp nhiều ví như tiền mặt + chuyển khoản VietQR). Chọn ví nhận tiền → Bấm `Hoàn thành & Xuất hóa đơn` (tải PDF gửi Zalo hoặc in A4/A5). Kho tự trừ 2 chai, Sổ quỹ tự cộng tiền, lãi gộp tự tính ngầm.
   - **Tình huống B — Anh Tuấn (Gara dịch vụ) gọi Zalo đặt 3 Thùng, chiều cho người qua lấy:**
     - Chọn khách `Gara Tuấn` → Màn hình tự hiện: *Nhóm: Thợ/Gara, Nợ cũ: 12 triệu / Hạn mức: 30 triệu*. Tất cả đơn giá tự nhảy sang mức rẻ nhất phù hợp cho ông Tuấn.
     - Gõ `3 Thùng` → Kiểm tra đủ `Tồn khả dụng` (`Available`), có thể để cọc `0đ` hoặc thu trước một phần tiền cọc.
     - Bấm **`Xác nhận giữ hàng`** → Đơn ở trạng thái `CONFIRMED`, khóa `72 Chai` vào mục giữ chỗ (`Reserved`) để chiều không bán nhầm cho người khác.
     - Chiều nhân viên gara qua chở hàng và bảo "ghi nợ cho anh" → Mở lại đơn bấm **`Hoàn thành xuất kho`** (nếu vượt hạn mức 30tr hoặc có nợ quá hạn, máy báo đỏ chặn mặc định nhưng có nút *"Chủ shop đồng ý cho lấy tiếp"* để duyệt ngoại lệ). Tồn kho trừ thật, công nợ `A/R` cộng thêm tiền đơn này.

4. **Cuối buổi chiều: Khách trả nợ & Chi phí lặt vặt (`MH-08`, `MH-10`, `MH-04`):**
   - Gara Tuấn chuyển khoản `15 triệu` vào *Ngân hàng Hộ kinh doanh* để trả nợ cũ → Vào hồ sơ Gara Tuấn bấm **Thu nợ (Gạch nợ gối đầu FIFO)**, tiền tự gạch hết đơn cũ nhất rồi trừ sang đơn sau, đồng thời cộng `15 triệu` vào ví Ngân hàng Hộ kinh doanh.
   - Trả `150k` tiền mặt cho shipper giao đơn lẻ + rút `2 triệu` tiền mặt bỏ túi tiêu cá nhân → Vào **Sổ quỹ** lập 2 phiếu chi: cái `150k` tích *"Tính vào chi phí vận hành (P&L)"* (gắn cho Khách lẻ), cái `2 triệu` bỏ tích (chỉ trừ tiền két, không làm sai lệch lãi cửa hàng).
   - Nghi kệ `Kệ A1` bị thiếu hàng → Tạo **Phiếu kiểm kho theo vị trí `Kệ A1`**, đếm lại và bấm Cân bằng kho.

5. **Cuối tháng: Xem sức khỏe cửa hàng (`MH-01`, `MH-11`, `MH-12`):**
   - Mở **Báo cáo Lãi/Lỗ thực tế**: Thấy ngay doanh thu, giá vốn, chi phí vận hành (chi phí cố định tự chia theo tỷ lệ doanh thu), hao hụt kiểm kho, lãi ròng thật và biểu đồ so sánh **Khách buôn vs Khách lẻ** ai lời hơn.
   - Mở **Báo cáo Kho & Tuổi nợ**: Xem Xuất–Nhập–Tồn, giá trị tồn kho và tuổi nợ `A/R`, `A/P`, xuất file `.xlsx` hoặc `.csv`.

---

## 5. Bản đồ 14 màn hình của phần mềm (Cho người thiết kế & lập trình)

| Nhóm Menu | Mã MH | Tên màn hình | Làm việc gì là chính? |
| :--- | :---: | :--- | :--- |
| **Hệ thống** | `MH-00` | Đăng nhập | Đăng nhập 1 tài khoản chủ shop duy nhất (khóa 15p nếu sai 5 lần). |
| **Tổng quan** | `MH-01` | Dashboard | Nhìn nhanh trong 5 giây: Doanh thu/lãi hôm nay, số dư các ví, biểu đồ Buôn vs Lẻ, 3 tab cảnh báo đỏ (Hết hàng, Khách nợ quá hạn, Sắp đến hạn trả NCC). |
| **Hàng hóa** | `MH-02` | Danh sách Sản phẩm | Tìm nhanh hàng theo tên/mã/vị trí kệ, xem ảnh nhỏ, xem tồn 3 cấp (`On-hand / Reserved / Available`), xem giá các cấp. |
| | `MH-03` | Thêm / Sửa Sản phẩm | Upload ảnh, gắn vị trí kệ, cài ĐVT cơ sở + quy đổi Thùng/Hộp/Chai, cài Min/Max Stock, cài 4 bảng giá + giá bậc thang theo từng ĐVT (tồn mặc định `= 0`). |
| | `MH-04` | Kiểm kho | Chọn kiểm toàn kho hoặc lọc đúng 1 kệ hàng, nhập số đếm thực tế, tự tính chênh lệch tiền và cân bằng tồn. |
| **Giao dịch** | `MH-05` | **Bán hàng (POS)** | Màn hình dùng nhiều nhất: 2 cột trên PC / 2 tab trên điện thoại (trái chọn hàng đa ĐVT, phải chọn khách & thanh toán), tự chọn giá `MIN`, tách nhiều ví, đặt cọc/duyệt ngoại lệ nợ, xuất PDF Zalo hoặc in A4/A5. |
| | `MH-06` | Đơn hàng & Trả hàng | Tra cứu đơn cũ, lọc trạng thái đơn & thanh toán, thu thêm cọc, xuất kho đơn giữ hàng, in/tải PDF lại, lập phiếu khách trả lại hàng. |
| | `MH-07` | Nhập & Trả hàng NCC | Nhập hàng, trừ CK dòng & tổng phiếu, thêm tiền ship/bốc dỡ (trả riêng nhà xe hoặc trả cùng NCC), xem trước giá vốn mới, trả tiền nhiều ví, ghi nợ NCC & lập phiếu trả hàng NCC. |
| **Đối tác** | `MH-08` | Khách hàng & Thu nợ A/R | Chia 4 nhóm khách, cài giá riêng + hạn mức nợ cho từng người, bấm **Gạch nợ gối đầu (FIFO)**. |
| | `MH-09` | Nhà cung cấp & Trả nợ A/P | Xem lịch sử nhập, cảnh báo phiếu nhập sắp đến hạn trả, bấm trả nợ nhiều đợt cho từng phiếu nhập, trả hàng NCC. |
| **Sổ quỹ** | `MH-10` | Sổ quỹ Đa tài khoản | Theo dõi nhiều ví (Tiền mặt, Ngân hàng Hộ KD + ví mở rộng), tự động ghi thu/chi từ bán/nhập/trả nợ, lập phiếu chi vận hành hoặc chuyển tiền giữa các ví. |
| **Báo cáo** | `MH-11` | Lãi/Lỗ (P&L) & Buôn vs Lẻ | Tính lãi gộp, lãi ròng thật sau chi phí (gồm kiểm kho, chia chi phí cố định theo doanh thu), so sánh hiệu quả tệp Khách buôn vs Khách lẻ, xuất Excel/CSV. |
| | `MH-12` | Kho & Tuổi nợ | Báo cáo Xuất-Nhập-Tồn & giá trị kho, phân tích tuổi nợ quá hạn `A/R` & `A/P` (1-15 ngày, 16-30 ngày, >30 ngày), xuất Excel/CSV. |
| **Cài đặt** | `MH-13` | Cài đặt cửa hàng | Tài khoản Admin, 7 danh mục dùng chung, ví tiền & số dư đầu kỳ, thông tin/logo/mẫu in/VietQR, sao lưu dữ liệu. |

---

## 6. 5 "Luật thép" khi đi code (Tránh bug chết người về tiền & kho)

Nếu bạn là người viết code hoặc thiết kế DB cho dự án này, đây là 5 chỗ **tuyệt đối không được làm ẩu**:

1. **Không dùng kiểu `float` / `double` cho tiền và số lượng quy đổi:**
   Phải dùng `NUMERIC` / `DECIMAL` trong Database và thư viện tính thập phân chuẩn (hoặc làm tròn nguyên VNĐ có kiểm soát), nếu không tính chia tiền ship hay tính giá vốn sẽ bị lệch vài đồng lẻ làm sai sổ quỹ.
2. **Không xóa cứng (`DELETE`) dữ liệu đã từng giao dịch:**
   Món hàng đã từng bán hoặc ông khách từng mua mà bấm xóa thì toàn bộ báo cáo năm ngoái sẽ sập hoặc sai số. Chỉ chuyển trạng thái sang `INACTIVE` (Ngừng hoạt động / ẩn khỏi danh sách tạo đơn mới).
3. **Đơn đã hoàn thành (`COMPLETED`) thì khóa sửa trực tiếp:**
   Không cho vào đơn cũ sửa lại số lượng hay giá tiền, vì sửa như vậy làm gãy hết tồn kho và giá vốn lịch sử. Nếu khách trả hàng hoặc nhập sai → bắt buộc tạo **Phiếu trả hàng** hoặc **Phiếu kiểm kho / Phiếu thu-chi bù trừ**.
4. **Bắt buộc bọc trong `Database Transaction` + Khóa dòng (`SELECT ... FOR UPDATE`) khi chốt đơn/nhập kho:**
   Khi bấm Hoàn thành đơn hàng, 4 việc *(trừ tồn kho, lưu snapshot giá vốn, cộng tiền Sổ quỹ, ghi nợ khách)* phải **cùng thành công hoặc cùng hủy bỏ**. Tránh tuyệt đối lỗi nửa vời (ví dụ: kho trừ rồi nhưng chưa ghi tiền vào Sổ quỹ).
5. **Tách rõ "tiền thật trong ví" và "chi phí kinh doanh":**
   Chuyển tiền từ Bank cá nhân sang Tiền mặt hoặc rút tiền tiêu riêng đều làm đổi số dư ví, nhưng không được trừ vào Lãi ròng (`P&L`).

---

## 7. 10 điểm nghiệp vụ đã chốt với Chủ cửa hàng (`DECISION-01..10`)

Toàn bộ các điểm mở ban đầu đã được Chủ cửa hàng chốt thống nhất tại [BRD.md (Mục 7.1)](../01_BRD/BRD.md) và [AGENTS.md](../AGENTS.md):
1. **Áp giá:** Không cộng dồn giảm giá chồng 2 lần — tự động lấy **1 mức giá rẻ nhất (`MIN`)** có lợi cho khách (trừ khi chủ shop sửa tay).
2. **Bảng giá theo ĐVT:** Mỗi ĐVT (`Chai`, `Hộp`, `Thùng`) có giá nhóm và mốc bậc thang riêng.
3. **Kiểm soát nợ:** Vượt hạn mức hoặc quá hạn sẽ **cảnh báo đỏ & chặn mặc định**, kèm nút **"Chủ shop đồng ý cho lấy tiếp"** để duyệt ngoại lệ có lưu vết.
4. **Bỏ hóa đơn VAT:** Lược bỏ toàn bộ luồng xuất hóa đơn VAT & báo cáo tách VAT/Nội bộ; dùng giá bán trọn gói và hóa đơn bán hàng thường.
5. **Đa ví & Đặt cọc:** Thanh toán kết hợp nhiều ví trên 1 đơn; đơn giữ hàng (`CONFIRMED`) mặc định `0đ` cọc nhưng hỗ trợ thu cọc trước.
6. **Nhập hàng & Phí xe ngoài:** Hỗ trợ cả CK dòng lẫn CK tổng phiếu; phí vận chuyển thuê ngoài trả ngay từ ví Sổ quỹ (`include_in_pnl = FALSE`).
7. **Trả hàng hai chiều:** Khách trả hàng ưu tiên cấn trừ vào nợ cũ / đơn mới; có thêm nghiệp vụ Trả hàng cho NCC.
8. **Lãi ròng Buôn vs Lẻ:** Chi phí cố định dùng chung chia theo tỷ lệ doanh thu; chênh lệch kiểm kho mặc định tính vào P&L.
9. **Số dư đầu kỳ Go-live:** Chỉ nhập số dư đầu kỳ các ví tiền; không nhập công nợ cũ trước Go-live và không nhập tồn ban đầu khi tạo sản phẩm (mặc định `= 0`).
10. **Thiết bị thực tế:** Chưa dùng máy quét mã vạch hay máy in K80 — ưu tiên Mobile Responsive mượt, tìm kiếm không dấu, xuất PDF Zalo và in giấy A4/A5.
