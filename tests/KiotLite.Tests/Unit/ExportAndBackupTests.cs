using System.Text;
using ClosedXML.Excel;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;

namespace KiotLite.Tests.Unit;

public sealed class ExportAndBackupTests
{
    [Fact]
    public void BuildExcelBytes_ProducesValidXlsxWithNumericFormatsAndSumFormula()
    {
        var headers = new[] { "Mã hàng", "Tên sản phẩm", "Số lượng", "Thành tiền" };
        var rows = new List<object?[]>
        {
            new object?[] { "SP-001", "Dầu nhớt Castrol Power 1", 5m, 600_000m },
            new object?[] { "SP-002", "Bugi NGK Iridium", 2m, 440_000m }
        };

        var bytes = PrintExportService.BuildExcelBytes(
            sheetName: "TestSheet",
            reportTitle: "BÁO CÁO KIỂM THỬ",
            subtitle: "Tiếng Việt UTF-8",
            headers: headers,
            rows: rows,
            moneyColIndices: [3],
            qtyColIndices: [2],
            sumColIndices: [2, 3]);

        Assert.True(bytes.Length > 200);

        using var ms = new MemoryStream(bytes);
        using var wb = new XLWorkbook(ms);
        var ws = wb.Worksheet("TestSheet");

        Assert.Equal("BÁO CÁO KIỂM THỬ", ws.Cell(1, 1).GetString());
        Assert.Equal("Dầu nhớt Castrol Power 1", ws.Cell(5, 2).GetString());
        Assert.Equal(5m, ws.Cell(5, 3).GetValue<decimal>());
        Assert.Equal(600_000m, ws.Cell(5, 4).GetValue<decimal>());
        Assert.Equal("#,##0", ws.Cell(5, 4).Style.NumberFormat.Format);

        Assert.Equal("Tổng cộng", ws.Cell(7, 1).GetString());
        Assert.Equal("SUM(C5:C6)", ws.Cell(7, 3).FormulaA1);
        Assert.Equal("SUM(D5:D6)", ws.Cell(7, 4).FormulaA1);
        Assert.Equal("#,##0", ws.Cell(7, 4).Style.NumberFormat.Format);
    }

