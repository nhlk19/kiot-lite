namespace KiotLite.Web.Components.Layout;

public sealed record NavChildItem(string Id, string Label, string Icon, string Href);

public sealed record NavGroupItem(
    string Id,
    string Label,
    string Icon,
    string? Href,
    bool IsCta = false,
    IReadOnlyList<NavChildItem>? Children = null);

public static class NavMenuData
{
    public static readonly IReadOnlyList<NavGroupItem> Groups =
    [
        new("dashboard", "Tổng quan", "home", "/dashboard"),
        new(
            "sales",
            "Bán hàng",
            "pos",
            null,
            IsCta: true,
            Children:
            [
                new("pos", "Bán hàng tại quầy", "pos", "/pos"),
                new("orders", "Đơn hàng & Trả hàng", "receipt", "/orders")
            ]),
        new(
            "inventory",
            "Kho hàng",
            "box",
            null,
            Children:
            [
                new("products", "Danh sách Sản phẩm", "box", "/products"),
                new("product-form", "Thêm / Sửa Sản phẩm", "plusCircle", "/products/create"),
                new("stock-takes", "Kiểm kho", "clipboardCheck", "/inventory/stock-takes")
            ]),
        new(
            "partners",
            "Đối tác",
            "users",
            null,
            Children:
            [
                new("purchases", "Nhập & Trả Nhà cung cấp", "truck", "/purchases"),
                new("customers", "Khách hàng & Thu nợ", "users", "/customers"),
                new("suppliers", "Nhà cung cấp & Trả nợ", "building", "/suppliers")
            ]),
        new("cashbook", "Sổ quỹ", "wallet", "/cashbook"),
        new(
            "reports",
            "Báo cáo",
            "barChart",
            null,
            Children:
            [
                new("reports-pnl", "Báo cáo Lãi / Lỗ", "barChart", "/reports/pnl"),
                new("reports-other", "Báo cáo Kho & Sổ nợ", "fileText", "/reports/other")
            ]),
        new("settings", "Cài đặt", "settings", "/settings")
    ];

    public static (string ActiveMenu, string ActiveSub) ResolveActive(string relativePath)
    {
        var path = "/" + relativePath.Trim('/').ToLowerInvariant();
        if (path == "/" || path.StartsWith("/dashboard")) return ("dashboard", "");
        if (path.StartsWith("/menu")) return ("menu", "");
        if (path.StartsWith("/notifications") || path.StartsWith("/alerts")) return ("", "");
        if (path.StartsWith("/pos")) return ("sales", "pos");
        if (path.StartsWith("/orders")) return ("sales", "orders");
        if (path.StartsWith("/products/create") || (path.StartsWith("/products/") && path != "/products"))
            return ("inventory", "product-form");
        if (path.StartsWith("/products")) return ("inventory", "products");
        if (path.StartsWith("/inventory/stock-takes")) return ("inventory", "stock-takes");
        if (path.StartsWith("/purchases")) return ("partners", "purchases");
        if (path.StartsWith("/customers")) return ("partners", "customers");
        if (path.StartsWith("/suppliers")) return ("partners", "suppliers");
        if (path.StartsWith("/cashbook")) return ("cashbook", "");
        if (path.StartsWith("/reports/pnl")) return ("reports", "reports-pnl");
        if (path.StartsWith("/reports/other")) return ("reports", "reports-other");
        if (path.StartsWith("/settings") || path.StartsWith("/guide")) return ("settings", "");
        return ("dashboard", "");
    }
}
