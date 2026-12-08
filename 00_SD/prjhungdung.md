# **ĐẶC TẢ CHỨC NĂNG ỨNG DỤNG KẾ TOÁN BÁN BUÔN – BÁN LẺ & QUẢN LÝ KHO**

Tài liệu kỹ thuật và phân tích nghiệp vụ hệ thống quản lý chuỗi cung ứng, kế toán bán hàng đa kênh và kiểm soát kho nội địa.

# **1\. Quản lý Tệp khách hàng & Bảng giá đa cấp (Pricing Tiers)**

Phân hệ đóng vai trò trung tâm trong việc định danh đối tác, phân tách hành vi mua sắm và áp dụng chính sách giá tự động cho từng phân khúc thương mại.

## **Phân nhóm đối tác thương mại**

* Khách lẻ (B2C): Khách vãng lai, mua số lượng nhỏ lẻ phục vụ tiêu dùng trực tiếp.  
* Thợ / Gara dịch vụ: Đối tượng kỹ thuật mua linh kiện định kỳ với tần suất cao, cần chính sách giá ưu đãi riêng.  
* Đại lý cấp 1: Kênh phân phối chính thức, hưởng mức chiết khấu thương mại cao nhất và chính sách công nợ định kỳ.  
* Khách sỉ số lượng lớn: Khách hàng mua đứt theo lô lớn với thỏa thuận giá theo khối lượng (Bulk orders).

## **Thiết lập cơ chế đa bảng giá trên một mã hàng**

* Cho phép cấu hình đồng thời các trường giá trên cùng một bản ghi sản phẩm (SKU): Giá bán lẻ niêm yết, Giá bán buôn cố định theo cấp đối tác.  
* Bảng giá bậc thang theo số lượng (Tiered Pricing): Thiết lập ngưỡng tự động áp giá (ví dụ: mua từ 10 đơn vị áp dụng Giá sỉ 1; mua từ 50 đơn vị áp dụng Giá sỉ 2).  
* Chính sách giá chiết khấu đặc biệt (Custom Price Matrix): Cho phép gán tỷ lệ chiết khấu cố định (%) hoặc bảng giá riêng theo từng khách hàng trung thành.

## **Quản lý thông tin xuất hóa đơn**

tự xuất hóa đơn ra cho khách, tính tiền theo đơn giá từng cấp bậc khách hàng theo mỗi sản phẩm và số lượng

# **2\. Nghiệp vụ Nhập hàng & Tính giá vốn (Purchasing & COGS)**

Kiểm soát chi tiết quá trình thu mua hàng hóa nội địa, hạch toán chính xác chi phí cấu thành nên giá trị kho và cân bằng dòng tiền phải trả đối tác.

## **Lập và xử lý phiếu nhập kho nội địa**

* Khai báo số lượng nhập, đơn giá mua từ Nhà cung cấp (Vendor Cost).  
* Tự động phân bổ các chi phí mua hàng phát sinh (Cước vận chuyển nội địa, phí bốc dỡ hàng, chi phí trung chuyển) vào từng mặt hàng theo tiêu chí giá trị hoặc số lượng.  
* Khấu trừ chiết khấu thương mại trực tiếp từ nhà cung cấp trước khi hạch toán vào kho hàng.

## **Cập nhật giá vốn bình quân liên hoàn (Moving Average Cost)**

* Áp dụng thuật toán tính giá vốn Bình quân gia quyền tức thời sau mỗi giao dịch nhập kho:  
  * \$Giá\_vốn\_mới \= \\frac{(Tồn\_cũ \\times Giá\_vốn\_cũ) \+ (Số\_lượng\_mới \\times Đơn\_giá\_nhập\_thực\_tế)}{Tồn\_cũ \+ Số\_lượng\_mới}\$  
* Đảm bảo mọi giao dịch xuất kho sau thời điểm nhập đều ghi nhận đúng giá vốn thực tế, phản ánh chính xác biên lợi nhuận gộp theo thời gian thực.

## **Quản lý công nợ nhà cung cấp (Accounts Payable \- A/P)**

* Theo dõi sổ phụ công nợ chi tiết theo từng đối tác cung ứng.  
* Kiểm soát kỳ hạn thanh toán (Payment Terms), cảnh báo hóa đơn đến hạn và quá hạn thanh toán.  
* Ghi nhận lịch sử chi trả công nợ nhiều đợt đối ứng với từng chứng từ nhập hàng cụ thể.

# **3\. Nghiệp vụ Bán hàng Buôn/Lẻ & Công nợ Phải thu (Sales & A/R)**

Hệ thống hóa quy trình xử lý đơn hàng, tự động hóa tính toán thương mại và kiểm soát luồng tài chính phải thu khách hàng.

## **Xử lý đơn hàng thông minh (Smart Sales Order)**

