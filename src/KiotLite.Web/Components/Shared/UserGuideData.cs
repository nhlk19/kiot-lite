using System.Globalization;
using System.Text;

namespace KiotLite.Web.Components.Shared;

/// <summary>
/// Một dòng tra cứu nhanh "Muốn làm gì → Vào đâu?".
/// </summary>
public sealed record GuideQuickLookup(
    string Need,
    string MenuPath,
    string Href,
    string SectionId);

/// <summary>
/// Một bước thao tác được đánh số khớp với vòng tròn số trên ảnh chụp màn hình.
/// </summary>
public sealed record GuideStep(
    int Number,
    string Action,
    string Detail);

/// <summary>
/// Tọa độ phần trăm của từng số bước trên ảnh chụp màn hình (khớp ảnh 1440x900).
/// </summary>
public sealed record GuideCalloutSpot(
    int StepNumber,
    double LeftPct,
    double TopPct,
    double WidthPct,
    double HeightPct,
    double BadgeXPct,
    double BadgeYPct);

/// <summary>
/// Ảnh chụp màn hình thực tế có đánh số chỉ dẫn từng bước.
/// </summary>
public sealed record GuideScreenshot(
    string ImageUrl,
    string Caption,
    string AltText,
    IReadOnlyList<GuideCalloutSpot> Spots);

/// <summary>
/// Một luồng hướng dẫn ngắn gọn, đánh số từng bước khớp với ảnh minh họa.
/// </summary>
public sealed record GuideSection(
    string Id,
    string NavTitle,
    string Title,
    string WhereToGo,
    string TargetHref,
    string TargetLabel,
    string Summary,
    IReadOnlyList<GuideStep> Steps,
    string? Example,
    string? Tip,
    IReadOnlyList<GuideScreenshot> Screenshots);

public static class UserGuideData
{
    public static readonly IReadOnlyList<GuideQuickLookup> QuickLookups =
    [
        new("Bán hàng, tính tiền, in hóa đơn gửi Zalo", "Bán hàng → Bán hàng tại quầy", "/pos", "ban-hang"),
        new("Xem đơn cũ, giao đơn giữ hàng, khách trả hàng", "Bán hàng → Đơn hàng & Trả hàng", "/orders", "don-hang"),
        new("Thêm hàng mới, cài Thùng/Chai, cài giá bán buôn", "Kho hàng → Thêm / Sửa Sản phẩm", "/products/create", "san-pham"),
        new("Xem tồn kho, vị trí kệ, số giữ chỗ, xuất Excel", "Kho hàng → Danh sách Sản phẩm", "/products", "san-pham"),
        new("Nhập hàng từ NCC, chia tiền xe, trả hàng lỗi NCC", "Đối tác → Nhập & Trả Nhà cung cấp", "/purchases", "nhap-hang"),
        new("Đếm lại hàng trên kệ & chốt số tồn thực tế", "Kho hàng → Kiểm kho", "/inventory/stock-takes", "kiem-kho"),
        new("Cài giá riêng cho khách quen & thu tiền nợ", "Đối tác → Khách hàng & Thu nợ", "/customers", "cong-no"),
        new("Xem nợ Nhà cung cấp & trả nợ từ nhiều ví", "Đối tác → Nhà cung cấp & Trả nợ", "/suppliers", "cong-no"),
        new("Xem tiền từng ví, ghi chi phí điện nước, chuyển ví", "Sổ quỹ", "/cashbook", "so-quy"),
        new("Xem tháng này lãi ròng bao nhiêu (Lẻ vs Buôn)", "Báo cáo → Báo cáo Lãi / Lỗ", "/reports/pnl", "bao-cao-sao-luu"),
        new("Xem Xuất – Nhập – Tồn & tuổi nợ cuối kỳ", "Báo cáo → Báo cáo Kho & Sổ nợ", "/reports/other", "bao-cao-sao-luu"),
        new("Xem hàng sắp hết, khách quá hạn, nợ NCC gấp", "Biểu tượng Chuông 🔔 góc trên phải", "/notifications", "bao-cao-sao-luu"),
        new("Đổi mật khẩu, thêm ví, cài VietQR & Sao lưu", "Cài đặt", "/settings", "bat-dau")
    ];

