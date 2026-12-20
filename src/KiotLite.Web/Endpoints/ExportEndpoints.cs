using System.Globalization;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Services;

namespace KiotLite.Web.Endpoints;

public static class ExportEndpoints
{
    private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string CsvContentType = "text/csv; charset=utf-8";

    public static IEndpointRouteBuilder MapExportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/sales-orders/{id:long}/pdf", async (
            long id,
            string? size,
            bool? showDebt,
            bool? showQr,
            PrintExportService exportService,
            CancellationToken ct) =>
        {
            var pdf = await exportService.GenerateSalesOrderPdfAsync(
                orderId: id,
                size: size,
                showDebtHistory: showDebt ?? true,
                showVietQr: showQr ?? true,
                ct: ct);

            return Results.File(pdf.Bytes, "application/pdf", pdf.FileName);
        }).RequireAuthorization();

        app.MapGet("/api/v1/products/export", async (
            string? search,
            long? categoryId,
            string? stockFilter,
            string? statusFilter,
            string? format,
            PrintExportService exportService,
            CancellationToken ct) =>
        {
            var file = await exportService.ExportProductsAsync(
                new ProductFilterQuery(
                    Search: search,
                    CategoryId: categoryId,
                    StockFilter: string.IsNullOrWhiteSpace(stockFilter) ? "ALL" : stockFilter,
                    StatusFilter: string.IsNullOrWhiteSpace(statusFilter) ? "ACTIVE" : statusFilter),
                format ?? "xlsx",
                ct);

            var contentType = file.IsCsv ? CsvContentType : XlsxContentType;
            return Results.File(file.Bytes, contentType, file.FileName);
        }).RequireAuthorization();

        app.MapGet("/api/v1/cashbook/export", async (
            string? search,
            long? fundAccountId,
            string? txType,
            string? sourceFilter,
            long? expenseCategoryId,
            string? pnlFilter,
            string? from,
            string? to,
            string? format,
            PrintExportService exportService,
            CancellationToken ct) =>
        {
            if (!TryParseOptionalDate(from, out var fromDate) || !TryParseOptionalDate(to, out var toDate))
            {
                return Results.BadRequest(new
                {
                    success = false,
                    error = new { code = DomainErrorCodes.ValidationError, message = "Ngày không hợp lệ." }
                });
            }

            var file = await exportService.ExportCashbookAsync(
                new CashbookFilterRequest(
                    Search: search,
                    FundAccountId: fundAccountId,
                    TxType: string.IsNullOrWhiteSpace(txType) ? "ALL" : txType,
                    SourceFilter: string.IsNullOrWhiteSpace(sourceFilter) ? "ALL" : sourceFilter,
                    ExpenseCategoryId: expenseCategoryId,
                    PnlFilter: string.IsNullOrWhiteSpace(pnlFilter) ? "ALL" : pnlFilter,
                    FromDate: fromDate,
                    ToDate: toDate,
                    MaxRows: 50_000),
                format ?? "xlsx",
                ct);

            var contentType = file.IsCsv ? CsvContentType : XlsxContentType;
            return Results.File(file.Bytes, contentType, file.FileName);
        }).RequireAuthorization();

        app.MapGet("/api/v1/reports/{type}/export", async (
            string type,
            string? period,
            string? from,
            string? to,
            bool? includeStockAdj,
            long? categoryId,
            string? location,
            string? partyType,
            string? format,
            PrintExportService exportService,
            CancellationToken ct) =>
        {
            if (!TryParseOptionalDate(from, out var fromDate) || !TryParseOptionalDate(to, out var toDate))
            {
                return Results.BadRequest(new
                {
                    success = false,
                    error = new { code = DomainErrorCodes.ValidationError, message = "Ngày không hợp lệ." }
                });
            }

            var fmt = format ?? "xlsx";
            GeneratedExportResult file;

            switch (type.ToLowerInvariant())
            {
                case "pnl":
                {
                    var (f, t) = ReportService.ResolvePeriodRange(
                        period ?? "month",
                        fromDate,
                        toDate);
                    file = await exportService.ExportPnlAsync(f, t, includeStockAdj ?? true, fmt, ct);
                    break;
                }
                case "inventory":
                {
                    var (f, t) = ReportService.ResolvePeriodRange(
                        period ?? "month",
                        fromDate,
                        toDate);
                    file = await exportService.ExportInventoryReportAsync(f, t, categoryId, location, fmt, ct);
                    break;
                }
                case "debt-aging":
                {
                    file = await exportService.ExportDebtAgingAsync(partyType ?? "AR", fmt, ct);
                    break;
                }
                default:
                    return Results.BadRequest(new
                    {
                        success = false,
                        error = new { code = DomainErrorCodes.ValidationError, message = "Loại báo cáo này chưa được hỗ trợ." }
                    });
            }

            var contentType = file.IsCsv ? CsvContentType : XlsxContentType;
            return Results.File(file.Bytes, contentType, file.FileName);
        }).RequireAuthorization();

        app.MapGet("/api/v1/guide/pdf", (PrintExportService exportService) =>
        {
            var pdf = exportService.GenerateUserGuidePdf();
            return Results.File(pdf.Bytes, "application/pdf", pdf.FileName);
        }).RequireAuthorization();

        return app;
    }

    private static bool TryParseOptionalDate(string? raw, out DateOnly? parsed)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            parsed = null;
            return true;
        }

        if (DateOnly.TryParseExact(raw.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
        {
            parsed = d;
            return true;
        }

        parsed = null;
        return false;
    }
}
