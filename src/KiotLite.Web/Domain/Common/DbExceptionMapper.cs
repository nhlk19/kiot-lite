using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KiotLite.Web.Domain.Common;

/// <summary>
/// Translates PostgreSQL / EF Core persistence exceptions into friendly Vietnamese DomainError results
/// so interactive Blazor circuits never terminate from database constraint or concurrency errors.
/// </summary>
public static class DbExceptionMapper
{
    public static DomainError Map(DbUpdateException ex, string? fallbackMessage = null)
    {
        if (ex.InnerException is PostgresException pg)
        {
            return pg.SqlState switch
            {
                PostgresErrorCodes.UniqueViolation => new DomainError(
                    DomainErrorCodes.Conflict,
                    MapUniqueConstraint(pg.ConstraintName)),
                PostgresErrorCodes.ForeignKeyViolation => new DomainError(
                    DomainErrorCodes.Conflict,
                    "Thông tin liên kết đang được phiếu khác sử dụng."),
                PostgresErrorCodes.CheckViolation => new DomainError(
                    DomainErrorCodes.ValidationError,
                    MapCheckConstraint(pg.ConstraintName)),
                PostgresErrorCodes.StringDataRightTruncation => new DomainError(
                    DomainErrorCodes.ValidationError,
                    "Nội dung nhập vào vượt quá độ dài tối đa cho phép."),
                PostgresErrorCodes.NumericValueOutOfRange => new DomainError(
                    DomainErrorCodes.ValidationError,
                    "Giá trị số nhập vào vượt quá giới hạn lưu trữ cho phép."),
                PostgresErrorCodes.DeadlockDetected => new DomainError(
                    DomainErrorCodes.Conflict,
                    "Đang có thao tác trùng lúc, vui lòng thử lại."),
                PostgresErrorCodes.NotNullViolation => new DomainError(
                    DomainErrorCodes.ValidationError,
                    "Thiếu thông tin bắt buộc. Vui lòng kiểm tra lại các trường đánh dấu (*)."),
                _ => new DomainError(
                    DomainErrorCodes.Conflict,
                    fallbackMessage ?? "Không thể lưu do trùng hoặc xung đột dữ liệu.")
            };
        }

        return new DomainError(
            DomainErrorCodes.Conflict,
            fallbackMessage ?? "Không thể lưu thông tin, vui lòng thử lại.");
    }

    public static DomainResult<T> FailResult<T>(DbUpdateException ex, string? fallbackMessage = null)
    {
        var err = Map(ex, fallbackMessage);
        return DomainResult<T>.Fail(err.Code, err.Message, err.Details);
    }

    private static string MapUniqueConstraint(string? constraintName) => constraintName switch
    {
        "uq_products_sku" or "products_sku_key" => "Mã hàng đã tồn tại.",
        "uq_product_uoms_barcode" => "Mã vạch đã được gán cho một đơn vị khác.",
        "uq_product_uoms_product_name" => "Tên các đơn vị trên cùng sản phẩm không được trùng.",
        "uq_product_uoms_one_base" => "Mỗi sản phẩm chỉ có đúng 1 đơn vị nhỏ nhất.",
        "uq_product_uoms_one_default_purchase" => "Mỗi sản phẩm chỉ chọn tối đa 1 đơn vị nhập mặc định.",
        "uq_product_tiered_prices_rule" => "Mức giá mua nhiều cho nhóm khách bị trùng.",
        "uq_customers_code" or "customers_code_key" => "Mã khách hàng đã tồn tại.",
        "uq_suppliers_code" or "suppliers_code_key" => "Mã nhà cung cấp đã tồn tại.",
        "uq_fund_accounts_code" or "fund_accounts_code_key" => "Mã ví tiền đã tồn tại.",
        "uq_debt_payment_allocations" => "Không được chọn trùng 1 đơn hàng nhiều lần trong cùng phiếu.",
        _ => "Thông tin bị trùng với mục đã có sẵn."
    };

    private static string MapCheckConstraint(string? constraintName) => constraintName switch
    {
        "chk_products_stock_integrity" => "Số lượng tồn kho không hợp lệ (không được nhỏ hơn số đang giữ hoặc bị âm).",
        "chk_order_payments_cash_tendered" => "Tiền khách đưa không được nhỏ hơn số tiền thanh toán.",
        "chk_sr_refund_total" or "chk_pr_refund_total" => "Tổng tiền trừ nợ / hoàn trả vượt quá giá trị phiếu trả hàng.",
        "chk_po_items_discount_nonneg" or "chk_po_cost_nonneg" => "Tiền giảm giá hoặc chi phí không hợp lệ.",
        _ => "Số liệu chưa hợp lệ. Vui lòng kiểm tra lại số lượng, đơn giá và giảm giá."
    };
}
