using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using ClosedXML.Graphics;
using KiotLite.Web.Components.Shared;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace KiotLite.Web.Services;

public sealed record GeneratedPdfResult(byte[] Bytes, string FileName);

public sealed record GeneratedExportResult(byte[] Bytes, string FileName, bool IsCsv);

public sealed class PrintExportService(
    SalesService salesService,
    MediaService mediaService,
    InventoryService inventoryService,
    CashbookService cashbookService,
    ReportService reportService,
    IWebHostEnvironment env)
{
    private static readonly object FontSync = new();
    private static readonly object ClosedXmlInitSync = new();
    private static bool _closedXmlInitialized;
    private static string? _resolvedFontFamily;

    public async Task<GeneratedPdfResult> GenerateSalesOrderPdfAsync(
        long orderId,
        string? size = null,
        bool showDebtHistory = true,
        bool showVietQr = true,
        CancellationToken ct = default)
    {
        var data = await salesService.GetPrintDataAsync(orderId, ct)
            ?? throw new DomainException(DomainErrorCodes.NotFound, "Không tìm thấy đơn hàng để xuất PDF.", 404);

        byte[]? logoBytes = null;
        if (!string.IsNullOrWhiteSpace(data.StoreLogoKey))
        {
            try
            {
                logoBytes = await mediaService.ReadObjectBytesAsync(data.StoreLogoKey, ct);
            }
            catch
            {
                logoBytes = null;
            }
        }

        var effectiveSize = string.IsNullOrWhiteSpace(size) ? data.DefaultPrintSize : size;
        var chosenSize = string.Equals(effectiveSize, PrintSizes.A4, StringComparison.OrdinalIgnoreCase)
            ? PrintSizes.A4
            : PrintSizes.A5;

        byte[]? qrPng = null;
        if (showVietQr
            && !string.IsNullOrWhiteSpace(data.VietQrBankBin)
            && !string.IsNullOrWhiteSpace(data.VietQrAccountNo))
        {
            var qrAmount = data.RemainingDebt > 0m
                ? data.RemainingDebt
                : Math.Max(0m, data.OrderTotal - data.CreditUsedAmount);
            var payload = VietQrHelper.BuildEmvCoPayload(
                data.VietQrBankBin,
                data.VietQrAccountNo,
                qrAmount,
                data.Code);
            qrPng = VietQrHelper.GeneratePng(payload, pixelsPerModule: 5);
        }

        var pdfBytes = BuildSalesOrderPdfBytes(data, chosenSize, showDebtHistory, logoBytes, qrPng, env.ContentRootPath);
        var safeCust = SanitizeFileToken(data.CustomerName, "KhachLe");
        var safeCode = SanitizeFileToken(data.Code, $"DH-{data.OrderId}");
        var fileName = $"HoaDon_{safeCode}_{safeCust}.pdf";

        return new GeneratedPdfResult(pdfBytes, fileName);
    }

    public static byte[] BuildSalesOrderPdfBytes(
        SalesOrderPrintDto data,
        string pageSizeCode,
        bool showDebtHistory,
        byte[]? logoBytes,
        byte[]? qrPngBytes,
        string? contentRootPath = null)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var fontFamily = EnsureVietnameseFontRegistered(contentRootPath);
        var isA4 = string.Equals(pageSizeCode, PrintSizes.A4, StringComparison.OrdinalIgnoreCase);

        var (statusLabel, statusColorHex) = data.Status switch
        {
            DocumentStatuses.Draft => ("ĐƠN NHÁP", "#64748b"),
            DocumentStatuses.Confirmed => ("GIỮ HÀNG", "#b45309"),
            DocumentStatuses.Cancelled => ("ĐÃ HỦY", "#dc2626"),
            _ when data.RemainingDebt > 0m => ("CÒN NỢ", "#dc2626"),
            _ => ("ĐÃ THANH TOÁN", "#15803d")
        };

        var orderTimeStr = VietnamClock.FormatDateTime(data.OrderDate);
        var baseFontSize = isA4 ? 10f : 8.5f;

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(isA4 ? PageSizes.A4 : PageSizes.A5);
                page.Margin(isA4 ? 24 : 16, Unit.Point);
                page.DefaultTextStyle(x => x.FontFamily(fontFamily).FontSize(baseFontSize).FontColor("#0f172a"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        if (logoBytes is { Length: > 0 })
                        {
                            row.ConstantItem(isA4 ? 44 : 36).Height(isA4 ? 44 : 36).PaddingRight(8).Image(logoBytes).FitArea();
                        }

                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text(data.StoreName).FontSize(isA4 ? 14 : 12).Bold().FontColor("#15803d");
                            var contactParts = new List<string>(2);
                            if (!string.IsNullOrWhiteSpace(data.StorePhone))
                                contactParts.Add($"SĐT: {data.StorePhone}");
                            if (!string.IsNullOrWhiteSpace(data.StoreAddress))
                                contactParts.Add(data.StoreAddress);
                            if (contactParts.Count > 0)
                            {
                                left.Item().Text(string.Join(" • ", contactParts)).FontSize(baseFontSize - 1f).FontColor("#475569");
                            }
                        });

                        row.ConstantItem(isA4 ? 180 : 140).AlignRight().Column(right =>
                        {
                            right.Item().AlignRight().Text("HÓA ĐƠN BÁN HÀNG").FontSize(isA4 ? 12 : 10.5f).Bold();
                            right.Item().AlignRight().Text($"Mã: {data.Code}").FontSize(baseFontSize - 0.5f).SemiBold();
                            right.Item().AlignRight().Text(orderTimeStr).FontSize(baseFontSize - 1.5f).FontColor("#64748b");
                        });
                    });

                    col.Item().PaddingTop(6).LineHorizontal(1.5f).LineColor("#16a34a");
                });

                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text(t =>
                            {
                                t.Span("Khách hàng: ").SemiBold();
                                t.Span(data.CustomerName);
                            });
                            var custMeta = new List<string>(2);
                            if (!string.IsNullOrWhiteSpace(data.CustomerPhone))
                                custMeta.Add($"SĐT: {data.CustomerPhone}");
                            if (!string.IsNullOrWhiteSpace(data.CustomerAddress))
                                custMeta.Add(data.CustomerAddress);
                            if (custMeta.Count > 0)
                            {
                                c.Item().Text(string.Join(" • ", custMeta)).FontSize(baseFontSize - 1f).FontColor("#475569");
                            }
                        });

                        row.AutoItem().AlignMiddle()
                            .Border(1).BorderColor(statusColorHex)
                            .PaddingHorizontal(8).PaddingVertical(2)
                            .Text(statusLabel).FontSize(baseFontSize - 1.5f).Bold().FontColor(statusColorHex);
                    });

                    col.Item().PaddingTop(8).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(isA4 ? 26 : 20);
                            columns.RelativeColumn(4);
                            columns.ConstantColumn(isA4 ? 46 : 36);
                            columns.ConstantColumn(isA4 ? 40 : 32);
                            columns.ConstantColumn(isA4 ? 68 : 54);
                            columns.ConstantColumn(isA4 ? 56 : 44);
                            columns.ConstantColumn(isA4 ? 76 : 60);
                        });

                        table.Header(header =>
                        {
                            void HeaderCell(string text, bool alignRight = false, bool alignCenter = false)
                            {
                                var cell = header.Cell().Background("#f0fdf4").BorderBottom(1).BorderColor("#bbf7d0").Padding(4);
                                var t = alignRight ? cell.AlignRight().Text(text) : alignCenter ? cell.AlignCenter().Text(text) : cell.Text(text);
                                t.FontSize(baseFontSize - 1f).Bold().FontColor("#15803d");
                            }

                            HeaderCell("#", alignCenter: true);
                            HeaderCell("Tên hàng hóa");
                            HeaderCell("Đơn vị", alignCenter: true);
                            HeaderCell("Số lượng", alignRight: true);
                            HeaderCell("Đơn giá", alignRight: true);
                            HeaderCell("Giảm giá", alignRight: true);
                            HeaderCell("Thành tiền", alignRight: true);
                        });

                        foreach (var item in data.Items)
                        {
                            void BodyCell(string text, bool alignRight = false, bool alignCenter = false, bool bold = false)
                            {
                                var cell = table.Cell().BorderBottom(0.5f).BorderColor("#e2e8f0").Padding(4);
                                var t = alignRight ? cell.AlignRight().Text(text) : alignCenter ? cell.AlignCenter().Text(text) : cell.Text(text);
                                var styled = t.FontSize(baseFontSize - 0.5f);
                                if (bold) styled.SemiBold();
                            }

                            BodyCell(item.Index.ToString(), alignCenter: true);
                            BodyCell(item.ProductName);
                            BodyCell(item.UomName, alignCenter: true);
                            BodyCell(FormatHelpers.Qty(item.Qty), alignRight: true);
                            BodyCell(FormatHelpers.VndNumber(item.UnitPrice), alignRight: true);
                            BodyCell(item.LineDiscountAmount > 0m ? FormatHelpers.VndNumber(item.LineDiscountAmount) : "—", alignRight: true);
                            BodyCell(FormatHelpers.VndNumber(item.LineTotal), alignRight: true, bold: true);
                        }
                    });

                    col.Item().PaddingTop(10).BorderTop(0.75f).BorderColor("#cbd5e1").PaddingTop(8).Row(row =>
                    {
                        row.RelativeItem().PaddingRight(10).Column(left =>
                        {
                            var payText = data.Payments.Count > 0
                                ? string.Join("; ", data.Payments.Select(p => $"{p.FundAccountName}: {FormatHelpers.Vnd(p.Amount)}"))
                                : "Chưa thu tiền";
                            left.Item().Text(t =>
                            {
                                t.Span("Thanh toán: ").Bold();
                                t.Span(payText).FontColor("#334155");
                            });

                            if (showDebtHistory && !data.IsRetail)
                            {
                                left.Item().PaddingTop(3).Text(t =>
                                {
                                    var debtLabel = data.Status == DocumentStatuses.Completed
                                        ? "  •  Tổng nợ hiện tại: "
                                        : "  •  Dự kiến sau đơn: ";
                                    t.Span("Nợ cũ: ").FontColor("#475569");
                                    t.Span(FormatHelpers.Vnd(data.OldDebtSnapshot)).Bold();
                                    t.Span(debtLabel).FontColor("#475569");
                                    t.Span(FormatHelpers.Vnd(data.TotalDebtNow)).Bold().FontColor("#dc2626");
                                });
                            }

                            if (!string.IsNullOrWhiteSpace(data.FooterNote))
                            {
                                left.Item().PaddingTop(6).Text(data.FooterNote).Italic().FontSize(baseFontSize - 1f).FontColor("#64748b");
                            }
                        });

                        row.ConstantItem(isA4 ? 190 : 155).AlignRight().Column(right =>
                        {
                            void SummaryLine(string label, string value, bool bold = false, string? color = null)
                            {
                                right.Item().Row(r =>
                                {
                                    r.RelativeItem().Text(label).FontSize(baseFontSize - 0.5f).FontColor("#475569");
                                    var val = r.AutoItem().AlignRight().Text(value).FontSize(baseFontSize - 0.5f);
                                    if (bold) val.Bold();
                                    if (!string.IsNullOrEmpty(color)) val.FontColor(color);
                                });
                            }

                            SummaryLine("Tổng tiền hàng:", FormatHelpers.Vnd(data.SubtotalAmount));
                            if (data.OrderDiscountAmount > 0m)
                                SummaryLine("Giảm giá đơn:", "-" + FormatHelpers.Vnd(data.OrderDiscountAmount));

                            if (data.CreditUsedAmount > 0m)
                            {
                                SummaryLine("Tổng tiền đơn:", FormatHelpers.Vnd(data.OrderTotal), bold: true);
                                SummaryLine("Trừ tiền hàng trả:", "-" + FormatHelpers.Vnd(data.CreditUsedAmount), color: "#15803d");
                                var payableAfterCredit = Math.Max(0m, data.OrderTotal - data.CreditUsedAmount);
                                right.Item().PaddingVertical(2).Row(r =>
                                {
                                    r.RelativeItem().Text("Phải thanh toán:").FontSize(baseFontSize + 1f).Bold().FontColor("#15803d");
                                    r.AutoItem().AlignRight().Text(FormatHelpers.Vnd(payableAfterCredit)).FontSize(baseFontSize + 1.5f).Bold().FontColor("#15803d");
                                });
                            }
                            else
                            {
                                right.Item().PaddingVertical(2).Row(r =>
                                {
                                    r.RelativeItem().Text("Tổng thanh toán:").FontSize(baseFontSize + 1f).Bold().FontColor("#15803d");
                                    r.AutoItem().AlignRight().Text(FormatHelpers.Vnd(data.OrderTotal)).FontSize(baseFontSize + 1.5f).Bold().FontColor("#15803d");
                                });
                            }

                            SummaryLine("Đã thu:", FormatHelpers.Vnd(data.PaidAmount), bold: true);
                            SummaryLine("Còn nợ:", FormatHelpers.Vnd(data.RemainingDebt), bold: true, color: data.RemainingDebt > 0m ? "#dc2626" : "#475569");
                        });

                        if (qrPngBytes is { Length: > 0 })
                        {
                            row.ConstantItem(isA4 ? 76 : 64).PaddingLeft(8).Column(qrCol =>
                            {
                                qrCol.Item().Width(isA4 ? 68 : 56).Height(isA4 ? 68 : 56).Image(qrPngBytes).FitArea();
                                qrCol.Item().AlignCenter().PaddingTop(2)
                                    .Text($"VietQR • {data.VietQrBankName ?? ""}".Trim(' ', '•'))
                                    .FontSize(7f).FontColor("#475569");
                            });
                        }
                    });

                    col.Item().PaddingTop(14).Row(sign =>
                    {
                        sign.RelativeItem().AlignCenter().Text("Người mua hàng").FontSize(baseFontSize - 1f).SemiBold().FontColor("#475569");
                        sign.RelativeItem().AlignCenter().Text("Người bán hàng").FontSize(baseFontSize - 1f).SemiBold().FontColor("#475569");
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    public GeneratedPdfResult GenerateUserGuidePdf()
    {
        var bytes = BuildUserGuidePdfBytes(env.WebRootPath, env.ContentRootPath);
        return new GeneratedPdfResult(bytes, "Huong_Dan_Su_Dung_Kiot.pdf");
    }

    public static byte[] BuildUserGuidePdfBytes(string? webRootPath, string? contentRootPath = null)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var fontFamily = EnsureVietnameseFontRegistered(contentRootPath);

        var resolvedWebRoot = !string.IsNullOrWhiteSpace(webRootPath) && Directory.Exists(webRootPath)
            ? webRootPath
            : !string.IsNullOrWhiteSpace(contentRootPath)
                ? Path.Combine(contentRootPath, "wwwroot")
                : Path.Combine(AppContext.BaseDirectory, "wwwroot");

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(24, Unit.Point);
                page.DefaultTextStyle(x => x.FontFamily(fontFamily).FontSize(9.5f).FontColor("#0f172a"));

                page.Header().PaddingBottom(8).BorderBottom(1.5f).BorderColor("#16a34a").Row(row =>
                {
                    row.RelativeItem().Text("HƯỚNG DẪN SỬ DỤNG HỆ THỐNG KIOT")
                        .FontSize(13).Bold().FontColor("#15803d");
                    row.AutoItem().AlignBottom().Text($"Ngày xuất: {VietnamClock.TodayDate():dd/MM/yyyy}")
                        .FontSize(8.5f).FontColor("#64748b");
                });

                page.Content().PaddingTop(10).Column(col =>
                {
                    col.Item().Text("Muốn làm gì → Vào đâu? (Tra cứu nhanh)")
                        .FontSize(11.5f).Bold().FontColor("#15803d");

                    col.Item().PaddingTop(6).PaddingBottom(12).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(1.45f);
                            c.RelativeColumn(1f);
                        });

                        table.Header(h =>
                        {
                            h.Cell().Background("#f0fdf4").BorderBottom(1).BorderColor("#bbf7d0").Padding(5)
                                .Text("Việc cần làm").FontSize(8.5f).Bold().FontColor("#15803d");
                            h.Cell().Background("#f0fdf4").BorderBottom(1).BorderColor("#bbf7d0").Padding(5)
                                .Text("Vào menu").FontSize(8.5f).Bold().FontColor("#15803d");
                        });

                        foreach (var q in UserGuideData.QuickLookups)
                        {
                            table.Cell().BorderBottom(0.5f).BorderColor("#e2e8f0").Padding(4.5f)
                                .Text(q.Need).FontSize(8.5f);
                            table.Cell().BorderBottom(0.5f).BorderColor("#e2e8f0").Padding(4.5f)
                                .Text(q.MenuPath).FontSize(8.5f).SemiBold().FontColor("#15803d");
                        }
                    });

                    foreach (var sec in UserGuideData.Sections)
                    {
                        col.Item().PaddingTop(10).Border(0.75f).BorderColor("#cbd5e1").Padding(10).Column(secCol =>
                        {
                            secCol.Item().Text(sec.Title).FontSize(11.5f).Bold().FontColor("#15803d");
                            secCol.Item().PaddingTop(2).Text(t =>
                            {
                                t.Span("Vào: ").Bold().FontSize(8.5f).FontColor("#475569");
                                t.Span(sec.WhereToGo).FontSize(8.5f).FontColor("#475569");
                            });
                            secCol.Item().PaddingTop(4).PaddingBottom(6).Text(sec.Summary).FontSize(9f);

                            foreach (var step in sec.Steps)
                            {
                                secCol.Item().PaddingBottom(3).Row(sr =>
                                {
                                    sr.ConstantItem(16).AlignTop().PaddingTop(1).Container()
                                        .Width(13).Height(13).Background("#16a34a").AlignCenter().AlignMiddle()
                                        .Text(step.Number.ToString(CultureInfo.InvariantCulture))
                                        .FontSize(7.5f).Bold().FontColor("#ffffff");

                                    sr.RelativeItem().PaddingLeft(4).Text(t =>
                                    {
                                        t.Span($"{step.Action}: ").Bold().FontSize(9f);
                                        t.Span(step.Detail).FontSize(9f);
                                    });
                                });
                            }

                            if (!string.IsNullOrWhiteSpace(sec.Example))
                            {
                                secCol.Item().PaddingTop(4).Background("#f0fdf4").Border(0.5f).BorderColor("#bbf7d0").Padding(6)
                                    .Text(t =>
                                    {
                                        t.Span("Ví dụ: ").Bold().FontSize(8.5f).FontColor("#166534");
                                        t.Span(sec.Example).FontSize(8.5f);
                                    });
                            }

                            if (!string.IsNullOrWhiteSpace(sec.Tip))
                            {
                                secCol.Item().PaddingTop(4).Background("#fffbeb").Border(0.5f).BorderColor("#fde68a").Padding(6)
                                    .Text(t =>
                                    {
                                        t.Span("Lưu ý: ").Bold().FontSize(8.5f).FontColor("#b45309");
                                        t.Span(sec.Tip).FontSize(8.5f).FontColor("#475569");
                                    });
                            }

                            foreach (var shot in sec.Screenshots)
                            {
                                var rel = shot.ImageUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
                                var imgPath = Path.Combine(resolvedWebRoot, rel);
                                if (!File.Exists(imgPath))
                                    continue;

                                var imgBytes = File.ReadAllBytes(imgPath);
                                secCol.Item().ShowEntire().PaddingTop(8).Column(imgCol =>
                                {
                                    imgCol.Item().Border(0.5f).BorderColor("#cbd5e1").Image(imgBytes).FitWidth();
                                    imgCol.Item().PaddingTop(2).Text(shot.Caption)
                                        .FontSize(8f).Italic().FontColor("#475569");
                                });
                            }
                        });
                    }
                });

                page.Footer().AlignRight().Text(x =>
                {
                    x.Span("Trang ").FontSize(8f).FontColor("#64748b");
                    x.CurrentPageNumber().FontSize(8f).FontColor("#64748b");
                    x.Span(" / ").FontSize(8f).FontColor("#64748b");
                    x.TotalPages().FontSize(8f).FontColor("#64748b");
                });
            });
        });

        return doc.GeneratePdf();
    }

    private static string EnsureVietnameseFontRegistered(string? contentRootPath)
    {
        if (_resolvedFontFamily is not null)
            return _resolvedFontFamily;

        lock (FontSync)
        {
            if (_resolvedFontFamily is not null)
                return _resolvedFontFamily;

            var candidateDirs = new List<string>();
            if (!string.IsNullOrWhiteSpace(contentRootPath))
                candidateDirs.Add(Path.Combine(contentRootPath, "Resources", "Fonts"));
            candidateDirs.Add(Path.Combine(AppContext.BaseDirectory, "Resources", "Fonts"));

            foreach (var dir in candidateDirs)
            {
                if (!Directory.Exists(dir)) continue;
                var ttfs = Directory.GetFiles(dir, "*.ttf");
                if (ttfs.Length > 0)
                {
                    foreach (var f in ttfs)
                    {
                        using var fs = File.OpenRead(f);
                        FontManager.RegisterFont(fs);
                    }

                    var first = Path.GetFileNameWithoutExtension(ttfs[0]);
                    _resolvedFontFamily = first.Contains("Inter", StringComparison.OrdinalIgnoreCase)
                        ? "Inter"
                        : first.Contains("Roboto", StringComparison.OrdinalIgnoreCase)
                            ? "Roboto"
                            : first.Contains("DejaVu", StringComparison.OrdinalIgnoreCase)
                                ? "DejaVu Sans"
                                : "Arial";
                    return _resolvedFontFamily;
                }
            }

            if (OperatingSystem.IsLinux())
            {
                var dejavuFiles = new[]
                {
                    "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                    "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
                    "/usr/share/fonts/truetype/dejavu/DejaVuSans-Oblique.ttf"
                };
                if (File.Exists(dejavuFiles[0]))
                {
                    foreach (var f in dejavuFiles.Where(File.Exists))
                    {
                        using var fs = File.OpenRead(f);
                        FontManager.RegisterFont(fs);
                    }
                    _resolvedFontFamily = "DejaVu Sans";
                    return _resolvedFontFamily;
                }
            }
            else if (OperatingSystem.IsWindows())
            {
                var winFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                var arialFiles = new[]
                {
                    Path.Combine(winFonts, "arial.ttf"),
                    Path.Combine(winFonts, "arialbd.ttf"),
                    Path.Combine(winFonts, "ariali.ttf"),
                    Path.Combine(winFonts, "arialbi.ttf")
                };
                if (File.Exists(arialFiles[0]))
                {
                    foreach (var f in arialFiles.Where(File.Exists))
                    {
                        using var fs = File.OpenRead(f);
                        FontManager.RegisterFont(fs);
                    }
                    _resolvedFontFamily = "Arial";
                    return _resolvedFontFamily;
                }
            }

            _resolvedFontFamily = "Lato";
            return _resolvedFontFamily;
        }
    }

    private static string SanitizeFileToken(string raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return fallback;

        var normalized = raw.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark)
                continue;

            var mapped = ch switch
            {
                'đ' => 'd',
                'Đ' => 'D',
                _ => ch
            };

            if ((mapped >= 'a' && mapped <= 'z')
                || (mapped >= 'A' && mapped <= 'Z')
                || (mapped >= '0' && mapped <= '9')
                || mapped == '-'
                || mapped == '_')
            {
                sb.Append(mapped);
            }
            else if (sb.Length == 0 || sb[^1] != '_')
            {
                sb.Append('_');
            }
        }

        var token = sb.ToString().Trim('_');
        return string.IsNullOrEmpty(token) ? fallback : token;
    }

    public async Task<GeneratedExportResult> ExportProductsAsync(
        ProductFilterQuery filter,
        string format = "xlsx",
        CancellationToken ct = default)
    {
        var items = await inventoryService.SearchProductsAsync(filter, ct);
        var headers = new[]
        {
            "Mã hàng", "Tên sản phẩm", "Nhóm hàng", "Vị trí kệ", "Đơn vị nhỏ nhất",
            "Giá vốn trung bình", "Giá bán lẻ", "Giá Thợ/Gara", "Giá Đại lý cấp 1",
            "Đang có", "Đang giữ", "Còn bán được", "Trạng thái"
        };

        var rows = items.Select(p => new object?[]
        {
            p.Sku,
            p.Name,
            p.CategoryName,
            p.StorageLocation,
            p.BaseUomName,
            p.AvgCostPrice,
            p.RetailPrice,
            p.MechanicPrice,
            p.DealerPrice,
            p.OnHandQty,
            p.ReservedQty,
            p.AvailableQty,
            p.IsActive ? "Đang bán" : "Ngừng bán"
        }).ToList();

        var isCsv = string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase);
        var stamp = VietnamClock.NowVietnam.ToString("yyyyMMdd_HHmm");
        if (isCsv)
            return new GeneratedExportResult(BuildCsvBytes(headers, rows), $"DanhSachSanPham_{stamp}.csv", true);

        var bytes = BuildExcelBytes(
            sheetName: "SanPham",
            reportTitle: "DANH SÁCH SẢN PHẨM & TỒN KHO",
            subtitle: $"Xuất lúc {VietnamClock.FormatDateTime(VietnamClock.UtcNow)} • Tổng {items.Count} mặt hàng",
            headers: headers,
            rows: rows,
            moneyColIndices: [5, 6, 7, 8],
            qtyColIndices: [9, 10, 11],
            sumColIndices: [9, 10, 11]);

        return new GeneratedExportResult(bytes, $"DanhSachSanPham_{stamp}.xlsx", false);
    }

    public async Task<GeneratedExportResult> ExportCashbookAsync(
        CashbookFilterRequest filter,
        string format = "xlsx",
        CancellationToken ct = default)
    {
        var summary = await cashbookService.GetSummaryAndTransactionsAsync(filter, ct);
        var headers = new[]
        {
            "Mã phiếu", "Thời gian", "Ví tiền", "Loại", "Nguồn",
            "Danh mục chi phí", "Nhóm tính Lãi/Lỗ", "Tính Lãi/Lỗ", "Phiếu liên quan",
            "Nội dung / Ghi chú", "Số tiền", "Còn lại trong ví"
        };

        var rows = summary.Transactions.Select(t => new object?[]
        {
            t.Code,
            VietnamClock.FormatDateTime(t.TxDate),
            t.FundAccountName,
            UiTextHelpers.CashTxTypeLabel(t.TxType),
            UiTextHelpers.CashSourceTypeLabel(t.SourceType),
            t.ExpenseCategoryName ?? "—",
            UiTextHelpers.SegmentScopeLabel(t.SegmentScope),
            t.IncludeInPnl ? "Có" : "Không",
            t.RefCode ?? "—",
            t.Note ?? string.Empty,
            t.TxType is CashTxTypes.Expense or CashTxTypes.TransferOut ? -t.Amount : t.Amount,
            t.BalanceAfter
        }).ToList();

        var isCsv = string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase);
        var stamp = VietnamClock.NowVietnam.ToString("yyyyMMdd_HHmm");
        if (isCsv)
            return new GeneratedExportResult(BuildCsvBytes(headers, rows), $"SoQuyThuChi_{stamp}.csv", true);

        var bytes = BuildExcelBytes(
            sheetName: "SoQuy",
            reportTitle: "SỔ QUỸ THU – CHI ĐA TÀI KHOẢN",
            subtitle: $"Xuất lúc {VietnamClock.FormatDateTime(VietnamClock.UtcNow)} • {summary.Transactions.Count} giao dịch",
            headers: headers,
            rows: rows,
            moneyColIndices: [10, 11],
            qtyColIndices: [],
            sumColIndices: [10]);

        return new GeneratedExportResult(bytes, $"SoQuyThuChi_{stamp}.xlsx", false);
    }

    public async Task<GeneratedExportResult> ExportPnlAsync(
        DateOnly fromDate,
        DateOnly toDate,
        bool includeStockAdj,
        string format = "xlsx",
        CancellationToken ct = default)
    {
        var pnl = await reportService.GetPnlAsync(fromDate, toDate, includeStockAdj, ct);
        var headers = new[]
        {
            "Mục",
            "Khách lẻ",
            "Khách buôn (Tổng)",
            "Cả cửa hàng"
        };

        var rows = new List<object?[]>
        {
            new object?[] { "Tiền bán thực tế", pnl.RetailNetRevenue, pnl.WholesaleNetRevenue, pnl.NetRevenueTotal },
            new object?[] { "(-) Tiền vốn hàng bán", -pnl.RetailCogs, -pnl.WholesaleCogs, -pnl.CogsTotal },
            new object?[] { "(=) Tiền lời bán hàng", pnl.RetailGrossProfit, pnl.WholesaleGrossProfit, pnl.GrossProfitTotal },
            new object?[] { "(-) Chi phí riêng từng nhóm", -pnl.DirectRetailExpense, -pnl.DirectWholesaleExpense, -(pnl.DirectRetailExpense + pnl.DirectWholesaleExpense) },
            new object?[] { "(-) Chi phí chung (chia theo tiền bán)", -pnl.SharedRetailAllocated, -pnl.SharedWholesaleAllocated, -pnl.SharedExpenseTotal },
            new object?[] { "(+/-) Hao hụt kiểm kho & trả hàng", pnl.StockAdjRetailAllocated, pnl.StockAdjWholesaleAllocated, pnl.EffectiveStockAdj },
            new object?[] { "(+) Thu nhập khác", 0m, 0m, pnl.OtherPnlIncome },
            new object?[] { "(=) LÃI THỰC CÒN LẠI", pnl.RetailNetProfit, pnl.WholesaleNetProfit, pnl.NetProfitTotal }
        };

        var isCsv = string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase);
        var rangeTag = $"{pnl.FromDate:yyyyMMdd}_{pnl.ToDate:yyyyMMdd}";
        if (isCsv)
            return new GeneratedExportResult(BuildCsvBytes(headers, rows), $"BaoCao_LaiLo_{rangeTag}.csv", true);

        var bytes = BuildExcelBytes(
            sheetName: "LaiLo_BuonVaLe",
            reportTitle: "BÁO CÁO LÃI / LỖ THỰC TẾ — KHÁCH BUÔN VÀ KHÁCH LẺ",
            subtitle: $"Kỳ báo cáo: {pnl.FromDate:dd/MM/yyyy} đến {pnl.ToDate:dd/MM/yyyy} • {(includeStockAdj ? "Có tính hao hụt kiểm kho" : "Không tính kiểm kho")}",
            headers: headers,
            rows: rows,
            moneyColIndices: [1, 2, 3],
            qtyColIndices: [],
            sumColIndices: [],
            appendSumRow: false);

        return new GeneratedExportResult(bytes, $"BaoCao_LaiLo_BuonVsLe_{rangeTag}.xlsx", false);
    }

    public async Task<GeneratedExportResult> ExportInventoryReportAsync(
        DateOnly fromDate,
        DateOnly toDate,
        long? categoryId,
        string? location,
        string format = "xlsx",
        CancellationToken ct = default)
    {
        var inv = await reportService.GetInventoryReportAsync(fromDate, toDate, categoryId, location, ct);
        var headers = new[]
        {
            "Mã hàng", "Tên sản phẩm", "Nhóm hàng", "Vị trí kệ", "Đơn vị nhỏ nhất",
            "Tồn đầu", "Đã nhập", "Đã xuất", "Kiểm kho",
            "Tồn cuối", "Giá vốn trung bình", "Tiền hàng tồn"
        };

        var rows = inv.Rows.Select(r => new object?[]
        {
            r.Sku,
            r.Name,
            r.CategoryName,
            r.StorageLocation,
            r.BaseUomName,
            r.OpeningQty,
            r.InQty,
            r.OutQty,
            r.AdjQty,
            r.ClosingQty,
            r.AvgCostPrice,
            r.InventoryValue
        }).ToList();

        var isCsv = string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase);
        var rangeTag = $"{inv.FromDate:yyyyMMdd}_{inv.ToDate:yyyyMMdd}";
        if (isCsv)
            return new GeneratedExportResult(BuildCsvBytes(headers, rows), $"BaoCao_XuatNhapTon_{rangeTag}.csv", true);

        var bytes = BuildExcelBytes(
            sheetName: "XuatNhapTon",
            reportTitle: "BÁO CÁO XUẤT – NHẬP – TỒN KHO & GIÁ TRỊ KHO",
            subtitle: $"Kỳ báo cáo: {inv.FromDate:dd/MM/yyyy} đến {inv.ToDate:dd/MM/yyyy} • Tổng giá trị kho: {FormatHelpers.Vnd(inv.TotalInventoryValue)}",
            headers: headers,
            rows: rows,
            moneyColIndices: [10, 11],
            qtyColIndices: [5, 6, 7, 8, 9],
            sumColIndices: [5, 6, 7, 8, 9, 11]);

        return new GeneratedExportResult(bytes, $"BaoCao_XuatNhapTon_{rangeTag}.xlsx", false);
    }

    public async Task<GeneratedExportResult> ExportDebtAgingAsync(
        string partyType,
        string format = "xlsx",
        CancellationToken ct = default)
    {
        var aging = await reportService.GetDebtAgingAsync(partyType, ct);
        var partyLabel = aging.PartyType == "AP" ? "Nhà cung cấp" : "Khách hàng";
        var headers = new[]
        {
            "Mã đối tác", "Tên đối tác", "Số điện thoại",
            "Trong hạn", "Quá 1–15 ngày", "Quá 16–30 ngày", "Quá > 30 ngày", "Tổng nợ"
        };

        var rows = aging.Rows.Select(r => new object?[]
        {
            r.PartyCode,
            r.PartyName,
            r.Phone ?? "—",
            r.InTerm,
            r.Overdue1To15,
            r.Overdue16To30,
            r.OverdueOver30,
            r.TotalDebt
        }).ToList();

        var isCsv = string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase);
        var dateTag = aging.AsOfDate.ToString("yyyyMMdd");
        if (isCsv)
            return new GeneratedExportResult(BuildCsvBytes(headers, rows), $"BaoCao_TuoiNo_{aging.PartyType}_{dateTag}.csv", true);

        var bytes = BuildExcelBytes(
            sheetName: $"TuoiNo_{aging.PartyType}",
            reportTitle: $"THEO DÕI THỜI GIAN NỢ — {partyLabel.ToUpperInvariant()}",
            subtitle: $"Tính đến ngày {aging.AsOfDate:dd/MM/yyyy} • Tổng nợ: {FormatHelpers.Vnd(aging.GrandTotalDebt)}",
            headers: headers,
            rows: rows,
            moneyColIndices: [3, 4, 5, 6, 7],
            qtyColIndices: [],
            sumColIndices: [3, 4, 5, 6, 7]);

        return new GeneratedExportResult(bytes, $"BaoCao_TuoiNo_{aging.PartyType}_{dateTag}.xlsx", false);
    }

    public static byte[] BuildExcelBytes(
        string sheetName,
        string reportTitle,
        string subtitle,
        IReadOnlyList<string> headers,
        IReadOnlyList<object?[]> rows,
        int[] moneyColIndices,
        int[] qtyColIndices,
        int[] sumColIndices,
        bool appendSumRow = true)
    {
        EnsureClosedXmlConfigured();

        var moneySet = moneyColIndices.ToHashSet();
        var qtySet = qtyColIndices.ToHashSet();
        var sumSet = sumColIndices.ToHashSet();

        using var wb = new XLWorkbook();
        var safeSheetName = sheetName.Length > 31 ? sheetName[..31] : sheetName;
        var ws = wb.Worksheets.Add(safeSheetName);

        ws.Cell(1, 1).Value = reportTitle;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 13;
        ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#15803d");

        ws.Cell(2, 1).Value = subtitle;
        ws.Cell(2, 1).Style.Font.FontSize = 10;
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#475569");

        const int headerRow = 4;
        var colWidths = new int[headers.Count];

        for (var c = 0; c < headers.Count; c++)
        {
            var cell = ws.Cell(headerRow, c + 1);
            cell.Value = headers[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#dcfce7");
            cell.Style.Font.FontColor = XLColor.FromHtml("#14532d");
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
            if (moneySet.Contains(c) || qtySet.Contains(c))
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            colWidths[c] = Math.Max(12, headers[c].Length + 4);
        }

        ws.SheetView.FreezeRows(headerRow);

        var dataStartRow = headerRow + 1;
        for (var r = 0; r < rows.Count; r++)
        {
            var rowIdx = dataStartRow + r;
            var rowData = rows[r];

            for (var c = 0; c < headers.Count; c++)
            {
                var val = c < rowData.Length ? rowData[c] : null;
                var cell = ws.Cell(rowIdx, c + 1);

                switch (val)
                {
                    case null:
                        cell.Value = string.Empty;
                        break;
                    case decimal dec:
                        cell.Value = dec;
                        if (moneySet.Contains(c))
                            cell.Style.NumberFormat.Format = "#,##0";
                        else if (qtySet.Contains(c))
                            cell.Style.NumberFormat.Format = "#,##0.####";
                        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                        colWidths[c] = Math.Max(colWidths[c], dec.ToString("#,##0", CultureInfo.InvariantCulture).Length + 4);
                        break;
                    case int iv:
                        cell.Value = iv;
                        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                        break;
                    case long lv:
                        cell.Value = lv;
                        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                        break;
                    default:
                        var s = val.ToString() ?? string.Empty;
                        cell.Value = s;
                        colWidths[c] = Math.Max(colWidths[c], Math.Min(46, s.Length + 3));
                        break;
                }
            }
        }

        if (appendSumRow && rows.Count > 0 && sumSet.Count > 0)
        {
            var sumRowIdx = dataStartRow + rows.Count;
            var dataEndRow = sumRowIdx - 1;

            ws.Cell(sumRowIdx, 1).Value = "Tổng cộng";
            ws.Cell(sumRowIdx, 1).Style.Font.Bold = true;

            for (var c = 0; c < headers.Count; c++)
            {
                var cell = ws.Cell(sumRowIdx, c + 1);
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#f0fdf4");
                cell.Style.Border.TopBorder = XLBorderStyleValues.Thin;

                if (sumSet.Contains(c))
                {
                    var colLetter = ws.Column(c + 1).ColumnLetter();
                    cell.FormulaA1 = $"SUM({colLetter}{dataStartRow}:{colLetter}{dataEndRow})";
                    cell.Style.NumberFormat.Format = moneySet.Contains(c) ? "#,##0" : "#,##0.####";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }
            }
        }

        for (var c = 0; c < headers.Count; c++)
            ws.Column(c + 1).Width = Math.Clamp(colWidths[c], 12, 48);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public static byte[] BuildCsvBytes(IReadOnlyList<string> headers, IReadOnlyList<object?[]> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", headers.Select(EscapeCsvField)));

        foreach (var row in rows)
        {
            var fields = new string[headers.Count];
            for (var c = 0; c < headers.Count; c++)
            {
                var val = c < row.Length ? row[c] : null;
                fields[c] = val switch
                {
                    null => string.Empty,
                    decimal d => d.ToString(CultureInfo.InvariantCulture),
                    int i => i.ToString(CultureInfo.InvariantCulture),
                    long l => l.ToString(CultureInfo.InvariantCulture),
                    _ => EscapeCsvField(val.ToString() ?? string.Empty)
                };
            }
            sb.AppendLine(string.Join(",", fields));
        }

        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        var preamble = encoding.GetPreamble();
        var body = encoding.GetBytes(sb.ToString());
        var combined = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, combined, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, combined, preamble.Length, body.Length);
        return combined;
    }

    private static string EscapeCsvField(string raw)
    {
        var safe = raw.Length > 0 && raw[0] is '=' or '+' or '-' or '@' or '\t' or '\r'
            ? "'" + raw
            : raw;
        if (!safe.Contains(',') && !safe.Contains('"') && !safe.Contains('\n') && !safe.Contains('\r'))
            return safe;
        return $"\"{safe.Replace("\"", "\"\"")}\"";
    }

    private static void EnsureClosedXmlConfigured()
    {
        if (_closedXmlInitialized) return;
        lock (ClosedXmlInitSync)
        {
            if (_closedXmlInitialized) return;
            try
            {
                LoadOptions.DefaultGraphicEngine = new DefaultGraphicEngine("DejaVu Sans");
            }
            catch
            {
                // Fallback when DejaVu Sans is absent (e.g. default Windows host); explicit column widths prevent reliance on font metrics
            }
            _closedXmlInitialized = true;
        }
    }
}