    public static readonly IReadOnlyList<GuideSection> Sections =
    [
        new(
            Id: "bat-dau",
            NavTitle: "1. Cài đặt ban đầu",
            Title: "1. Thiết lập cửa hàng lần đầu",
            WhereToGo: "Cài đặt (menu trên cùng)",
            TargetHref: "/settings",
            TargetLabel: "Mở Cài đặt",
            Summary: "Cài thông tin cửa hàng, tạo các ví tiền ban đầu và mã QR chuyển khoản để sẵn sàng bán hàng.",
            Steps:
            [
                new(1, "Tài khoản", "Đổi tên hiển thị, SĐT và mật khẩu mới (tối thiểu 6 ký tự)."),
                new(2, "Danh mục dùng chung", "Kiểm tra/thêm Nhóm hàng, Vị trí kệ, Đơn vị mẫu, Chi phí, Ngân hàng."),
                new(3, "Ví tiền", "Tạo ví Tiền mặt, Ngân hàng, Ví điện tử và nhập số tiền đang có ban đầu."),
                new(4, "Cửa hàng & VietQR", "Điền tên shop, Logo, khổ in (A5/A4/K80), số tài khoản để tạo sẵn mã QR."),
                new(5, "Sao lưu dữ liệu", "Bấm tải file sao lưu mỗi tuần để giữ an toàn dữ liệu và ảnh.")
            ],
            Example: "Két có 15.000.000đ, BIDV có 85.000.000đ → nhập vào Số dư đầu kỳ ở bước ③ để Sổ quỹ khớp tiền thật.",
            Tip: "Không cần nhập tồn kho ban đầu lúc tạo sản phẩm — tồn kho sẽ tự tăng khi Nhập hàng hoặc Kiểm kho.",
            Screenshots:
            [
                new(
                    "/images/guide/15-settings.png",
                    "Số ①–⑤ trên ảnh tương ứng 5 thẻ thiết lập trong Cài đặt.",
                    "Ảnh đánh số màn hình Cài đặt",
                    [
                        new(1, 2.43, 15.11, 7.6, 5.67, 5.19, 19.89),
                        new(2, 9.89, 15.11, 13.62, 5.67, 15.65, 19.89),
                        new(3, 23.37, 15.11, 6.38, 5.67, 25.51, 19.89),
                        new(4, 29.6, 15.11, 12.09, 5.67, 34.61, 19.89),
                        new(5, 41.55, 15.11, 10.17, 5.67, 45.6, 19.89)
                    ])
            ]),

        new(
            Id: "san-pham",
            NavTitle: "2. Hàng hóa & Giá",
            Title: "2. Quản lý Sản phẩm, Đơn vị & Bảng giá",
            WhereToGo: "Kho hàng → Danh sách Sản phẩm / Thêm Sản phẩm",
            TargetHref: "/products",
            TargetLabel: "Mở Sản phẩm",
            Summary: "Tìm hàng nhanh theo tên/kệ không dấu, cài quy đổi Thùng/Hộp/Chai và giá mua nhiều (tồn mặc định = 0).",
            Steps:
            [
                new(1, "Tìm & Lọc (Danh sách)", "Gõ tên hoặc tên kệ không dấu (VD: ke a1), lọc hàng sắp hết hoặc đang giữ."),
                new(2, "Thêm mới / Nhiều món", "Bấm + Thêm sản phẩm (1 món), + Thêm nhiều sản phẩm, hoặc Nhân bản trên dòng."),
                new(3, "Thông tin chung & Ảnh", "Nhập tên, chọn nhóm hàng, vị trí kệ, mức cảnh báo ít hàng và chọn ảnh."),
                new(4, "Đơn vị bán", "Chọn đơn vị nhỏ nhất (Chai), rồi thêm Hộp (4 Chai), Thùng (24 Chai)."),
                new(5, "Bảng giá", "Đặt giá lẻ từng đơn vị và thêm mốc mua nhiều giảm giá (tự chọn 1 giá rẻ nhất)."),
                new(6, "Lưu sản phẩm", "Bấm Lưu & Về danh sách (hoặc Lưu & Thêm tiếp).")
            ],
            Example: "Castrol giá lẻ 120.000đ/Chai, mua từ 24 Chai còn 94.000đ, khách quen có giá riêng 92.000đ → máy tự lấy 92.000đ (không giảm chồng 2 lần).",
            Tip: "Mặt hàng đã có nhập/bán sẽ khóa Đơn vị nhỏ nhất để giữ đúng tồn kho và giá vốn.",
            Screenshots:
            [
                new(
                    "/images/guide/05-products.png",
                    "Bước ①–②: Tìm lọc theo kệ/tồn kho và thêm 1 hoặc nhiều sản phẩm.",
                    "Ảnh đánh số Danh sách Sản phẩm",
                    [
                        new(1, 1.11, 15.56, 96.74, 8.44, 0.97, 15.33),
                        new(2, 74.56, 9.33, 23.29, 5.11, 73.86, 12.89)
                    ]),
                new(
                    "/images/guide/06-product-form.png",
                    "Bước ③–⑥: Điền thông tin chung, đơn vị quy đổi, bảng giá rồi bấm Lưu.",
                    "Ảnh đánh số Thêm và Sửa Sản phẩm",
                    [
                        new(3, 2.43, 15.67, 13.7, 5.67, 8.24, 20.44),
                        new(4, 15.99, 15.67, 8.33, 5.67, 19.11, 20.44),
                        new(5, 24.18, 15.67, 7.4, 5.67, 26.84, 20.44),
                        new(6, 87.83, 9.33, 11.06, 5.11, 87.14, 12.89)
                    ])
            ]),

        new(
            Id: "nhap-hang",
            NavTitle: "3. Nhập & Trả NCC",
            Title: "3. Nhập hàng & Trả hàng Nhà cung cấp",
            WhereToGo: "Đối tác → Nhập & Trả Nhà cung cấp",
            TargetHref: "/purchases",
            TargetLabel: "Mở Nhập hàng",
            Summary: "Nhập hàng tăng tồn kho, tự tính giá vốn bình quân (sau chiết khấu & tiền xe) và ghi nợ NCC.",
            Steps:
            [
                new(1, "Chọn Nhà cung cấp", "Chọn NCC, ngày nhập và kỳ hạn trả để máy tự tính ngày hẹn trả nợ."),
                new(2, "Nhập hàng & Giảm dòng", "Chọn hàng, đơn vị (Thùng/Chai), số lượng, giá nhập và chiết khấu từng dòng."),
                new(3, "Giảm cả phiếu & Tiền xe", "Nhập giảm giá tổng phiếu (VNĐ/%) và tiền xe/bốc dỡ (trả cùng NCC hoặc trả riêng ví)."),
                new(4, "Thanh toán & Hoàn thành", "Chọn ví trả trước (nếu có) rồi bấm Hoàn thành nhập kho (hoặc Lưu nháp)."),
                new(5, "Trả hàng NCC (Thẻ 2)", "Chuyển sang thẻ 2 khi cần trả hàng lỗi để trừ nợ hoặc nhận tiền về ví.")
            ],
            Example: "Nhập 20.000.000đ, NCC bớt cả phiếu 500.000đ + tiền xe trả riêng nhà xe 400.000đ → giá vốn tính trên 19.900.000đ; 400k tiền xe không tính trùng vào Lãi/Lỗ.",
            Tip: "Kiểm tra cột Giá vốn trung bình ngay trên bảng trước khi bấm Hoàn thành nhập kho.",
            Screenshots:
            [
                new(
                    "/images/guide/08-purchases.png",
                    "Bước ①–⑤: Chọn NCC, điền dòng hàng, chiết khấu/tiền xe và Hoàn thành.",
                    "Ảnh đánh số Nhập hàng và Trả NCC",
                    [
                        new(1, 2.43, 22.56, 94.1, 7.75, 2.29, 19.67),
                        new(2, 86.85, 31.19, 9.68, 4.44, 86.16, 34.08),
                        new(3, 2.43, 48.92, 46.77, 36.97, 2.29, 46.25),
                        new(4, 83.31, 78.67, 11.9, 5.11, 82.2, 76.22),
                        new(5, 12.57, 15.67, 13.71, 5.67, 18.39, 20.44)
                    ])
            ]),

        new(
            Id: "ban-hang",
            NavTitle: "4. Bán hàng & In",
            Title: "4. Bán hàng tại quầy & Xuất Hóa đơn Zalo",
            WhereToGo: "Bán hàng → Bán hàng tại quầy",
            TargetHref: "/pos",
            TargetLabel: "Mở Quầy Bán hàng",
            Summary: "Tính tiền nhanh trên máy tính hoặc điện thoại, tự áp giá rẻ nhất, chia nhiều ví và tải PDF gửi Zalo.",
            Steps:
            [
                new(1, "Tìm hàng / Mã vạch", "Gõ tên hoặc tên kệ không dấu để thêm vào giỏ (bật Mã vạch nếu gõ mã + Enter)."),
                new(2, "Chỉnh đơn vị & Giá", "Đổi Thùng/Chai, số lượng; bấm thẳng vào ô Đơn giá nếu muốn sửa tay (bấm Auto để hoàn lại)."),
                new(3, "Chọn khách hàng", "Để Khách lẻ hoặc tìm khách buôn (có nút + Thêm nhanh khách nếu là khách mới)."),
                new(4, "Thu tiền nhiều ví", "Bấm Trả đủ / Ghi nợ, hoặc bấm + Thêm ví để chia Tiền mặt + Chuyển khoản."),
                new(5, "Chốt đơn", "Lưu nháp, Giữ hàng (cọc 0đ hoặc cọc trước), hoặc Hoàn thành & Xuất Hóa đơn."),
                new(6, "Chọn khổ in", "Trên cửa sổ Hóa đơn, chọn khổ A5, A4 hoặc K80."),
                new(7, "Kiểm tra nợ & QR", "Đối chiếu dòng Nợ cũ – Tổng nợ mới và mã QR chuyển khoản."),
                new(8, "Gửi Zalo / In", "Bấm Tải PDF (Gửi Zalo) hoặc In ngay.")
            ],
            Example: "Đơn 5.200.000đ: thu 2.000.000đ Tiền mặt + 1.200.000đ BIDV, còn 2.000.000đ tự cộng vào nợ khách.",
            Tip: "Nếu khách vượt hạn mức/nợ quá hạn, máy báo đỏ chặn lại — chủ shop tick \"Chủ shop đồng ý cho lấy tiếp\" để duyệt ngoại lệ.",
            Screenshots:
            [
                new(
                    "/images/guide/02-pos.png",
                    "Bước ①–⑤: Tìm hàng, sửa giỏ, chọn khách, chia ví và chốt đơn.",
                    "Ảnh đánh số Bán hàng tại quầy",
                    [
                        new(1, 2.43, 16, 37.26, 5.56, 2.15, 13.11),
                        new(2, 1.18, 22.33, 57.15, 41.31, 0.9, 19.44),
                        new(3, 86.11, 16, 10.42, 4.44, 85.41, 18.89),
                        new(4, 61.32, 67.08, 34.17, 4.44, 61.04, 64.42),
                        new(5, 60.28, 93.53, 36.25, 5.78, 60, 90.86)
                    ]),
                new(
                    "/images/guide/03-invoice-preview.png",
                    "Bước ⑥–⑧: Chọn khổ giấy, kiểm tra nợ/QR và tải PDF gửi Zalo.",
                    "Ảnh đánh số Xem trước Hóa đơn",
                    [
                        new(6, 21.77, 19.07, 16.19, 5.22, 28.82, 23.4),
                        new(7, 61.56, 64.93, 6.39, 10.22, 60.17, 63.15),
                        new(8, 19.34, 82.82, 60.28, 8.33, 19.34, 82.38)
                    ])
            ]),

        new(
            Id: "don-hang",
            NavTitle: "5. Đơn & Trả hàng",
            Title: "5. Theo dõi Đơn hàng & Khách trả hàng",
            WhereToGo: "Bán hàng → Đơn hàng & Trả hàng",
            TargetHref: "/orders",
            TargetLabel: "Mở Đơn hàng",
            Summary: "Xem lại đơn cũ, giao đơn đang giữ hàng (thu thêm cọc / hủy cọc) và lập phiếu Khách trả hàng.",
            Steps:
            [
                new(1, "Tìm & Lọc đơn", "Tìm mã đơn/tên khách; lọc theo Nháp, Đang giữ hàng, Hoàn thành hoặc ngày."),
                new(2, "Chi tiết & Giữ hàng", "Bấm Chi tiết để sửa đơn Nháp, thu thêm cọc, xuất kho giao hàng hoặc hủy giữ hàng."),
                new(3, "In lại & Trả hàng", "Bấm PDF / In để tải lại hóa đơn, hoặc Trả hàng (trừ nợ cũ / giữ trừ đơn sau / hoàn tiền).")
            ],
            Example: "Khách trả 2 Thùng hàng 2.400.000đ chọn \"Giữ trừ đơn sau\" → lần mua tiếp chỉ cần tick là trừ thẳng 2.400.000đ.",
            Tip: "Khi hủy đơn giữ hàng, số hàng giữ chỗ tự động nhả ra để bán cho khách khác.",
            Screenshots:
            [
                new(
                    "/images/guide/04-orders.png",
                    "Bước ①–③: Lọc trạng thái, mở Chi tiết giữ hàng và bấm PDF / In hoặc Trả hàng.",
                    "Ảnh đánh số Đơn hàng và Trả hàng",
                    [
                        new(1, 1.11, 15.56, 96.74, 8.44, 0.97, 15.33),
                        new(2, 91.9, 45.11, 4.91, 4.44, 90.23, 45.67),
                        new(3, 76.32, 72.53, 21.46, 7.83, 74.65, 74.78)
                    ])
            ]),

        new(
            Id: "cong-no",
            NavTitle: "6. Khách & NCC",
            Title: "6. Cài giá riêng, Thu nợ Khách & Trả nợ NCC",
            WhereToGo: "Đối tác → Khách hàng & Thu nợ / Nhà cung cấp & Trả nợ",
            TargetHref: "/customers",
            TargetLabel: "Mở Khách hàng",
            Summary: "Cài giá ưu đãi riêng từng khách, thu nợ tự động từ đơn cũ nhất và trả nợ Nhà cung cấp nhiều ví.",
            Steps:
            [
                new(1, "Tìm & Thêm khách", "Tìm theo tên/SĐT, lọc khách đang nợ/quá hạn hoặc bấm + Thêm khách hàng."),
                new(2, "Chi tiết & Giá riêng", "Bấm Chi tiết → thẻ Giá riêng để cài giá ưu đãi từng sản phẩm cho khách."),
                new(3, "Thu nợ Khách hàng", "Bấm Thu nợ, chọn ví nhận tiền rồi chọn tự động từ đơn cũ nhất hoặc tự chọn đơn."),
                new(4, "Tìm & Thêm NCC", "Vào Nhà cung cấp để lọc NCC đang nợ/quá hạn hoặc tạo mới."),
                new(5, "Sổ nợ & Trả nợ NCC", "Bấm Sổ nợ & Trả nợ, dùng + Thêm ví chi kết hợp nếu trả bằng nhiều ví.")
            ],
            Example: "Khách nợ đơn cũ 5tr + đơn mới 8tr, nay trả 6tr → tự gạch hết đơn 5tr và trừ 1tr vào đơn 8tr.",
            Tip: "Lọc \"Đang quá hạn\" để ưu tiên nhắc khách trả nợ và thanh toán đúng hẹn cho NCC.",
            Screenshots:
            [
                new(
                    "/images/guide/09-customers.png",
                    "Bước ①–③: Tìm lọc khách, vào Chi tiết cài giá riêng và bấm Thu nợ.",
                    "Ảnh đánh số Khách hàng và Thu nợ",
                    [
                        new(1, 87.77, 9.33, 11.12, 5.11, 87.08, 12.89),
                        new(2, 92.94, 31.19, 4.91, 4.44, 91.27, 31.75),
                        new(3, 93, 38.14, 4.85, 4.44, 94.38, 41.69)
                    ]),
                new(
                    "/images/guide/10-suppliers.png",
                    "Bước ④–⑤: Theo dõi Nhà cung cấp và mở Sổ nợ & Trả nợ nhiều ví.",
                    "Ảnh đánh số Nhà cung cấp và Trả nợ",
                    [
                        new(4, 86.83, 9.33, 12.06, 5.11, 86.13, 12.89),
                        new(5, 84.59, 31.19, 7.91, 4.44, 82.92, 31.75)
                    ])
            ]),

        new(
            Id: "kiem-kho",
            NavTitle: "7. Kiểm kho",
            Title: "7. Kiểm kho theo Vị trí kệ & Chốt số lượng",
            WhereToGo: "Kho hàng → Kiểm kho",
            TargetHref: "/inventory/stock-takes",
            TargetLabel: "Mở Kiểm kho",
            Summary: "Đếm hàng thực tế trên từng kệ theo bất kỳ đơn vị nào và chốt lại tồn kho đúng.",
            Steps:
            [
                new(1, "Tạo phiếu mới", "Bấm + Tạo phiếu kiểm kho mới ở góc trên phải."),
                new(2, "Chọn phạm vi & Tải", "Chọn Toàn kho, Nhóm hàng hoặc 1 Vị trí kệ (VD: Kệ A1) rồi bấm Tải danh sách hàng."),
                new(3, "Nhập số đếm thực tế", "Chọn đơn vị Thùng/Hộp/Chai tùy ý và điền số đếm được trên kệ."),
                new(4, "Lưu tạm / Chốt kiểm", "Bấm Lưu tạm nếu chưa đếm xong; bấm Hoàn thành & Chốt kiểm kho để cập nhật tồn.")
            ],
            Example: "Máy báo 18 Cái (đang giữ 10 Cái cho khách), đếm thật còn 16 Cái → chốt về 16 Cái, hao hụt 2 Cái tự vào Lãi/Lỗ.",
            Tip: "Không thể chốt số thực tế thấp hơn số đang giữ chỗ cho khách hẹn lấy.",
            Screenshots:
            [
                new(
                    "/images/guide/07-stock-takes.png",
                    "Bước ①–④: Tạo phiếu, chọn kệ tải hàng, điền số đếm và Chốt kiểm kho.",
                    "Ảnh đánh số Kiểm kho",
                    [
                        new(1, 85.03, 9.33, 13.86, 5.11, 84.34, 12.89),
                        new(2, 78.41, 26.19, 19.16, 5.11, 86.95, 30.42),
                        new(3, 39.81, 32.19, 57.76, 14.64, 39.67, 29.31),
                        new(4, 81.36, 49.17, 15.03, 5.11, 80.25, 46.72)
                    ])
            ]),

        new(
            Id: "so-quy",
            NavTitle: "8. Sổ quỹ Thu - Chi",
            Title: "8. Sổ quỹ Thu – Chi & Chuyển ví",
            WhereToGo: "Sổ quỹ (menu trên cùng)",
            TargetHref: "/cashbook",
            TargetLabel: "Mở Sổ quỹ",
            Summary: "Xem tiền từng ví, ghi thu/chi ngoài bán hàng (mặt bằng, điện nước...) và chuyển tiền giữa các ví.",
            Steps:
            [
                new(1, "Xem số dư ví", "Kiểm tra số tiền hiện có của từng ví và Tổng quỹ ở đầu trang."),
                new(2, "Lập Phiếu thu / chi", "Bấm + Lập Phiếu chi (tiền nhà, điện nước...) và chọn đúng phạm vi Dùng chung/Lẻ/Buôn."),
                new(3, "Chuyển tiền giữa ví", "Bấm ⇄ Chuyển tiền giữa các ví khi nộp tiền mặt vào ngân hàng (hoặc rút về quầy)."),
                new(4, "Lọc & Xuất Excel", "Lọc theo ví, loại thu/chi, ngày hoặc bấm Xuất Excel.")
            ],
            Example: "Nộp 10.000.000đ từ Tiền mặt sang BIDV → Tiền mặt -10tr, BIDV +10tr, Tổng quỹ và Lãi/Lỗ giữ nguyên.",
            Tip: "Chọn đúng nhóm Dùng chung / Khách lẻ / Khách buôn khi lập phiếu chi để Báo cáo Lãi/Lỗ chia chuẩn.",
            Screenshots:
            [
                new(
                    "/images/guide/11-cashbook.png",
                    "Bước ①–④: Xem ví, lập phiếu thu/chi, chuyển ví và lọc xuất Excel.",
                    "Ảnh đánh số Sổ quỹ Thu - Chi",
                    [
                        new(1, 1.11, 15.56, 96.74, 13.64, 0.97, 15.33),
                        new(2, 88.66, 9.33, 9.19, 5.11, 92.21, 13.56),
                        new(3, 65.63, 9.33, 13.63, 5.11, 71.41, 13.56),
                        new(4, 1.11, 30.08, 96.74, 13.78, 0.97, 29.86)
                    ])
            ]),

        new(
            Id: "bao-cao-sao-luu",
            NavTitle: "9. Báo cáo & Cảnh báo",
            Title: "9. Tổng quan, Báo cáo Lãi / Lỗ, Kho Nợ & Cảnh báo",
            WhereToGo: "Tổng quan / Báo cáo / Chuông thông báo 🔔",
            TargetHref: "/reports/pnl",
            TargetLabel: "Mở Báo cáo Lãi / Lỗ",
            Summary: "Theo dõi doanh thu, lời lỗ tách riêng Lẻ–Buôn, Xuất–Nhập–Tồn, tuổi nợ và xử lý cảnh báo gấp.",
            Steps:
            [
                new(1, "4 thẻ & Số dư ví", "Mỗi sáng xem nhanh 4 thẻ doanh thu/nợ hôm nay và tiền hiện có trong các ví."),
                new(2, "Chuông 🔔 & Dấu ?", "Bấm 🔔 xem cảnh báo gấp; bấm ? góc trên phải xem hướng dẫn từng màn hình."),
                new(3, "Chọn kỳ Lãi / Lỗ", "Mở Báo cáo Lãi / Lỗ, chọn Hôm nay, 7 ngày, Tháng này hoặc Quý này."),
                new(4, "Đối chiếu Lẻ & Buôn", "Xem Doanh thu, Vốn, Chi phí cố định (tự chia theo tỷ lệ doanh thu) và Lãi ròng."),
                new(5, "Xuất Excel Lãi / Lỗ", "Bấm Xuất Excel góc trên phải để tải bảng chi tiết về máy."),
                new(6, "Báo cáo Kho & Sổ nợ", "Xem Xuất – Nhập – Tồn theo kệ (Thẻ 1), Tuổi nợ Khách/NCC (Thẻ 2) và Xuất Excel."),
                new(7, "Xử lý Hòm Thông báo", "Lọc theo thẻ tồn kho/quá hạn rồi bấm Xử lý hoặc Đã xem hết.")
            ],
            Example: "Chi phí mặt bằng 10tr: Khách lẻ chiếm 40% doanh thu, Khách buôn 60% → Lãi/Lỗ tự chia 4tr sang Lẻ và 6tr sang Buôn.",
            Tip: "Cuối mỗi tuần vào Cài đặt → 5. Sao lưu dữ liệu để tải bản dự phòng về máy.",
            Screenshots:
            [
                new(
                    "/images/guide/01-dashboard.png",
                    "Bước ①–②: Xem 4 thẻ chỉ số, số dư ví và nút Chuông 🔔 / ? góc phải.",
                    "Ảnh đánh số Tổng quan",
                    [
                        new(1, 1.11, 15.56, 97.78, 14.36, 1.25, 15.33),
                        new(2, 82.01, 1.33, 3.19, 5.11, 81.04, 4.89)
                    ]),
                new(
                    "/images/guide/12-reports-pnl.png",
                    "Bước ③–⑤: Chọn kỳ, đối chiếu Lãi ròng Lẻ–Buôn và Xuất Excel.",
                    "Ảnh đánh số Báo cáo Lãi / Lỗ",
                    [
                        new(3, 55.89, 9.33, 34.07, 5.22, 71.89, 13.67),
                        new(4, 1.11, 17.14, 96.74, 14.36, 1.25, 17.36),
                        new(5, 90.87, 9.39, 6.98, 5.11, 90.17, 12.94)
                    ]),
                new(
                    "/images/guide/13-reports-other.png",
                    "Bước ⑥: Xem Xuất – Nhập – Tồn, Tuổi nợ Khách/NCC và Xuất Excel.",
                    "Ảnh đánh số Báo cáo Kho và Sổ nợ",
                    [
                        new(6, 1.18, 15.67, 96.6, 5.78, 48.44, 20.56)
                    ]),
                new(
                    "/images/guide/14-notifications.png",
                    "Bước ⑦: Lọc nhanh cảnh báo và bấm Xử lý hoặc Đã xem hết.",
                    "Ảnh đánh số Hòm Thông báo",
                    [
                        new(7, 1.11, 17.14, 96.74, 13.56, 0.97, 16.92)
                    ])
            ])
    ];