* Nhận diện bảng giá tự động: Ngay khi chọn thông tin khách hàng, giao diện đơn hàng tự động tải bảng giá áp dụng tương ứng (Lẻ, Thợ/Gara, Sỉ 1, Sỉ 2).  
* Trừ tồn kho tức thời: Khi đơn hàng chuyển trạng thái "Đã xác nhận", hệ thống lập tức khóa lượng tồn tương ứng để ngăn chặn việc bán âm kho.

## **Hỗ trợ đa đơn vị tính linh hoạt (Multi-UOM Sales)**

* Hỗ trợ người dùng chọn đơn vị xuất bán ngay trên từng dòng sản phẩm của phiếu bán hàng.  
* Tự động áp giá bán theo đơn vị tính tương ứng (ví dụ: bán lẻ theo "Cái/Chai", bán sỉ theo "Hộp/Thùng") và quy đổi tương đương về đơn vị lưu kho cơ sở.

## **Phân luồng dòng tiền và kiểm soát hạn mức nợ (A/R)**

* Phân luồng đơn bán lẻ: Bắt buộc xác nhận thanh toán toàn bộ giá trị đơn qua các phương thức tiền mặt hoặc chuyển khoản trước khi xuất kho.  
* Phân luồng đơn bán buôn:  
  * Cho phép hạch toán ghi nhận công nợ vào sổ nợ của khách hàng.  
  * Thiết lập hạn mức nợ tối đa (Credit Limit) và cảnh báo chặn xuất hàng khi đối tác vượt hạn mức công nợ hoặc có nợ quá hạn.  
  * Hỗ trợ nghiệp vụ gạch nợ gối đầu linh hoạt theo từng đợt thanh toán của khách buôn.

## **Phân loại doanh thu hóa đơn (VAT Tagging)**

* Bổ sung trường đánh dấu (Flag) "Xuất hóa đơn VAT" trên từng đơn hàng.  
* Tách biệt rõ ràng luồng dữ liệu bán hàng: Đơn xuất hóa đơn tài chính (phục vụ kê khai thuế theo quy định) và đơn lưu thông nội bộ, giúp trích xuất báo cáo thuế định kỳ nhanh chóng.

# **4\. Quản lý Kho & Kiểm kê (Inventory Control)**

Đảm bảo độ chính xác của số liệu kho bãi thông qua cơ chế quy đổi đóng gói tự động, phân loại trạng thái tồn trữ và quy trình kiểm kê định kỳ.

## **Cơ chế quy đổi đóng gói sỉ \- lẻ tự động**

* Khai báo hệ số quy đổi chuẩn giữa các đơn vị đo lường trên một mã sản phẩm duy nhất (ví dụ: 1 Thùng \= 12 Hộp \= 24 Chai).  
* Đồng nhất việc lưu trữ kho theo đơn vị nhỏ nhất: Nhập hàng theo thùng và bán theo chai sẽ tự động tăng/giảm tồn kho cơ sở mà không cần tạo các mã SKU độc lập gây phân tán tồn kho.

## **Phân tách trạng thái tồn kho ba cấp**

* Tồn thực tế (On-hand): Tổng số lượng hàng hóa vật lý đang có mặt tại kho.  
* Hàng giữ chỗ (Reserved): Số lượng hàng hóa đã xác nhận cho các đơn hàng bán buôn hoặc đơn hàng chờ giao.  
* Tồn khả dụng (Available): Lượng hàng thực tế còn lại có thể tiếp tục nhận đơn (\$Khả\_dụng \= Tồn\_thực\_tế \- Giữ\_chỗ\$).

## **Quy trình kiểm kho và thiết lập an toàn kho**

* Tạo phiếu kiểm kê định kỳ theo vị trí hoặc toàn kho; tự động tính chênh lệch giữa số liệu thực tế và số liệu trên phần mềm.  
* Sinh tự động các bút toán điều chỉnh tồn kho (Xuất hủy do hao hụt/hư hỏng, Nhập tăng do thừa hàng kiểm kê).  
* Thiết lập định mức tồn kho tối thiểu (Min-Stock) và tối đa (Max-Stock) cho từng SKU; kích hoạt cảnh báo khi tồn kho chạm ngưỡng an toàn.

**5\. Gắn ảnh sản phẩm và vị trí để của từng sản phẩm**

## **6\. Sổ quỹ Thu – Chi & Báo cáo Lãi/Lỗ thực tế**

* **Sổ quỹ đa tài khoản: Quản lý riêng dòng tiền mặt tại quầy, tài khoản ngân hàng cá nhân và tài khoản hộ kinh doanh/công ty.**  
* **Báo cáo lợi nhuận theo phân khúc: Ngoài tổng doanh thu và lãi ròng sau khi trừ chi phí vận hành (ship nội thành, đóng gói, mặt bằng), báo cáo cần bóc tách được tệp khách buôn hay tệp khách lẻ đang mang lại lợi nhuận thực tế cao hơn, kèm tính năng xuất dữ liệu ra Excel/CSV để đối chiếu khi cần.**