    [Fact]
    public void BuildCsvBytes_IncludesUtf8BomAndEscapesCommasAndQuotes()
    {
        var headers = new[] { "Tên hàng", "Ghi chú", "Số tiền" };
        var rows = new List<object?[]>
        {
            new object?[] { "Nhớt \"Castrol\", 1L", "Dòng 1, có phẩy", 120_000m }
        };

        var bytes = PrintExportService.BuildCsvBytes(headers, rows);

        Assert.True(bytes.Length > 10);
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);

        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Contains("\"Nhớt \"\"Castrol\"\", 1L\"", text);
        Assert.Contains("\"Dòng 1, có phẩy\"", text);
        Assert.Contains("120000", text);
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("minio/../../etc/passwd")]
    [InlineData("/etc/passwd")]
    [InlineData("\\Windows\\System32\\cmd.exe")]
    [InlineData("C:secret.txt")]
    [InlineData("minio/products\\bad.webp")]
    [InlineData("")]
    public void BackupService_ValidateArchiveEntryPath_RejectsTarSlipAndUnsafePaths(string unsafeEntry)
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "kiot-tarslip-test");
        var ex = Assert.Throws<DomainException>(() =>
            BackupService.ValidateArchiveEntryPath(unsafeEntry, tempRoot));
        Assert.Equal(DomainErrorCodes.ValidationError, ex.Code);
    }

    [Fact]
    public void BackupService_ValidateArchiveEntryPath_AllowsSafeArchivePaths()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "kiot-tarslip-test");
        var dumpPath = BackupService.ValidateArchiveEntryPath("database.dump", tempRoot);
        var imgPath = BackupService.ValidateArchiveEntryPath("minio/products/abc123.webp", tempRoot);

        Assert.StartsWith(Path.GetFullPath(tempRoot), dumpPath);
        Assert.EndsWith("database.dump", dumpPath);
        Assert.StartsWith(Path.GetFullPath(tempRoot), imgPath);
    }

    [Fact]
    public async Task DevDemoSeeder_GeneratesValidProductAndLogoPngs_ProcessedToWebpByMediaService()
    {
        var prodPng = DevDemoSeeder.GenerateProductCardPng(
            "DN-CAS-1L",
            "Dầu nhớt Castrol Power 1 4T 10W-40",
            "Kệ A1 - Tầng 2",
            "Chai",
            120_000m,
            "#f0fdf4",
            "#15803d",
            "CASTROL");

        var logoPng = DevDemoSeeder.GenerateStoreLogoPng("Cửa hàng Phụ tùng & Dầu nhớt Hùng Dũng");

        Assert.True(prodPng.Length > 500);
        Assert.True(logoPng.Length > 500);
        // PNG magic bytes: 89 50 4E 47
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, prodPng[..4]);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, logoPng[..4]);

        using var prodStream = new MemoryStream(prodPng);
        var prodWebp = await MediaService.ProcessImageAsync(prodStream);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(prodWebp.MainWebp, 0, 4));
        Assert.Equal("WEBP", Encoding.ASCII.GetString(prodWebp.MainWebp, 8, 4));
        Assert.Equal("WEBP", Encoding.ASCII.GetString(prodWebp.ThumbWebp, 8, 4));
    }

    [Fact]
    public void BuildCsvBytes_NeutralizesSpreadsheetFormulaInjection()
    {
        var headers = new[] { "Mã", "Tên", "Ghi chú", "Giá" };
        var rows = new List<object?[]>
        {
            new object?[] { "=CMD|' /C calc'!A0", "+1+1", "@SUM(1+1)*cmd", "-2+3" }
        };

        var bytes = PrintExportService.BuildCsvBytes(headers, rows);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        Assert.Contains("'=CMD", text);
        Assert.Contains("'+1+1", text);
        Assert.Contains("'@SUM", text);
        Assert.Contains("'-2+3", text);
    }

    [Fact]
    public void BuildSalesOrderPdfBytes_SupportsDraftStatusCreditBalanceAndPageSizes()
    {
        var printDto = new SalesOrderPrintDto(
            OrderId: 10,
            Code: "DH-DRAFT-001",
            OrderDate: DateTimeOffset.UtcNow,
            Status: DocumentStatuses.Draft,
            PaymentStatus: PaymentStatuses.Unpaid,
            CustomerName: "Gara Minh Tuấn",
            CustomerPhone: "0909000111",
            CustomerAddress: "TP.HCM",
            IsRetail: false,
            SubtotalAmount: 1_000_000m,
            OrderDiscountAmount: 50_000m,
            CreditUsedAmount: 150_000m,
            OrderTotal: 950_000m,
            PaidAmount: 300_000m,
            RemainingDebt: 650_000m,
            OldDebtSnapshot: 200_000m,
            TotalDebtNow: 850_000m,
            StoreName: "Cửa hàng Kiot-Lite",
            StorePhone: "0901234567",
            StoreAddress: "123 QL1A",
            StoreLogoKey: null,
            DefaultPrintSize: PrintSizes.A4,
            FooterNote: "Cảm ơn Quý khách!",
            VietQrBankBin: null,
            VietQrBankName: null,
            VietQrAccountNo: null,
            VietQrAccountName: null,
            Items:
            [
                new SalesOrderPrintItemDto(1, "Dầu nhớt tổng hợp", "Chai", 5m, 200_000m, 0m, 1_000_000m)
            ],
            Payments:
            [
                new SalesOrderPrintPaymentDto(PaymentPhases.Deposit, "Tiền mặt", 300_000m)
            ]);

        var a4Bytes = PrintExportService.BuildSalesOrderPdfBytes(printDto, PrintSizes.A4, true, null, null);
        var a5Bytes = PrintExportService.BuildSalesOrderPdfBytes(printDto, PrintSizes.A5, true, null, null);

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(a4Bytes, 0, 5));
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(a5Bytes, 0, 5));
        Assert.True(a4Bytes.Length > 1000);
        Assert.True(a5Bytes.Length > 1000);
        Assert.NotEqual(a4Bytes, a5Bytes);
    }

    [Fact]
    public void BackupService_FilterRestoreTocLines_RemovesExtensionCommentsAndPublicSchemaOnly()
    {
        const string rawToc = """
            ;
            ; Archive created at 2026-12-18
            4; 2615 2200 SCHEMA - public pg_database_owner
            2; 3079 16400 EXTENSION - unaccent
            3920; 0 0 COMMENT - EXTENSION unaccent
            3921; 0 0 COMMENT - EXTENSION pg_trgm
            245; 1255 16500 FUNCTION public normalize_search_text(text[]) kiot
            280; 1259 16510 TABLE public products kiot
            3500; 0 16510 TABLE DATA public products kiot
            """;

        var filtered = BackupService.FilterRestoreTocLines(rawToc);

        Assert.DoesNotContain("SCHEMA - public", filtered);
        Assert.DoesNotContain("COMMENT - EXTENSION", filtered);
        Assert.Contains("EXTENSION - unaccent", filtered);
        Assert.Contains("FUNCTION public normalize_search_text", filtered);
        Assert.Contains("TABLE public products", filtered);
        Assert.Contains("TABLE DATA public products", filtered);
    }

    [Theory]
    [InlineData(18, 16, "pg_restore: error: could not execute query: ERROR:  unrecognized configuration parameter \"transaction_timeout\"\nCommand was: SET transaction_timeout = 0;\npg_restore: warning: errors ignored on restore: 1", true)]
    [InlineData(18, 16, "pg_restore: error: could not execute query: ERROR:  unrecognized configuration parameter \"transaction_timeout\"\nCommand was: SET transaction_timeout = 0;\npg_restore: error: could not execute query: ERROR:  relation \"users\" does not exist\npg_restore: warning: errors ignored on restore: 2", false)]
    [InlineData(16, 16, "pg_restore: error: could not execute query: ERROR:  unrecognized configuration parameter \"transaction_timeout\"\nCommand was: SET transaction_timeout = 0;\npg_restore: warning: errors ignored on restore: 1", false)]
    public void BackupService_IsOnlyToleratedCrossVersionRestoreError_EnforcesStrictGuard(
        int clientMajor,
        int serverMajor,
        string stderr,
        bool expected)
    {
        Assert.Equal(expected, BackupService.IsOnlyToleratedCrossVersionRestoreError(stderr, clientMajor, serverMajor));
    }
}
