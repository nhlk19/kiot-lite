using System.Text;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;

namespace KiotLite.Tests.Unit;

public sealed class PrintExportPdfTests
{
    [Fact]
    public void BuildSalesOrderPdfBytes_GeneratesValidPdfForA5AndA4WithVietQr()
    {
        var payload = VietQrHelper.BuildEmvCoPayload("970436", "0123456789", 350000m, "DH-20261214-001");
        Assert.Contains("A000000727", payload);
        Assert.Contains("970436", payload);
        Assert.Contains("0123456789", payload);
        Assert.Contains("350000", payload);

        var qrPng = VietQrHelper.GeneratePng(payload, pixelsPerModule: 4);
        Assert.True(qrPng.Length > 100);

        var qrSvg = VietQrHelper.GenerateSvg(payload, pixelsPerModule: 3);
        Assert.Contains("<svg", qrSvg);

        var printDto = new SalesOrderPrintDto(
            OrderId: 1,
            Code: "DH-20261214-001",
            OrderDate: DateTimeOffset.UtcNow,
            Status: DocumentStatuses.Completed,
            PaymentStatus: PaymentStatuses.Partial,
            CustomerName: "Gara Thành Công",
            CustomerPhone: "0909123456",
            CustomerAddress: "123 Lê Lợi, Q1",
            IsRetail: false,
            SubtotalAmount: 550000m,
            OrderDiscountAmount: 50000m,
            CreditUsedAmount: 100000m,
            OrderTotal: 500000m,
            PaidAmount: 150000m,
            RemainingDebt: 250000m,
            OldDebtSnapshot: 1000000m,
            TotalDebtNow: 1250000m,
            StoreName: "Cửa hàng Hùng Dũng",
            StorePhone: "0901222333",
            StoreAddress: "456 Nguyễn Trãi",
            StoreLogoKey: null,
            DefaultPrintSize: PrintSizes.A5,
            FooterNote: "Cảm ơn Quý khách đã ủng hộ!",
            VietQrBankBin: "970436",
            VietQrBankName: "VCB",
            VietQrAccountNo: "0123456789",
            VietQrAccountName: "NGUYEN HUNG DUNG",
            Items:
            [
                new(1, "Nhớt Castrol Power1 1L", "Chai", 5m, 110000m, 0m, 550000m)
            ],
            Payments:
            [
                new(PaymentPhases.Checkout, "Tiền mặt tại quầy", 150000m)
            ]);

        var a5Pdf = PrintExportService.BuildSalesOrderPdfBytes(printDto, PrintSizes.A5, showDebtHistory: true, logoBytes: null, qrPngBytes: qrPng);
        var a4Pdf = PrintExportService.BuildSalesOrderPdfBytes(printDto, PrintSizes.A4, showDebtHistory: true, logoBytes: null, qrPngBytes: qrPng);

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(a5Pdf, 0, 5));
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(a4Pdf, 0, 5));
        Assert.True(a5Pdf.Length > 2000);
        Assert.True(a4Pdf.Length > 2000);
    }

    [Fact]
    public void VietQrHelper_BuildsStaticPayloadWithoutAmount_AndHandlesZeroAmount()
    {
        var staticPayload = VietQrHelper.BuildEmvCoPayload("970436", "0123456789");
        Assert.Contains("010211", staticPayload); // 11 = static QR
        Assert.Contains("53037045802VN", staticPayload); // currency 704 goes directly to country VN (no tag 54 amount)

        var dynamicPayload = VietQrHelper.BuildEmvCoPayload("970436", "0123456789", 400000m, "DH-001");
        Assert.Contains("010212", dynamicPayload); // 12 = dynamic QR
        Assert.Contains("5406400000", dynamicPayload);
    }
}
