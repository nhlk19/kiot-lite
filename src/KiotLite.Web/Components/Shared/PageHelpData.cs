namespace KiotLite.Web.Components.Shared;

/// <summary>
/// Mô tả ngắn gọn từng khu vực/nút trên màn hình (hiển thị trong popup ?).
/// </summary>
public sealed record PageHelpFeature(string Name, string Description);

/// <summary>
/// Dữ liệu trợ giúp nhanh cho từng màn hình khi bấm nút ? ở góc trên bên phải.
/// </summary>
public sealed record PageHelpInfo(
    string Key,
    string Title,
    string Purpose,
    IReadOnlyList<PageHelpFeature> Features,
    IReadOnlyList<string> Tips,
    string GuideSectionId);

public static class PageHelpData
{
    public static readonly IReadOnlyList<PageHelpInfo> AllPages =
    [
        new(
            Key: "menu",
            Title: "Danh mục tính năng",
            Purpose: "Mở nhanh toàn bộ các màn hình quản lý cửa hàng, tìm kiếm không dấu và cài đặt tài khoản trên điện thoại.",
            Features:
            [
                new("Thẻ cửa hàng & Tài khoản", "Xem tên cửa hàng, chủ shop và mở nhanh mục đổi mật khẩu, thông tin tài khoản."),
                new("Ô tìm kiếm nhanh", "Gõ tên hàng, vị trí kệ, khách hàng hoặc mã đơn không dấu để đi thẳng tới màn hình cần xem."),
                new("Lưới nhóm tính năng", "Các chức năng được chia gọn theo nhóm Đối tác & Sổ quỹ, Báo cáo & Hệ thống."),
                new("Nhắc việc & Đăng xuất", "Hiện ngay số cảnh báo tồn kho, khách quá hạn, nợ nhà cung cấp cần xử lý và nút đăng xuất.")
            ],
            Tips:
            [
                "Từ bất kỳ màn hình nào trên điện thoại, chạm nút Danh mục ở thanh dưới để quay về trang này."
            ],
            GuideSectionId: "bat-dau"),

        new(
            Key: "dashboard",
            Title: "Tổng quan",
            Purpose: "Xem nhanh doanh thu hôm nay, tiền trong từng ví và việc cần xử lý gấp.",
            Features:
            [
                new("Nút + Nhập hàng / + Bán hàng", "Mở nhanh trang nhập kho hoặc quầy tính tiền."),
                new("4 thẻ chỉ số hôm nay", "Tiền bán (Lẻ & Buôn), lời tạm tính, khách quá hạn, nợ NCC sắp/quá hạn."),
                new("Số dư các ví tiền", "Tiền mặt, Ngân hàng, Ví điện tử và Tổng quỹ. Bấm để mở Sổ quỹ."),
                new("Biểu đồ 7 ngày", "So sánh tiền bán, tiền lời và chi phí giữa Khách lẻ với Khách buôn.")
            ],
            Tips:
            [
                "Bấm thẳng vào dòng chữ đỏ/vàng ở thẻ nợ để đi thu nợ khách hoặc trả nợ NCC."
            ],
            GuideSectionId: "bao-cao-sao-luu"),

        new(
            Key: "pos",
            Title: "Bán hàng tại quầy",
            Purpose: "Lên đơn bán nhanh, tự lấy giá rẻ nhất cho khách và xuất hóa đơn gửi Zalo.",
            Features:
            [
                new("Ô tìm hàng & Mã vạch", "Gõ tên hoặc tên kệ không dấu; bật Mã vạch để gõ/quét rồi Enter."),
                new("Bảng giỏ hàng", "Đổi đơn vị (Chai/Thùng), số lượng; bấm vào Đơn giá để sửa tay."),
                new("Khách hàng & Thanh toán", "Chọn khách hoặc + Thêm nhanh; chọn Trả đủ / Ghi nợ / + Thêm ví chia tiền."),
                new("3 nút chốt đơn", "Lưu nháp (sửa sau), Giữ hàng (cọc 0đ hoặc cọc trước), Hoàn thành & Xuất Hóa đơn."),
                new("Xem trước Hóa đơn", "Đổi khổ A5 / A4 / K80, hiện nợ cũ–mới, mã VietQR, tải PDF gửi Zalo.")
            ],
            Tips:
            [
                "Không cộng dồn 2 lần giảm giá: máy tự chọn 1 mức giá rẻ nhất có lợi cho khách.",
                "Trên điện thoại, màn hình tự tách thành 2 thẻ: Chọn hàng và Thanh toán."
            ],
            GuideSectionId: "ban-hang"),

        new(
            Key: "orders",
            Title: "Đơn hàng & Trả hàng",
            Purpose: "Tra cứu đơn đã bán, giao đơn đang giữ hàng và làm phiếu Khách trả hàng.",
            Features:
            [
                new("Tìm & Lọc đơn", "Lọc theo mã đơn, tên khách không dấu, trạng thái, thanh toán và ngày."),
                new("Nút Chi tiết", "Xem các món đã mua, lịch sử tiền cọc và nút Sửa đơn (với đơn Nháp)."),
                new("Xử lý đơn giữ hàng", "Thu thêm cọc, Xuất kho Hoàn thành khi giao, hoặc Hủy giữ hàng & Hoàn cọc."),
                new("Nút PDF / In & Trả hàng", "Tải lại hóa đơn hoặc nhận hàng trả (trừ nợ / giữ trừ đơn sau / hoàn tiền).")
            ],
            Tips:
            [
                "Hủy đơn giữ hàng sẽ tự nhả số hàng đang giữ về kho để bán tiếp."
            ],
            GuideSectionId: "don-hang"),

        new(
            Key: "products",
            Title: "Danh sách Sản phẩm",
            Purpose: "Xem toàn bộ hàng hóa, số còn bán được, vị trí kệ và xuất file Excel.",
            Features:
            [
                new("Tìm & Lọc tồn kho", "Tìm không dấu theo tên, mã hoặc kệ; lọc hàng sắp hết, hết hàng, đang giữ."),
                new("Ảnh nhỏ & Số đang giữ", "Bấm ảnh để phóng to; bấm số màu vàng ở cột Đang giữ để xem đơn hẹn."),
                new("Sửa / Nhân bản", "Cập nhật giá/kệ hoặc nhân bản món tương tự (món mới tồn = 0)."),
                new("Thêm hàng & Xuất Excel", "+ Thêm sản phẩm, + Thêm nhiều sản phẩm cùng lúc hoặc Xuất Excel.")
            ],
            Tips:
            [
                "Số \"Còn bán được\" = Tồn trong kho trừ đi số đang giữ cho đơn hẹn."
            ],
            GuideSectionId: "san-pham"),

        new(
            Key: "product-form",
            Title: "Thêm / Sửa Sản phẩm",
            Purpose: "Khai báo tên hàng, vị trí kệ, ảnh, các đơn vị đóng gói và bảng giá bán.",
            Features:
            [
                new("1. Thông tin chung & Ảnh", "Tên hàng, nhóm hàng, vị trí kệ, mức báo sắp hết và tải ảnh từ máy."),
                new("2. Đơn vị bán", "Chọn đơn vị nhỏ nhất (VD: Chai) và thêm quy đổi (VD: 1 Thùng = 24 Chai)."),
                new("3. Bảng giá", "Đặt giá bán lẻ từng đơn vị và thêm mốc mua nhiều giảm giá."),
                new("Nút Lưu ở trên", "Lưu & Thêm tiếp hoặc Lưu & Về danh sách.")
            ],
            Tips:
            [
                "Hàng mới tạo mặc định tồn = 0; tăng tồn qua Phiếu nhập hàng hoặc Kiểm kho.",
                "Hàng đã từng nhập/bán sẽ khóa Đơn vị nhỏ nhất để giữ đúng tồn kho."
            ],
            GuideSectionId: "san-pham"),

        new(
            Key: "stock-takes",
            Title: "Kiểm kho & Chốt số lượng",
            Purpose: "Đếm hàng thực tế trên kệ, đối chiếu với máy và chốt lại tồn kho đúng.",
            Features:
            [
                new("+ Tạo phiếu kiểm kho mới", "Mở phiếu kiểm mới từ góc trên bên phải."),
                new("Chọn phạm vi & Tải hàng", "Kiểm Toàn kho, theo Nhóm hàng hoặc theo từng Vị trí kệ."),
                new("Nhập số đếm thực tế", "Đếm theo Thùng/Hộp/Chai đều được; máy tự quy đổi và báo thừa/thiếu."),
                new("Lưu nháp / Chốt kiểm kho", "Lưu làm dở hoặc chốt ngay để cập nhật tồn kho mới.")
            ],
            Tips:
            [
                "Không thể chốt tồn thực tế thấp hơn số hàng đang giữ cho khách hẹn lấy."
            ],
            GuideSectionId: "kiem-kho"),

        new(
            Key: "purchases",
            Title: "Nhập hàng & Trả Nhà cung cấp",
            Purpose: "Nhập hàng vào kho (tính đủ chiết khấu và tiền xe) hoặc trả hàng lỗi cho NCC.",
            Features:
            [
                new("1. Phiếu nhập kho", "Chọn NCC, thêm hàng, nhập chiết khấu từng dòng và chiết khấu cả phiếu."),
                new("Chi phí mua hàng", "Nhập tiền xe/bốc dỡ; chọn Trả cùng NCC hoặc Trả riêng nhà xe từ ví."),
                new("Tổng kết & Giá vốn mới", "Xem trước giá vốn bình quân mới, chọn ví trả trước rồi Hoàn thành nhập kho."),
                new("2. Trả hàng Nhà cung cấp", "Chọn hàng lỗi/ế trả lại NCC để trừ nợ hoặc nhận tiền hoàn về ví.")
            ],
            Tips:
            [
                "Tiền xe trả riêng trừ tiền từ Sổ quỹ nhưng không tính trùng vào chi phí Lãi/Lỗ."
            ],
            GuideSectionId: "nhap-hang"),

        new(
            Key: "customers",
            Title: "Khách hàng & Thu nợ",
            Purpose: "Quản lý khách buôn/quen, cài giá bán riêng cho từng khách và thu tiền nợ.",
            Features:
            [
                new("Tìm & + Thêm khách", "Tìm theo tên/SĐT không dấu; lọc khách đang nợ hoặc quá hạn."),
                new("Nút Chi tiết (2 thẻ)", "Thẻ Hồ sơ sửa SĐT, hạn mức nợ; thẻ Giá riêng cài giá ưu đãi từng món."),
                new("Nút Thu nợ", "Chọn ví nhận tiền, thu tự động từ đơn cũ nhất hoặc tự chọn từng đơn.")
            ],
            Tips:
            [
                "Tiền trả hàng khách gửi lại sẽ hiện thành nút tick trừ thẳng khi khách mua đơn mới."
            ],
            GuideSectionId: "cong-no"),

        new(
            Key: "suppliers",
            Title: "Nhà cung cấp & Trả nợ",
            Purpose: "Theo dõi nợ Nhà cung cấp đến/quá hạn và thanh toán nợ từ nhiều ví.",
            Features:
            [
                new("Tìm & + Thêm NCC", "Tìm nhanh theo tên/SĐT; lọc các NCC đang còn nợ hoặc quá hạn."),
                new("Lối tắt Nhập / Trả hàng", "Nút mở nhanh màn hình Tạo phiếu nhập hoặc Trả hàng NCC."),
                new("Nút Sổ nợ & Trả nợ", "Xem các phiếu còn nợ và bấm + Thêm ví chi kết hợp để trả từ nhiều ví.")
            ],
            Tips:
            [
                "Số ngày báo trước khi đến hạn trả nợ NCC chỉnh ở Cài đặt → Cửa hàng & VietQR."
            ],
            GuideSectionId: "cong-no"),

        new(
            Key: "cashbook",
            Title: "Sổ quỹ Thu – Chi",
            Purpose: "Theo dõi tiền trong từng ví, lập phiếu thu/chi cửa hàng và chuyển tiền giữa các ví.",
            Features:
            [
                new("Thẻ số dư ví", "Xem tiền hiện có của Tiền mặt, Ngân hàng, Ví điện tử và Tổng quỹ."),
                new("+ Phiếu chi / + Phiếu thu", "Ghi tiền mặt bằng, điện nước, lương... (chọn đúng nhóm Dùng chung/Lẻ/Buôn)."),
                new("⇄ Chuyển tiền giữa các ví", "Nộp tiền mặt vào ngân hàng hoặc rút về quầy (không tính là chi phí)."),
                new("Lọc & Xuất Excel", "Lọc theo ví, loại thu/chi, nguồn phát sinh và tải file Excel.")
            ],
            Tips:
            [
                "Chọn đúng nhóm \"Dùng chung / Khách lẻ / Khách buôn\" khi lập phiếu chi để Báo cáo Lãi/Lỗ chia chuẩn."
            ],
            GuideSectionId: "so-quy"),

        new(
            Key: "reports-pnl",
            Title: "Báo cáo Lãi / Lỗ",
            Purpose: "Xem doanh thu, vốn hàng, chi phí và Lãi ròng thực tế tách riêng Khách lẻ – Khách buôn.",
            Features:
            [
                new("Chọn kỳ báo cáo", "Hôm nay, 7 ngày, Tháng này, Quý này, Năm nay hoặc tự chọn ngày."),
                new("Bảng đối chiếu Lẻ – Buôn", "So sánh Doanh thu, Lời gộp, Chi phí phân bổ, Kiểm kho và Lãi ròng."),
                new("Nút Xuất Excel", "Tải bảng Lãi / Lỗ chi tiết về máy.")
            ],
            Tips:
            [
                "Chi phí cố định dùng chung tự động chia theo tỷ lệ doanh thu giữa Khách lẻ và Khách buôn."
            ],
            GuideSectionId: "bao-cao-sao-luu"),

        new(
            Key: "reports-other",
            Title: "Báo cáo Kho & Sổ nợ",
            Purpose: "Xem Xuất – Nhập – Tồn kho từng mặt hàng và bảng tuổi nợ Khách hàng / Nhà cung cấp.",
            Features:
            [
                new("1. Xuất – Nhập – Tồn kho", "Xem tồn đầu, nhập, xuất, điều chỉnh kiểm kho và tồn cuối theo nhóm/kệ."),
                new("2. Nợ Khách & NCC", "Xem tổng nợ còn lại chia theo mốc trong hạn và quá hạn."),
                new("Nút Xuất Excel", "Tải báo cáo kho hoặc công nợ ra file Excel.")
            ],
            Tips:
            [
                "Có thể lọc riêng 1 vị trí kệ để đối chiếu nhanh khi cần kiểm lại hàng trên kệ đó."
            ],
            GuideSectionId: "bao-cao-sao-luu"),

        new(
            Key: "notifications",
            Title: "Hòm Thông báo & Cảnh báo",
            Purpose: "Gom toàn bộ hàng sắp hết, khách nợ quá hạn và nợ Nhà cung cấp cần xử lý gấp.",
            Features:
            [
                new("3 thẻ đếm nhanh", "Bấm từng thẻ để lọc riêng Cảnh báo kho, Khách quá hạn hoặc Nợ NCC."),
                new("Nút Xử lý", "Mở thẳng sang màn hình nhập hàng, thu nợ khách hoặc trả nợ NCC."),
                new("Làm mới & Đã xem hết", "Cập nhật cảnh báo mới nhất và xóa số đếm trên biểu tượng chuông.")
            ],
            Tips:
            [
                "Bấm biểu tượng Chuông 🔔 góc trên bên phải ở bất kỳ trang nào để xem nhanh 5 cảnh báo đầu."
            ],
            GuideSectionId: "bao-cao-sao-luu"),

        new(
            Key: "settings-guide",
            Title: "Hướng dẫn sử dụng Hệ thống",
            Purpose: "Tra cứu nhanh muốn làm gì thì vào đâu, kèm các bước đánh số trực tiếp trên ảnh màn hình.",
            Features:
            [
                new("Ô tìm kiếm nhanh", "Gõ từ khóa không dấu/có dấu (VD: nhap hang, tra no) để lọc đúng mục cần xem."),
                new("Bảng \"Muốn làm gì → Vào đâu\"", "Xem ngay đường dẫn menu và bấm nút Mở trang tương ứng."),
                new("9 luồng & Ảnh đánh số", "Mỗi bước đánh số khớp với vòng tròn số trên ảnh; bấm vào ảnh để phóng to."),
                new("Nút In / Lưu PDF", "In gọn tài liệu hướng dẫn ra giấy hoặc lưu file PDF.")
            ],
            Tips:
            [
                "Khi đang ở trang khác, bấm nút ? ở góc trên bên phải để xem nhanh công dụng màn hình đó."
            ],
            GuideSectionId: "bat-dau"),

        new(
            Key: "settings",
            Title: "Cài đặt",
            Purpose: "Cài đặt tài khoản, danh mục dùng chung, ví tiền, VietQR, sao lưu và mở Hướng dẫn.",
            Features:
            [
                new("1. Tài khoản", "Đổi tên hiển thị, đổi mật khẩu và đăng xuất khỏi thiết bị."),
                new("2. Danh mục dùng chung", "Quản lý Nhóm hàng, Vị trí kệ, Đơn vị mẫu, Chi phí, Nhóm khách, Ngân hàng."),
                new("3. Ví tiền", "Tạo ví Tiền mặt / Ngân hàng / Ví điện tử và nhập số dư đầu kỳ."),
                new("4. Cửa hàng & VietQR", "Tên shop, Logo, khổ in mặc định (A5/A4/K80) và tài khoản nhận QR."),
                new("5. Sao lưu dữ liệu", "Tải toàn bộ dữ liệu + ảnh thành 1 file về máy hoặc phục hồi lại."),
                new("6. Hướng dẫn sử dụng", "Tài liệu hướng dẫn từng bước toàn bộ hệ thống.")
            ],
            Tips:
            [
                "Nên bấm tải bản Sao lưu dữ liệu mỗi tuần để giữ an toàn dữ liệu cửa hàng."
            ],
            GuideSectionId: "bat-dau")
    ];