    public static string NormalizeForSearch(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var normalized = input.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch == 'đ' ? 'd' : ch);
            }
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    public static bool MatchesQuery(GuideSection section, string normalizedQuery)
    {
        if (string.IsNullOrEmpty(normalizedQuery))
            return true;

        if (ContainsNorm(section.Title, normalizedQuery)
            || ContainsNorm(section.Summary, normalizedQuery)
            || ContainsNorm(section.WhereToGo, normalizedQuery)
            || ContainsNorm(section.Example, normalizedQuery)
            || ContainsNorm(section.Tip, normalizedQuery))
        {
            return true;
        }

        return section.Steps.Any(step =>
            ContainsNorm(step.Action, normalizedQuery) || ContainsNorm(step.Detail, normalizedQuery));
    }

    public static bool MatchesQuery(GuideQuickLookup item, string normalizedQuery)
    {
        if (string.IsNullOrEmpty(normalizedQuery))
            return true;

        return ContainsNorm(item.Need, normalizedQuery)
            || ContainsNorm(item.MenuPath, normalizedQuery);
    }

    private static bool ContainsNorm(string? text, string normalizedQuery) =>
        !string.IsNullOrEmpty(text)
        && NormalizeForSearch(text).Contains(normalizedQuery, StringComparison.Ordinal);
}