    public static PageHelpInfo Resolve(string relativePath, string? queryString = null)
    {
        var path = "/" + (relativePath ?? string.Empty).Trim('/').ToLowerInvariant();
        if (path is "/" or "/dashboard")
            return ByKey("dashboard");
        if (path.StartsWith("/menu"))
            return ByKey("menu");
        if (path.StartsWith("/pos"))
            return ByKey("pos");
        if (path.StartsWith("/orders"))
            return ByKey("orders");
        if (path == "/products")
            return ByKey("products");
        if (path.StartsWith("/products/"))
            return ByKey("product-form");
        if (path.StartsWith("/inventory/stock-takes"))
            return ByKey("stock-takes");
        if (path.StartsWith("/purchases"))
            return ByKey("purchases");
        if (path.StartsWith("/customers"))
            return ByKey("customers");
        if (path.StartsWith("/suppliers"))
            return ByKey("suppliers");
        if (path.StartsWith("/cashbook"))
            return ByKey("cashbook");
        if (path.StartsWith("/reports/pnl"))
            return ByKey("reports-pnl");
        if (path.StartsWith("/reports/other"))
            return ByKey("reports-other");
        if (path.StartsWith("/notifications") || path.StartsWith("/alerts"))
            return ByKey("notifications");
        if (path.StartsWith("/settings/guide") || path.StartsWith("/guide"))
            return ByKey("settings-guide");
        if (path.StartsWith("/settings"))
        {
            if (!string.IsNullOrWhiteSpace(queryString)
                && queryString.Contains("tab=guide", StringComparison.OrdinalIgnoreCase))
            {
                return ByKey("settings-guide");
            }
            return ByKey("settings");
        }

        return ByKey("dashboard");
    }

    private static PageHelpInfo ByKey(string key) =>
        AllPages.First(p => string.Equals(p.Key, key, StringComparison.Ordinal));
}
