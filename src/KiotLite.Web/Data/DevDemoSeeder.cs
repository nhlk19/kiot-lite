using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace KiotLite.Web.Data;

/// <summary>
/// Rich, self-consistent Development demo seeder matching all scenarios in 04_Mockup/Huong_Dan_Su_Dung_Va_Test.md
/// plus realistic 45-day sales, purchasing, return, stock-take, debt, cashbook history, and WebP MinIO product/logo images.
/// Never runs in Production (004_seed_defaults.sql stays clean with 0 stock, 0 debt, 0 cash per DECISION-09).
/// </summary>
public static class DevDemoSeeder
{
    private static readonly object FontSync = new();
    private static string? _demoFontFamily;

    private static readonly Dictionary<string, (string BgHex, string AccentHex, string ShortTag)> ProductVisualMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["DN-CAS-1L"] = ("#f0fdf4", "#15803d", "CASTROL"),
            ["LN-HON-WIN"] = ("#ecfeff", "#0284c7", "LOC NHOT"),
            ["BG-NGK-IRD"] = ("#fefce8", "#ca8a04", "NGK IRD"),
            ["NLM-LIQ-1L"] = ("#fef2f2", "#dc2626", "LIQUI"),
            ["DN-MOT-7100"] = ("#eff6ff", "#2563eb", "MOTUL"),
            ["MB-SKF-500G"] = ("#f5f3ff", "#7c3aed", "SKF LGHP"),
            ["MP-BRE-YAM"] = ("#fff7ed", "#ea580c", "BREMBO"),
            ["DN-SHL-AX7"] = ("#f8fafc", "#475569", "SHELL"),
            ["NSD-DID-428"] = ("#fef3c7", "#b45309", "DID 428"),
            ["LG-HON-AB"] = ("#ecfdf5", "#059669", "LOC GIO"),
            ["DP-MOT-DOT4"] = ("#f0f9ff", "#0369a1", "DOT 4"),
            ["XS-LIQ-400"] = ("#fdf2f8", "#be185d", "XIT SEN")
        };

    public static async Task<bool> SeedAsync(
        IDbContextFactory<AppDbContext> dbFactory,
        MediaService? mediaService = null,
        CancellationToken ct = default)
    {
        var alreadySeeded = false;
        await using (var checkDb = await dbFactory.CreateDbContextAsync(ct))
        {
            alreadySeeded = await checkDb.Products.AnyAsync(p => p.Sku == "DN-CAS-1L", ct);
        }

        if (alreadySeeded)
        {
            if (mediaService is not null)
                await EnsureDemoMediaUploadedAsync(dbFactory, mediaService, ct);
            return false;
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var today = VietnamClock.TodayDate();

        // 1. Store settings
        var store = await db.StoreSettings.FirstAsync(s => s.Id == 1, ct);
        store.StoreName = "Cửa hàng Phụ tùng & Dầu nhớt Hùng Dũng";
        store.Phone = "0912 345 678";
        store.Address = "128 Đường Giải Phóng, Q. Hai Bà Trưng, Hà Nội";
        store.DefaultPrintSize = PrintSizes.A5;
        store.ApDueSoonDays = 2;
        store.FooterNote = "Cảm ơn Quý khách đã ủng hộ! Hỗ trợ đổi trả trong 7 ngày còn nguyên tem.";
        store.VietQrBankBin = "970418";
        store.VietQrAccountNo = "21510008899112";
        store.VietQrAccountName = "NGUYEN HUNG DUNG";

        // 2. Fund accounts (3 active wallets with realistic opening balances)
        var cash = await db.FundAccounts.FirstAsync(f => f.Code == "CASH", ct);
        cash.Name = "Tiền mặt tại quầy";
        cash.BankName = "Két thu ngân";
        cash.AccountNo = "Két quầy 01";
        cash.OpeningBalance = 12_000_000m;
        cash.CurrentBalance = 12_000_000m;

        var bank = await db.FundAccounts.FirstAsync(f => f.Code == "BUSINESS_BANK", ct);
        bank.Name = "Ngân hàng Hộ KD (BIDV)";
        bank.BankName = "BIDV";
        bank.AccountNo = "21510008899112";
        bank.OpeningBalance = 80_000_000m;
        bank.CurrentBalance = 80_000_000m;

        var momo = await EnsureFundAccountAsync(db, "MOMO_SHOP", "Ví MoMo cửa hàng", FundAccountTypes.EWallet, "MoMo", "0912345678", 5_000_000m, ct);

        // 3. Categories, Locations, Expense Categories, Purchase Cost Types
        var catOil = await EnsureCategoryAsync(db, "Dầu nhớt động cơ", ct);
        var catParts = await EnsureCategoryAsync(db, "Phụ tùng bảo dưỡng", ct);
        var catFluids = await EnsureCategoryAsync(db, "Dung dịch làm mát & Phụ gia", ct);
        var catChain = await EnsureCategoryAsync(db, "Nhông sên dĩa & Truyền động", ct);

        await EnsureLocationAsync(db, "Kệ A1 - Tầng 1", "Khu dầu nhớt cao cấp", ct);
        await EnsureLocationAsync(db, "Kệ A1 - Tầng 2", "Khu dầu nhớt phổ thông", ct);
        await EnsureLocationAsync(db, "Kệ A2 - Tầng 1", "Dung dịch làm mát", ct);
        await EnsureLocationAsync(db, "Kệ B1 - Tầng 2", "Phụ tùng lọc & phanh", ct);
        await EnsureLocationAsync(db, "Kệ B2 - Tầng 1", "Bugi & đánh lửa", ct);
        await EnsureLocationAsync(db, "Kệ C1 - Tầng 3", "Mỡ bò & phụ gia", ct);
        await EnsureLocationAsync(db, "Khu D - Hàng thùng", "Kho dự trữ nguyên thùng", ct);

        var expShip = await EnsureExpenseCategoryAsync(db, "Ship nội thành / Giao hàng", true, SegmentScopes.Retail, false, ct);
        var expPack = await EnsureExpenseCategoryAsync(db, "Bao bì / Thùng carton đóng gói", true, SegmentScopes.Wholesale, false, ct);
        var expRent = await EnsureExpenseCategoryAsync(db, "Thuê mặt bằng & Điện nước", true, SegmentScopes.Shared, false, ct);
        var expCounter = await EnsureExpenseCategoryAsync(db, "Chi phí bán lẻ tại quầy", true, SegmentScopes.Retail, false, ct);
        var expPersonal = await db.ExpenseCategories.FirstAsync(c => c.IsSystem, ct);

        await EnsurePurchaseCostTypeAsync(db, "Cước xe tải / Chành xe", PurchaseCostPaidTo.Carrier, ct);
        await EnsurePurchaseCostTypeAsync(db, "Phí bốc xếp / Vận chuyển", PurchaseCostPaidTo.Carrier, ct);
        await EnsurePurchaseCostTypeAsync(db, "Phí trung chuyển NCC thu hộ", PurchaseCostPaidTo.Supplier, ct);

        // 4. Customer Groups & Customers
        var gRetail = await db.CustomerGroups.FirstAsync(g => g.Code == "RETAIL", ct);
        var gMechanic = await db.CustomerGroups.FirstAsync(g => g.Code == "MECHANIC_GARAGE", ct);
        var gDealer = await db.CustomerGroups.FirstAsync(g => g.Code == "DEALER_L1", ct);
        var gBulk = await db.CustomerGroups.FirstAsync(g => g.Code == "WHOLESALE_BULK", ct);

        var custRetail = await db.Customers.FirstAsync(c => c.Code == "KH-LE", ct);
        var custTuanPhat = await CreateCustomerAsync(db, "KH-0001", "Gara Tuấn Phát", "0983 412 560", gMechanic.Id, "45 Ngọc Hồi, Hoàng Mai, Hà Nội", 5m, 30_000_000m, 15, ct);
        var custMinhPhat = await CreateCustomerAsync(db, "KH-0002", "Đại lý Minh Phát", "0904 778 812", gDealer.Id, "Số 18 QL5, Gia Lâm, Hà Nội", 0m, 50_000_000m, 15, ct);
        var custHoangLong = await CreateCustomerAsync(db, "KH-0003", "NPP Sỉ Hoàng Long", "0918 660 339", gBulk.Id, "KCN Bắc Thăng Long, Đông Anh, Hà Nội", 3m, 120_000_000m, 30, ct);
        var custAnhHai = await CreateCustomerAsync(db, "KH-0004", "Anh Hải - Thợ sửa xe", "0977 120 908", gMechanic.Id, "Ngõ 88 Trương Định, Hà Nội", 0m, 10_000_000m, 7, ct);
        var custDucAnh = await CreateCustomerAsync(db, "KH-0005", "Gara Ô tô - Xe máy Đức Anh", "0988 321 445", gMechanic.Id, "212 Nguyễn Xiển, Thanh Xuân, Hà Nội", 2m, 25_000_000m, 15, ct);
        var custSonTay = await CreateCustomerAsync(db, "KH-0006", "Đại lý Phụ tùng Sơn Tây", "0913 556 778", gDealer.Id, "85 Chùa Thông, TX Sơn Tây, Hà Nội", 0m, 60_000_000m, 15, ct);
        var custHungThinh = await CreateCustomerAsync(db, "KH-0007", "Tổng kho Sỉ Hưng Thịnh", "0906 998 223", gBulk.Id, "KCN Từ Sơn, Bắc Ninh", 2.5m, 150_000_000m, 30, ct);

        // 5. Suppliers
        var supMienBac = await CreateSupplierAsync(db, "NCC-001", "NPP Dầu Nhớt Miền Bắc", "024 3868 9911", "KCN Sài Đồng B, Long Biên, Hà Nội", "Techcombank - 19033445566011 - CTY DAU NHOT MIEN BAC", 15, ct);
        var supAChau = await CreateSupplierAsync(db, "NCC-002", "Công ty Phụ tùng Á Châu", "0903 221 778", "Chợ Trời, Phố Huế, Hai Bà Trưng, Hà Nội", "ACB - 8899112233 - CONG TY PHU TUNG A CHAU", 10, ct);
        var supVietNhat = await CreateSupplierAsync(db, "NCC-003", "NPP Bugi & Lọc Gió Việt Nhật", "0912 889 004", "112 Tam Trinh, Hoàng Mai, Hà Nội", "VietinBank - 112000998877 - CTY VIET NHAT", 30, ct);
        var supHoangGia = await CreateSupplierAsync(db, "NCC-004", "NPP Nhông Sên Dĩa Hoàng Gia", "0936 774 510", "35 Tân Mai, Hoàng Mai, Hà Nội", "MB Bank - 6688990011 - CTY HOANG GIA", 20, ct);

        // 6. Products (12 SKUs with Multi-UOMs, Group Prices & Tiered Pricing)
        var castrol = await CreateProductAsync(
            db, "DN-CAS-1L", "Dầu nhớt Castrol Power 1 4T 10W-40 (1 Lít)", catOil.Id, "Kệ A1 - Tầng 2", "Chai", 20m, 180m, true,
            [
                new UomSeed("Chai", 1m, true, "893501120001", true, false, 120_000m, 105_000m, 96_000m, 91_000m,
                [
                    (10m, "Mua từ 10 Chai", TierDiscountTypes.FixedPrice, 102_000m, null),
                    (24m, "Mua từ 24 Chai", TierDiscountTypes.FixedPrice, 94_000m, null)
                ]),
                new UomSeed("Hộp (2 Chai)", 2m, false, "893501120002", true, false, 235_000m, 205_000m, 188_000m, 179_000m,
                [
                    (5m, "Từ 5 Hộp", TierDiscountTypes.FixedPrice, 196_000m, null)
                ]),
                new UomSeed("Thùng (24 Chai)", 24m, false, "893501120024", true, true, 2_680_000m, 2_400_000m, 2_220_000m, 2_140_000m,
                [
                    (3m, "Ôm từ 3 Thùng", TierDiscountTypes.FixedPrice, 2_100_000m, null),
                    (5m, "Ôm từ 5 Thùng", TierDiscountTypes.PercentOff, 23m, null)
                ])
            ], gRetail.Id, gMechanic.Id, gDealer.Id, gBulk.Id, ct);

        var locWinner = await CreateProductAsync(
            db, "LN-HON-WIN", "Lọc nhớt chính hãng Honda Winner / CBR150", catParts.Id, "Kệ B1 - Tầng 2", "Cái", 15m, 120m, true,
            [
                new UomSeed("Cái", 1m, true, "893501120101", true, false, 55_000m, 46_000m, 42_000m, 39_000m,
                [
                    (10m, "Từ 10 Cái", TierDiscountTypes.FixedPrice, 43_000m, null)
                ]),
                new UomSeed("Hộp (10 Cái)", 10m, false, "893501120110", true, true, 520_000m, 430_000m, 400_000m, 375_000m, [])
            ], gRetail.Id, gMechanic.Id, gDealer.Id, gBulk.Id, ct);

        var bugiNgk = await CreateProductAsync(
            db, "BG-NGK-IRD", "Bugi NGK Iridium IX CPR8EAIX-9", catParts.Id, "Kệ B2 - Tầng 1", "Cái", 15m, 100m, true,
            [
                new UomSeed("Cái", 1m, true, "893501120201", true, false, 220_000m, 190_000m, 175_000m, 168_000m,
                [
                    (4m, "Từ 4 Cái", TierDiscountTypes.FixedPrice, 182_000m, null)
                ]),
                new UomSeed("Hộp (4 Cái)", 4m, false, "893501120204", true, true, 840_000m, 730_000m, 680_000m, 650_000m, [])
            ], gRetail.Id, gMechanic.Id, gDealer.Id, gBulk.Id, ct);

        var liquiCoolant = await CreateProductAsync(
            db, "NLM-LIQ-1L", "Nước làm mát Liqui Moly Coolant Ready Mix (1L)", catFluids.Id, "Kệ A2 - Tầng 1", "Chai", 12m, 80m, true,
            [
                new UomSeed("Chai", 1m, true, "893501120301", true, false, 185_000m, 160_000m, 148_000m, 140_000m, []),
                new UomSeed("Thùng (12 Chai)", 12m, false, "893501120312", true, true, 2_100_000m, 1_850_000m, 1_720_000m, 1_640_000m, [])
            ], gRetail.Id, gMechanic.Id, gDealer.Id, gBulk.Id, ct);

        var motul7100 = await CreateProductAsync(
            db, "DN-MOT-7100", "Dầu nhớt Motul 7100 10W-50 Full Synthetic (1L)", catOil.Id, "Kệ A1 - Tầng 1", "Chai", 24m, 120m, true,
            [
                new UomSeed("Chai", 1m, true, "893501120401", true, false, 295_000m, 260_000m, 242_000m, 230_000m,
                [
                    (6m, "Từ 6 Chai", TierDiscountTypes.FixedPrice, 250_000m, null)
                ]),
                new UomSeed("Thùng (12 Chai)", 12m, false, "893501120412", true, true, 3_420_000m, 3_020_000m, 2_840_000m, 2_710_000m, [])
            ], gRetail.Id, gMechanic.Id, gDealer.Id, gBulk.Id, ct);

        var skfGrease = await CreateProductAsync(
            db, "MB-SKF-500G", "Mỡ bò chịu nhiệt SKF LGHP 2 (Hộp 500g)", catFluids.Id, "Kệ C1 - Tầng 3", "Hộp", 10m, 60m, true,
            [
                new UomSeed("Hộp", 1m, true, "893501120501", true, true, 210_000m, 185_000m, 170_000m, 162_000m, [])
            ], gRetail.Id, gMechanic.Id, gDealer.Id, gBulk.Id, ct);

        var bremboPad = await CreateProductAsync(
            db, "MP-BRE-YAM", "Má phanh đĩa trước Brembo / Exciter 155", catParts.Id, "Kệ B1 - Tầng 2", "Bộ", 10m, 80m, true,
            [
                new UomSeed("Bộ", 1m, true, "893501120601", true, true, 175_000m, 150_000m, 138_000m, 130_000m,
                [
                    (5m, "Từ 5 Bộ", TierDiscountTypes.FixedPrice, 142_000m, null)
                ])
            ], gRetail.Id, gMechanic.Id, gDealer.Id, gBulk.Id, ct);

        await CreateProductAsync(
            db, "DN-SHL-AX7", "Dầu nhớt Shell Advance AX7 10W-40 (0.8L)", catOil.Id, "Khu D - Hàng thùng", "Chai", 24m, 200m, false,
            [
                new UomSeed("Chai", 1m, true, "893501120701", true, false, 98_000m, 86_000m, 80_000m, 76_000m, []),
                new UomSeed("Thùng (24 Chai)", 24m, false, "893501120724", true, true, 2_220_000m, 1_980_000m, 1_860_000m, 1_780_000m, [])
            ], gRetail.Id, gMechanic.Id, gDealer.Id, gBulk.Id, ct);

        var didChain = await CreateProductAsync(
            db, "NSD-DID-428", "Bộ Nhông Sên Dĩa DID 428HD (14T-42T)", catChain.Id, "Kệ B1 - Tầng 2", "Bộ", 8m, 60m, true,
            [
                new UomSeed("Bộ", 1m, true, "893501120801", true, false, 460_000m, 395_000m, 370_000m, 350_000m, []),
                new UomSeed("Thùng (10 Bộ)", 10m, false, "893501120810", true, true, 4_400_000m, 3_850_000m, 3_600_000m, 3_420_000m, [])
            ], gRetail.Id, gMechanic.Id, gDealer.Id, gBulk.Id, ct);

        var airFilterAb = await CreateProductAsync(
            db, "LG-HON-AB", "Lọc gió zin Honda Air Blade / Vario 125", catParts.Id, "Kệ B2 - Tầng 1", "Cái", 12m, 90m, true,
            [
                new UomSeed("Cái", 1m, true, "893501120901", true, false, 95_000m, 78_000m, 72_000m, 68_000m, []),
                new UomSeed("Hộp (10 Cái)", 10m, false, "893501120910", true, true, 900_000m, 750_000m, 690_000m, 650_000m, [])
            ], gRetail.Id, gMechanic.Id, gDealer.Id, gBulk.Id, ct);

        var dot4Brake = await CreateProductAsync(
            db, "DP-MOT-DOT4", "Dầu phanh Motul DOT 4 (500ml)", catFluids.Id, "Kệ A2 - Tầng 1", "Chai", 10m, 72m, true,
            [
                new UomSeed("Chai", 1m, true, "893501121001", true, false, 145_000m, 125_000m, 115_000m, 108_000m, []),
                new UomSeed("Thùng (12 Chai)", 12m, false, "893501121012", true, true, 1_650_000m, 1_440_000m, 1_320_000m, 1_240_000m, [])
            ], gRetail.Id, gMechanic.Id, gDealer.Id, gBulk.Id, ct);

        var chainLube = await CreateProductAsync(
            db, "XS-LIQ-400", "Chai xịt dưỡng sên Liqui Moly Chain Lube (400ml)", catFluids.Id, "Kệ C1 - Tầng 3", "Chai", 10m, 80m, true,
            [
                new UomSeed("Chai", 1m, true, "893501121101", true, false, 260_000m, 225_000m, 210_000m, 198_000m, []),
                new UomSeed("Thùng (12 Chai)", 12m, false, "893501121112", true, true, 2_980_000m, 2_600_000m, 2_420_000m, 2_300_000m, [])
            ], gRetail.Id, gMechanic.Id, gDealer.Id, gBulk.Id, ct);

        // Custom prices per customer (matching Huong_Dan_Su_Dung_Va_Test.md)
        db.CustomerCustomPrices.AddRange(
            new CustomerCustomPrice { CustomerId = custTuanPhat.Id, ProductId = castrol.Product.Id, UomId = castrol.Uom("Chai").Id, CustomPrice = 92_000m },
            new CustomerCustomPrice { CustomerId = custTuanPhat.Id, ProductId = locWinner.Product.Id, UomId = locWinner.Uom("Cái").Id, CustomPrice = 41_000m },
            new CustomerCustomPrice { CustomerId = custTuanPhat.Id, ProductId = bugiNgk.Product.Id, UomId = bugiNgk.Uom("Cái").Id, CustomPrice = 180_000m },
            new CustomerCustomPrice { CustomerId = custMinhPhat.Id, ProductId = castrol.Product.Id, UomId = castrol.Uom("Thùng (24 Chai)").Id, CustomPrice = 2_150_000m });
        await db.SaveChangesAsync(ct);

        // =========================================================================
        // 7. REALISTIC HISTORICAL TRANSACTIONS ACROSS [today - 40d .. today]
        // =========================================================================

        // --- PO #1 (-40d): Nhập dầu nhớt đầu tháng trước từ Miền Bắc (đã thanh toán hết) ---
        await RecordCompletedPurchaseAsync(db, supMienBac, today.AddDays(-40), today.AddDays(-25),
            "Nhập lô đầu kỳ Castrol + Motul 7100",
            [
                new PoLineSeed(castrol, castrol.Uom("Thùng (24 Chai)"), 8m, 2_016_000m),
                new PoLineSeed(motul7100, motul7100.Uom("Thùng (12 Chai)"), 12m, 2_340_000m)
            ],
            orderDiscountAmount: 0m,
            carrierCost: (350_000m, cash),
            supplierCost: 0m,
            payments: [(bank, 44_208_000m)],
            ct);

        // --- PO #2 (-15d): Nhập phụ tùng từ Á Châu (Còn nợ 13.860.000đ, QUÁ HẠN 5 ngày!) ---
        await RecordCompletedPurchaseAsync(db, supAChau, today.AddDays(-15), today.AddDays(-5),
            "Nhập lọc nhớt, má phanh & bộ NSD",
            [
                new PoLineSeed(locWinner, locWinner.Uom("Hộp (10 Cái)"), 4m, 340_000m),
                new PoLineSeed(bremboPad, bremboPad.Uom("Bộ"), 50m, 110_000m),
                new PoLineSeed(didChain, didChain.Uom("Thùng (10 Bộ)"), 5m, 3_360_000m)
            ],
            orderDiscountAmount: 0m,
            carrierCost: null,
            supplierCost: 200_000m,
            payments: [(bank, 10_000_000m)],
            ct);

        // --- PO #3 (-25d): Nhập Bugi & Lọc gió từ Việt Nhật (Trả đủ) ---
        await RecordCompletedPurchaseAsync(db, supVietNhat, today.AddDays(-25), today.AddDays(5),
            "Nhập Bugi NGK Iridium & Lọc gió Air Blade",
            [
                new PoLineSeed(bugiNgk, bugiNgk.Uom("Hộp (4 Cái)"), 20m, 568_000m),
                new PoLineSeed(airFilterAb, airFilterAb.Uom("Hộp (10 Cái)"), 6m, 580_000m)
            ],
            orderDiscountAmount: 440_000m,
            carrierCost: (200_000m, cash),
            supplierCost: 0m,
            payments: [(bank, 14_400_000m)],
            ct);

        // --- PO #4 (-12d): Nhập Dung dịch & Mỡ bò từ Hoàng Gia (Còn nợ trong hạn) ---
        await RecordCompletedPurchaseAsync(db, supHoangGia, today.AddDays(-12), today.AddDays(8),
            "Nhập nước làm mát Liqui Moly, mỡ bò SKF, dầu phanh & xịt sên",
            [
                new PoLineSeed(liquiCoolant, liquiCoolant.Uom("Thùng (12 Chai)"), 4m, 1_416_000m),
                new PoLineSeed(skfGrease, skfGrease.Uom("Hộp"), 12m, 135_000m),
                new PoLineSeed(dot4Brake, dot4Brake.Uom("Thùng (12 Chai)"), 5m, 1_140_000m),
                new PoLineSeed(chainLube, chainLube.Uom("Thùng (12 Chai)"), 3m, 2_040_000m)
            ],
            orderDiscountAmount: 0m,
            carrierCost: (250_000m, cash),
            supplierCost: 0m,
            payments: [(bank, 12_280_000m)],
            ct);

        // --- PO #5 (-14d): Nhập bổ sung Castrol + Motul từ Miền Bắc (SẮP ĐẾN HẠN sau 1 ngày!) ---
        var poMienBacOpen = await RecordCompletedPurchaseAsync(db, supMienBac, today.AddDays(-14), today.AddDays(1),
            "Nhập bổ sung Castrol 1L & Motul 7100 đợt 2",
            [
                new PoLineSeed(castrol, castrol.Uom("Thùng (24 Chai)"), 5m, 2_040_000m),
                new PoLineSeed(motul7100, motul7100.Uom("Thùng (12 Chai)"), 15m, 2_352_000m)
            ],
            orderDiscountAmount: 500_000m,
            carrierCost: (450_000m, cash),
            supplierCost: 0m,
            payments: [(bank, 20_000_000m)],
            ct);

        // --- Purchase Return (-3d): Trả 1 Thùng Motul 7100 lỗi bao bì cho NPP Dầu Nhớt Miền Bắc ---
        await RecordCompletedPurchaseReturnAsync(
            db, supMienBac, poMienBacOpen, today.AddDays(-3),
            motul7100, motul7100.Uom("Thùng (12 Chai)"), 1m, 2_340_000m,
            "Trả lại 1 thùng Motul bị móp tem nắp", ct);

        // --- PO #6 (DRAFT, today): Nháp nhập hàng đang lên dở ---
        await CreateDraftPurchaseOrderAsync(db, supHoangGia, today,
            [(didChain, didChain.Uom("Thùng (10 Bộ)"), 2m, 3_350_000m)],
            "Phiếu nháp nhập bổ sung NSD DID cuối tuần", ct);

        // --- Historical Completed Sales Orders across -38d .. today ---
        // Quarter (month - 1) sales
        await RecordCompletedSaleAsync(db, custHungThinh, gBulk.Id, today.AddDays(-36), today.AddDays(-6),
            "Đơn sỉ tháng trước - Tổng kho Hưng Thịnh",
            [
                new SoLineSeed(castrol, castrol.Uom("Thùng (24 Chai)"), 4m, 2_140_000m, PriceRuleTypes.GroupFixed),
                new SoLineSeed(motul7100, motul7100.Uom("Thùng (12 Chai)"), 3m, 2_710_000m, PriceRuleTypes.GroupFixed)
            ],
            payments: [(bank, 16_690_000m)], isCreditOverride: false, overrideNote: null, ct);

        await RecordCompletedSaleAsync(db, custRetail, gRetail.Id, today.AddDays(-32), null,
            "Bán lẻ tháng trước",
            [
                new SoLineSeed(castrol, castrol.Uom("Chai"), 6m, 120_000m, PriceRuleTypes.RetailBase),
                new SoLineSeed(bugiNgk, bugiNgk.Uom("Cái"), 4m, 182_000m, PriceRuleTypes.TieredQty),
                new SoLineSeed(didChain, didChain.Uom("Bộ"), 3m, 460_000m, PriceRuleTypes.RetailBase)
            ],
            payments: [(cash, 2_828_000m)], isCreditOverride: false, overrideNote: null, ct);

        // Month sales (-20d .. -8d)
        var soHoangLongReturnTarget = await RecordCompletedSaleAsync(db, custHoangLong, gBulk.Id, today.AddDays(-18), today.AddDays(12),
            "Đơn sỉ lớn NPP Hoàng Long (có đơn giá tốt)",
            [
                new SoLineSeed(motul7100, motul7100.Uom("Thùng (12 Chai)"), 4m, 2_710_000m, PriceRuleTypes.GroupFixed),
                new SoLineSeed(dot4Brake, dot4Brake.Uom("Thùng (12 Chai)"), 2m, 1_200_000m, PriceRuleTypes.ManualOverride)
            ],
            payments: [(bank, 10_000_000m)], isCreditOverride: false, overrideNote: null, ct);

        await RecordCompletedSaleAsync(db, custMinhPhat, gDealer.Id, today.AddDays(-22), today.AddDays(-7),
            "Đơn Đại lý Minh Phát (quá hạn 7 ngày, đã duyệt ngoại lệ)",
            [
                new SoLineSeed(castrol, castrol.Uom("Thùng (24 Chai)"), 5m, 2_150_000m, PriceRuleTypes.CustomerCustom),
                new SoLineSeed(didChain, didChain.Uom("Thùng (10 Bộ)"), 2m, 3_600_000m, PriceRuleTypes.GroupFixed)
            ],
            payments: [(bank, 5_450_000m)],
            isCreditOverride: true,
            overrideNote: "Chủ shop đồng ý cho lấy tiếp — đại lý hẹn tất toán thứ 6", ct);

        await RecordCompletedSaleAsync(db, custMinhPhat, gDealer.Id, today.AddDays(-11), today.AddDays(4),
            "Đơn Đại lý Minh Phát đợt 2 (sắp chạm hạn mức 50tr)",
            [
                new SoLineSeed(didChain, didChain.Uom("Thùng (10 Bộ)"), 2m, 3_600_000m, PriceRuleTypes.GroupFixed),
                new SoLineSeed(chainLube, chainLube.Uom("Thùng (12 Chai)"), 2m, 2_420_000m, PriceRuleTypes.GroupFixed),
                new SoLineSeed(motul7100, motul7100.Uom("Thùng (12 Chai)"), 3m, 2_840_000m, PriceRuleTypes.GroupFixed),
                new SoLineSeed(liquiCoolant, liquiCoolant.Uom("Thùng (12 Chai)"), 1m, 1_720_000m, PriceRuleTypes.GroupFixed)
            ],
            payments: [],
            isCreditOverride: false,
            overrideNote: null, ct);

        await RecordCompletedSaleAsync(db, custAnhHai, gMechanic.Id, today.AddDays(-10), today.AddDays(-3),
            "Đơn nợ quá hạn 3 ngày - Anh Hải",
            [
                new SoLineSeed(bremboPad, bremboPad.Uom("Bộ"), 10m, 142_000m, PriceRuleTypes.TieredQty),
                new SoLineSeed(airFilterAb, airFilterAb.Uom("Hộp (10 Cái)"), 2m, 750_000m, PriceRuleTypes.GroupFixed)
            ],
            payments: [(cash, 120_000m)], isCreditOverride: false, overrideNote: null, ct);

        await RecordCompletedSaleAsync(db, custSonTay, gDealer.Id, today.AddDays(-9), today.AddDays(6),
            "Đơn Đại lý Sơn Tây",
            [
                new SoLineSeed(bugiNgk, bugiNgk.Uom("Hộp (4 Cái)"), 6m, 680_000m, PriceRuleTypes.GroupFixed),
                new SoLineSeed(dot4Brake, dot4Brake.Uom("Chai"), 6m, 115_000m, PriceRuleTypes.GroupFixed)
            ],
            payments: [(bank, 4_770_000m)], isCreditOverride: false, overrideNote: null, ct);

        // Last 7 days (-6d .. -1d) sales so 7d chart is dense and realistic
        var soTuanPhatOld = await RecordCompletedSaleAsync(db, custTuanPhat, gMechanic.Id, today.AddDays(-6), today.AddDays(9),
            "Gara Tuấn Phát lấy dầu Motul & Castrol",
            [
                new SoLineSeed(motul7100, motul7100.Uom("Thùng (12 Chai)"), 2m, 3_020_000m, PriceRuleTypes.GroupFixed),
                new SoLineSeed(castrol, castrol.Uom("Chai"), 10m, 92_000m, PriceRuleTypes.CustomerCustom)
            ],
            payments: [(bank, 960_000m)], isCreditOverride: false, overrideNote: null, ct);

        await RecordCompletedSaleAsync(db, custRetail, gRetail.Id, today.AddDays(-5), null,
            "Khách lẻ thay nhớt & bảo dưỡng tại tiệm",
            [
                new SoLineSeed(motul7100, motul7100.Uom("Chai"), 3m, 295_000m, PriceRuleTypes.RetailBase),
                new SoLineSeed(skfGrease, skfGrease.Uom("Hộp"), 3m, 210_000m, PriceRuleTypes.RetailBase),
                new SoLineSeed(chainLube, chainLube.Uom("Chai"), 2m, 260_000m, PriceRuleTypes.RetailBase)
            ],
            payments: [(cash, 1_100_000m), (momo, 935_000m)], isCreditOverride: false, overrideNote: null, ct);

        await RecordCompletedSaleAsync(db, custDucAnh, gMechanic.Id, today.AddDays(-4), today.AddDays(11),
            "Gara Đức Anh lấy lọc gió & má phanh",
            [
                new SoLineSeed(locWinner, locWinner.Uom("Hộp (10 Cái)"), 2m, 430_000m, PriceRuleTypes.GroupFixed),
                new SoLineSeed(bremboPad, bremboPad.Uom("Bộ"), 8m, 142_000m, PriceRuleTypes.TieredQty),
                new SoLineSeed(airFilterAb, airFilterAb.Uom("Hộp (10 Cái)"), 1m, 750_000m, PriceRuleTypes.GroupFixed)
            ],
            payments: [(bank, 2_746_000m)], isCreditOverride: false, overrideNote: null, ct);

        await RecordCompletedSaleAsync(db, custTuanPhat, gMechanic.Id, today.AddDays(-3), today.AddDays(12),
            "Gara Tuấn Phát lấy bổ sung bugi & má phanh",
            [
                new SoLineSeed(bugiNgk, bugiNgk.Uom("Cái"), 8m, 180_000m, PriceRuleTypes.CustomerCustom),
                new SoLineSeed(bremboPad, bremboPad.Uom("Bộ"), 6m, 142_000m, PriceRuleTypes.TieredQty)
            ],
            payments: [], isCreditOverride: false, overrideNote: null, ct);

        await RecordCompletedSaleAsync(db, custRetail, gRetail.Id, today.AddDays(-2), null,
            "Khách lẻ mua mang về",
            [
                new SoLineSeed(didChain, didChain.Uom("Bộ"), 4m, 460_000m, PriceRuleTypes.RetailBase),
                new SoLineSeed(chainLube, chainLube.Uom("Chai"), 4m, 260_000m, PriceRuleTypes.RetailBase)
            ],
            payments: [(cash, 1_880_000m), (bank, 1_000_000m)], isCreditOverride: false, overrideNote: null, ct);

        await RecordCompletedSaleAsync(db, custHungThinh, gBulk.Id, today.AddDays(-1), today.AddDays(29),
            "Tổng kho Hưng Thịnh nhập thêm cuối tuần",
            [
                new SoLineSeed(motul7100, motul7100.Uom("Thùng (12 Chai)"), 2m, 2_710_000m, PriceRuleTypes.GroupFixed),
                new SoLineSeed(airFilterAb, airFilterAb.Uom("Hộp (10 Cái)"), 1m, 650_000m, PriceRuleTypes.GroupFixed)
            ],
            payments: [(bank, 3_070_000m)], isCreditOverride: false, overrideNote: null, ct);

        // Today sales (both Retail + Wholesale so Today KPIs & margin show cleanly!)
        await RecordCompletedSaleAsync(db, custRetail, gRetail.Id, today, null,
            "Đơn lẻ tại quầy buổi sáng",
            [
                new SoLineSeed(castrol, castrol.Uom("Chai"), 4m, 120_000m, PriceRuleTypes.RetailBase),
                new SoLineSeed(bugiNgk, bugiNgk.Uom("Cái"), 2m, 220_000m, PriceRuleTypes.RetailBase),
                new SoLineSeed(locWinner, locWinner.Uom("Cái"), 2m, 55_000m, PriceRuleTypes.RetailBase)
            ],
            payments: [(cash, 530_000m), (bank, 500_000m)], isCreditOverride: false, overrideNote: null, ct);

        await RecordCompletedSaleAsync(db, custSonTay, gDealer.Id, today, today.AddDays(15),
            "Đại lý Sơn Tây giao nhanh trong ngày",
            [
                new SoLineSeed(motul7100, motul7100.Uom("Thùng (12 Chai)"), 1m, 2_840_000m, PriceRuleTypes.GroupFixed),
                new SoLineSeed(dot4Brake, dot4Brake.Uom("Thùng (12 Chai)"), 1m, 1_320_000m, PriceRuleTypes.GroupFixed)
            ],
            payments: [(bank, 2_160_000m)], isCreditOverride: false, overrideNote: null, ct);

        // --- Sales Returns ---
        // 1. NPP Hoàng Long trả 2 Thùng dầu phanh -> CUSTOMER_CREDIT = 2.400.000đ (exact mockup step 5.4!)
        await RecordCompletedSalesReturnAsync(
            db, soHoangLongReturnTarget, today.AddDays(-6),
            [new SalesReturnSeed(dot4Brake.Product.Id, 2m, 1_200_000m)],
            SalesReturnRefundModes.CustomerCredit, null,
            "Khách trả lại hàng chưa giao công trình — giữ tiền cấn trừ đơn mới", ct);

        // 2. Gara Tuấn Phát trả 2 Chai Castrol cấn trừ vào nợ đơn cũ (OFFSET_AR)
        await RecordCompletedSalesReturnAsync(
            db, soTuanPhatOld, today.AddDays(-2),
            [new SalesReturnSeed(castrol.Product.Id, 2m, 92_000m)],
            SalesReturnRefundModes.OffsetAr, null,
            "Gara đổi trả 2 chai Castrol dư", ct);

        // --- StockTake #1 (BALANCED, -2d): Vỡ 2 chai Castrol trên Kệ A1 - Tầng 2 ---
        await RecordBalancedStockTakeAsync(
            db, "Kệ A1 - Tầng 2", today.AddDays(-2),
            castrol, -2m, "Vỡ 2 chai Castrol khi sắp xếp kệ", ct);

        // --- CONFIRMED Orders (Giữ hàng & Đặt cọc — matching exact available quantities in Mockup!) ---
        // Confirm #1: Gara Tuấn Phát giữ 10 Cái Lọc nhớt Winner (leaving 8 Cái available!) + 1 Thùng (12 Chai) Motul 7100, cọc 1.500.000đ BIDV
        await RecordConfirmedOrderAsync(
            db, custTuanPhat, gMechanic.Id, today, today.AddDays(15),
            [
                new SoLineSeed(locWinner, locWinner.Uom("Cái"), 10m, 41_000m, PriceRuleTypes.CustomerCustom),
                new SoLineSeed(motul7100, motul7100.Uom("Thùng (12 Chai)"), 1m, 3_020_000m, PriceRuleTypes.GroupFixed)
            ],
            deposit: (bank, 1_500_000m),
            "Giữ hàng Gara Tuấn Phát hẹn chiều mai qua lấy", ct);

        // Confirm #2: Đại lý Sơn Tây giữ hết toàn bộ Nước làm mát Liqui Moly còn trong kho (để available = 0 -> test cảnh báo Hết khả dụng & POS!)
        var liquiAvail = await db.Products.Where(p => p.Id == liquiCoolant.Product.Id).Select(p => p.OnHandQty - p.ReservedQty).FirstAsync(ct);
        if (liquiAvail > 0m)
        {
            await RecordConfirmedOrderAsync(
                db, custSonTay, gDealer.Id, today, today.AddDays(15),
                [new SoLineSeed(liquiCoolant, liquiCoolant.Uom("Chai"), liquiAvail, 148_000m, PriceRuleTypes.GroupFixed)],
                deposit: (cash, 500_000m),
                "Giữ toàn bộ nước làm mát còn lại cho Đại lý Sơn Tây", ct);
        }

        // --- DRAFT Sales Order (for "Sửa tại POS" in Huong_Dan_Su_Dung_Va_Test.md) ---
        await CreateDraftSalesOrderAsync(
            db, custHoangLong, gBulk.Id, today,
            [new SoLineSeed(motul7100, motul7100.Uom("Thùng (12 Chai)"), 6m, 2_710_000m, PriceRuleTypes.GroupFixed)],
            orderDiscountAmount: 260_000m,
            creditUsedAmount: 2_400_000m,
            note: "Đơn nháp sỉ Hoàng Long dự kiến dùng cấn trừ 2.4tr", ct);

        // --- StockTake #2 (DRAFT): Kiểm nhanh Kệ B1 - Tầng 2 ---
        await CreateDraftStockTakeAsync(db, "Kệ B1 - Tầng 2", today, locWinner, ct);

        // --- Debt Collection History (A/R FIFO) ---
        await RecordCustomerDebtCollectionAsync(db, custTuanPhat, today.AddDays(-1), cash, 1_500_000m,
            soTuanPhatOld, 1_500_000m, "Thu bớt công nợ tiền mặt Gara Tuấn Phát", ct);

        // --- Manual Cashbook Entries (P&L expenses, personal withdrawal non-P&L, internal transfer, reversed expense) ---
        await RecordManualCashTxAsync(db, cash, CashTxTypes.Expense, 180_000m, today, expShip.Id, true, SegmentScopes.Retail, "Trả shipper giao hàng nội thành hôm nay", ct);
        await RecordManualCashTxAsync(db, cash, CashTxTypes.Expense, 420_000m, today.AddDays(-3), expPack.Id, true, SegmentScopes.Wholesale, "Mua thùng carton & băng keo đóng hàng sỉ", ct);
        await RecordManualCashTxAsync(db, bank, CashTxTypes.Expense, 6_500_000m, today.AddDays(-5), expRent.Id, true, SegmentScopes.Shared, "Thanh toán tiền thuê mặt bằng & điện nước tháng này", ct);
        await RecordManualCashTxAsync(db, cash, CashTxTypes.Expense, 260_000m, today.AddDays(-6), expCounter.Id, true, SegmentScopes.Retail, "Mua giấy in hóa đơn & dụng cụ quầy", ct);
        await RecordManualCashTxAsync(db, bank, CashTxTypes.Expense, 8_000_000m, today.AddDays(-8), expPersonal.Id, false, SegmentScopes.Shared, "Chủ shop rút tiền cá nhân chi tiêu gia đình", ct);
        await RecordManualCashTxAsync(db, cash, CashTxTypes.Expense, 350_000m, today.AddDays(-20), expShip.Id, true, SegmentScopes.Retail, "Phí ship ngoại thành đầu tháng", ct);
        await RecordManualCashTxAsync(db, bank, CashTxTypes.Expense, 6_500_000m, today.AddDays(-34), expRent.Id, true, SegmentScopes.Shared, "Tiền mặt bằng & điện nước tháng trước", ct);

        // Internal Transfer: Cash -> BIDV 3.000.000đ (-4d)
        await RecordInternalTransferAsync(db, cash, bank, 3_000_000m, today.AddDays(-4), "Nộp tiền mặt quầy vào ngân hàng BIDV", ct);

        // Reversed manual expense example (-2d)
        await RecordReversedManualExpenseAsync(db, cash, 500_000m, today.AddDays(-2), expCounter.Id, true, SegmentScopes.Retail, "Chi nhầm tiền mua kệ — đã đảo ngược", ct);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        if (mediaService is not null)
            await EnsureDemoMediaUploadedAsync(dbFactory, mediaService, ct);

        return true;
    }

    public static async Task EnsureDemoMediaUploadedAsync(
        IDbContextFactory<AppDbContext> dbFactory,
        MediaService mediaService,
        CancellationToken ct = default)
    {
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);

            var store = await db.StoreSettings.FirstOrDefaultAsync(s => s.Id == 1, ct);
            if (store is not null && string.IsNullOrWhiteSpace(store.LogoObjectKey))
            {
                var logoPng = GenerateStoreLogoPng(store.StoreName);
                using var logoStream = new MemoryStream(logoPng);
                store.LogoObjectKey = await mediaService.UploadStoreLogoAsync(logoStream, ct);
                await db.SaveChangesAsync(ct);
            }

            var products = await db.Products
                .Include(p => p.Images)
                .Include(p => p.Uoms)
                .ToListAsync(ct);

            var retailGroupId = await db.CustomerGroups
                .AsNoTracking()
                .Where(g => g.Code == "RETAIL")
                .Select(g => g.Id)
                .FirstOrDefaultAsync(ct);

            var retailPrices = await db.ProductGroupPrices
                .AsNoTracking()
                .Where(gp => gp.CustomerGroupId == retailGroupId)
                .ToDictionaryAsync(gp => (gp.ProductId, gp.UomId), gp => gp.Price, ct);

            foreach (var prod in products)
            {
                if (prod.Images.Count > 0)
                    continue;

                var (bg, accent, tag) = ProductVisualMap.TryGetValue(prod.Sku, out var visual)
                    ? visual
                    : ("#f0fdf4", "#15803d", prod.Sku.Length > 8 ? prod.Sku[..8] : prod.Sku);

                var baseUom = prod.Uoms.FirstOrDefault(u => u.IsBase) ?? prod.Uoms.FirstOrDefault();
                var retailPrice = baseUom is not null && retailPrices.TryGetValue((prod.Id, baseUom.Id), out var rp)
                    ? rp
                    : 0m;

                var pngBytes = GenerateProductCardPng(
                    prod.Sku,
                    prod.Name,
                    prod.StorageLocation ?? "Kho chính",
                    prod.BaseUomName,
                    retailPrice,
                    bg,
                    accent,
                    tag);

                using var ms = new MemoryStream(pngBytes);
                var uploaded = await mediaService.UploadProductImageAsync(prod.Id, ms, ct);
                db.ProductImages.Add(new ProductImage
                {
                    ProductId = prod.Id,
                    ObjectKey = uploaded.ObjectKey,
                    ThumbnailKey = uploaded.ThumbnailKey,
                    IsPrimary = true,
                    SortOrder = 0
                });
                await db.SaveChangesAsync(ct);
            }
        }
        catch
        {
            // Keep DB seeding resilient if MinIO is not reachable in isolated environments
        }
    }

    /// <summary>
    /// Wipes all demo/test transactions, products, partners, wallets, and MinIO images,
    /// restoring the database cleanly to DECISION-09 Go-live defaults (0 stock, 0 debt, 0 cash).
    /// Preserves the VT-01 user account and base catalog groups/templates.
    /// </summary>
    public static async Task ClearDemoAndResetCleanAsync(
        IDbContextFactory<AppDbContext> dbFactory,
        MediaService? mediaService = null,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var objectKeysToRemove = new List<string>();
        var productImages = await db.ProductImages.AsNoTracking().ToListAsync(ct);
        foreach (var img in productImages)
        {
            objectKeysToRemove.Add(img.ObjectKey);
            objectKeysToRemove.Add(img.ThumbnailKey);
        }

        var logoKey = await db.StoreSettings
            .AsNoTracking()
            .Where(s => s.Id == 1)
            .Select(s => s.LogoObjectKey)
            .FirstOrDefaultAsync(ct);
        if (!string.IsNullOrWhiteSpace(logoKey))
            objectKeysToRemove.Add(logoKey);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await db.OrderPayments.ExecuteDeleteAsync(ct);
        await db.DebtPaymentAllocations.ExecuteDeleteAsync(ct);
        await db.DebtPayments.ExecuteDeleteAsync(ct);
        await db.CashTransactions.Where(t => t.PairTxId != null).ExecuteUpdateAsync(s => s.SetProperty(x => x.PairTxId, (long?)null), ct);
        await db.CashTransactions.ExecuteDeleteAsync(ct);
        await db.InventoryLedger.ExecuteDeleteAsync(ct);
        await db.StockTakeItems.ExecuteDeleteAsync(ct);
        await db.StockTakes.ExecuteDeleteAsync(ct);
        await db.SalesReturnItems.ExecuteDeleteAsync(ct);
        await db.SalesReturns.ExecuteDeleteAsync(ct);
        await db.SalesOrderItems.ExecuteDeleteAsync(ct);
        await db.SalesOrders.ExecuteDeleteAsync(ct);
        await db.PurchaseReturnItems.ExecuteDeleteAsync(ct);
        await db.PurchaseReturns.ExecuteDeleteAsync(ct);
        await db.PurchaseOrderCosts.ExecuteDeleteAsync(ct);
        await db.PurchaseOrderItems.ExecuteDeleteAsync(ct);
        await db.PurchaseOrders.ExecuteDeleteAsync(ct);
        await db.CustomerCustomPrices.ExecuteDeleteAsync(ct);
        await db.ProductTieredPrices.ExecuteDeleteAsync(ct);
        await db.ProductGroupPrices.ExecuteDeleteAsync(ct);
        await db.ProductImages.ExecuteDeleteAsync(ct);
        await db.ProductUoms.ExecuteDeleteAsync(ct);
        await db.Products.ExecuteDeleteAsync(ct);
        await db.Customers.Where(c => c.Code != "KH-LE").ExecuteDeleteAsync(ct);
        await db.Customers.Where(c => c.Code == "KH-LE")
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.CurrentDebt, 0m)
                .SetProperty(x => x.CreditBalance, 0m), ct);
        await db.Suppliers.ExecuteDeleteAsync(ct);
        await db.DocumentSequences.ExecuteDeleteAsync(ct);

        await db.FundAccounts
            .Where(f => f.Code != "CASH" && f.Code != "BUSINESS_BANK")
            .ExecuteDeleteAsync(ct);
        await db.FundAccounts
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.OpeningBalance, 0m)
                .SetProperty(x => x.CurrentBalance, 0m), ct);

        await db.StoreSettings.Where(s => s.Id == 1)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.StoreName, "Cửa hàng Kiot-Lite")
                .SetProperty(x => x.Phone, (string?)null)
                .SetProperty(x => x.Address, (string?)null)
                .SetProperty(x => x.LogoObjectKey, (string?)null)
                .SetProperty(x => x.VietQrBankBin, (string?)null)
                .SetProperty(x => x.VietQrAccountNo, (string?)null)
                .SetProperty(x => x.VietQrAccountName, (string?)null), ct);

        await tx.CommitAsync(ct);

        if (mediaService is not null)
        {
            foreach (var key in objectKeysToRemove.Distinct(StringComparer.Ordinal))
                await mediaService.RemoveObjectQuietlyAsync(key, ct);
        }
    }

    public static byte[] GenerateProductCardPng(
        string sku,
        string name,
        string location,
        string baseUom,
        decimal retailPrice,
        string bgHex,
        string accentHex,
        string shortTag)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var fontFamily = EnsureFontRegistered();

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(600, 600);
                page.Margin(0);
                page.PageColor(bgHex);
                page.DefaultTextStyle(x => x.FontFamily(fontFamily).FontColor("#0f172a"));

                page.Content().Padding(32).Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text(sku).FontSize(22).Bold().FontColor(accentHex);
                        row.AutoItem().Background(accentHex).PaddingHorizontal(14).PaddingVertical(6)
                            .Text(shortTag).FontSize(18).Bold().FontColor("#ffffff");
                    });

                    col.Item().PaddingTop(28).AlignCenter().Container()
                        .Width(260).Height(210)
                        .Background("#ffffff")
                        .Border(3).BorderColor(accentHex)
                        .AlignMiddle().AlignCenter()
                        .Column(badge =>
                        {
                            badge.Item().AlignCenter().Text(shortTag).FontSize(40).Bold().FontColor(accentHex);
                            badge.Item().PaddingTop(8).AlignCenter().Text(location).FontSize(18).SemiBold().FontColor("#475569");
                        });

                    col.Item().PaddingTop(28).Text(name).FontSize(25).Bold().FontColor("#0f172a");

                    col.Item().PaddingTop(14).Row(r =>
                    {
                        r.RelativeItem().Text($"ĐVT: {baseUom}").FontSize(20).SemiBold().FontColor("#475569");
                        if (retailPrice > 0m)
                            r.AutoItem().Text(FormatHelpers.Vnd(retailPrice)).FontSize(28).Bold().FontColor(accentHex);
                    });

                    col.Item().PaddingTop(18).AlignCenter().Text("kiot-lite • Phụ tùng & Dầu nhớt chính hãng")
                        .FontSize(14).FontColor("#64748b");
                });
            });
        });

        return doc.GenerateImages(new ImageGenerationSettings
        {
            ImageFormat = ImageFormat.Png,
            RasterDpi = 72
        }).First();
    }

    public static byte[] GenerateStoreLogoPng(string storeName)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var fontFamily = EnsureFontRegistered();

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(300, 300);
                page.Margin(0);
                page.PageColor("#15803d");
                page.DefaultTextStyle(x => x.FontFamily(fontFamily).FontColor("#ffffff"));

                page.Content().Padding(24).AlignMiddle().Column(col =>
                {
                    col.Item().AlignCenter().Container()
                        .Width(130).Height(130)
                        .Background("#ffffff")
                        .AlignMiddle().AlignCenter()
                        .Text("HD").FontSize(58).Bold().FontColor("#15803d");

                    col.Item().PaddingTop(16).AlignCenter().Text("HÙNG DŨNG").FontSize(26).Bold();
                    col.Item().PaddingTop(4).AlignCenter().Text("Phụ tùng & Dầu nhớt").FontSize(15).FontColor("#dcfce7");
                });
            });
        });

        return doc.GenerateImages(new ImageGenerationSettings
        {
            ImageFormat = ImageFormat.Png,
            RasterDpi = 72
        }).First();
    }

    private static string EnsureFontRegistered()
    {
        if (_demoFontFamily is not null)
            return _demoFontFamily;

        lock (FontSync)
        {
            if (_demoFontFamily is not null)
                return _demoFontFamily;

            if (OperatingSystem.IsWindows())
            {
                var winFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                var arialFiles = new[]
                {
                    Path.Combine(winFonts, "arial.ttf"),
                    Path.Combine(winFonts, "arialbd.ttf")
                };
                if (File.Exists(arialFiles[0]))
                {
                    foreach (var f in arialFiles.Where(File.Exists))
                    {
                        using var fs = File.OpenRead(f);
                        FontManager.RegisterFont(fs);
                    }
                    _demoFontFamily = "Arial";
                    return _demoFontFamily;
                }
            }
            else if (OperatingSystem.IsLinux())
            {
                var dejavu = new[]
                {
                    "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                    "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
                };
                if (File.Exists(dejavu[0]))
                {
                    foreach (var f in dejavu.Where(File.Exists))
                    {
                        using var fs = File.OpenRead(f);
                        FontManager.RegisterFont(fs);
                    }
                    _demoFontFamily = "DejaVu Sans";
                    return _demoFontFamily;
                }
            }

            _demoFontFamily = "Lato";
            return _demoFontFamily;
        }
    }

    #region Helper Records & Seed Builders

    private sealed record UomSeed(
        string Name,
        decimal Factor,
        bool IsBase,
        string? Barcode,
        bool AllowSale,
        bool IsDefaultPurchase,
        decimal RetailPrice,
        decimal MechanicPrice,
        decimal DealerPrice,
        decimal BulkPrice,
        IReadOnlyList<(decimal MinQty, string TierName, string Type, decimal Value, long? GroupId)> Tiers);

    private sealed class ProductBundle(Product product, IReadOnlyList<ProductUom> uoms)
    {
        public Product Product { get; } = product;
        public ProductUom Uom(string name) => uoms.First(u => u.UomName == name);
    }

    private sealed record PoLineSeed(ProductBundle Bundle, ProductUom Uom, decimal Qty, decimal VendorCost);
    private sealed record SoLineSeed(ProductBundle Bundle, ProductUom Uom, decimal Qty, decimal UnitPrice, string PriceRuleType);
    private sealed record SalesReturnSeed(long ProductId, decimal Qty, decimal ReturnUnitPrice);

    private static async Task<FundAccount> EnsureFundAccountAsync(
        AppDbContext db, string code, string name, string type, string bankName, string accountNo, decimal opening, CancellationToken ct)
    {
        var existing = await db.FundAccounts.FirstOrDefaultAsync(f => f.Code == code, ct);
        if (existing is not null) return existing;

        var acc = new FundAccount
        {
            Code = code,
            Name = name,
            AccountType = type,
            BankName = bankName,
            AccountNo = accountNo,
            OpeningBalance = opening,
            CurrentBalance = opening,
            IsActive = true
        };
        db.FundAccounts.Add(acc);
        await db.SaveChangesAsync(ct);
        return acc;
    }

    private static async Task<Category> EnsureCategoryAsync(AppDbContext db, string name, CancellationToken ct)
    {
        var existing = await db.Categories.FirstOrDefaultAsync(c => c.Name == name, ct);
        if (existing is not null) return existing;
        var entity = new Category { Name = name, IsActive = true };
        db.Categories.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity;
    }

    private static async Task EnsureLocationAsync(AppDbContext db, string name, string zone, CancellationToken ct)
    {
        if (await db.StorageLocations.AnyAsync(l => l.Name == name, ct)) return;
        db.StorageLocations.Add(new StorageLocation { Name = name, Zone = zone, IsActive = true });
        await db.SaveChangesAsync(ct);
    }

    private static async Task<ExpenseCategory> EnsureExpenseCategoryAsync(
        AppDbContext db, string name, bool pnl, string scope, bool isSystem, CancellationToken ct)
    {
        var existing = await db.ExpenseCategories.FirstOrDefaultAsync(c => c.Name == name, ct);
        if (existing is not null) return existing;
        var entity = new ExpenseCategory { Name = name, DefaultIncludeInPnl = pnl, DefaultSegmentScope = scope, IsSystem = isSystem, IsActive = true };
        db.ExpenseCategories.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity;
    }

    private static async Task EnsurePurchaseCostTypeAsync(AppDbContext db, string name, string paidTo, CancellationToken ct)
    {
        if (await db.PurchaseCostTypes.AnyAsync(c => c.Name == name, ct)) return;
        db.PurchaseCostTypes.Add(new PurchaseCostType { Name = name, DefaultPaidTo = paidTo, IsActive = true });
        await db.SaveChangesAsync(ct);
    }

    private static async Task<Customer> CreateCustomerAsync(
        AppDbContext db, string code, string name, string phone, long groupId, string address,
        decimal fixedDiscountPct, decimal creditLimit, int paymentDays, CancellationToken ct)
    {
        var entity = new Customer
        {
            Code = code,
            Name = name,
            Phone = phone,
            GroupId = groupId,
            Address = address,
            FixedDiscountPct = fixedDiscountPct,
            CreditLimit = creditLimit,
            DefaultPaymentDays = paymentDays,
            CurrentDebt = 0m,
            CreditBalance = 0m,
            IsActive = true
        };
        db.Customers.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity;
    }

    private static async Task<Supplier> CreateSupplierAsync(
        AppDbContext db, string code, string name, string phone, string address, string bankInfo, int defaultDays, CancellationToken ct)
    {
        var entity = new Supplier
        {
            Code = code,
            Name = name,
            Phone = phone,
            Address = address,
            BankInfo = bankInfo,
            DefaultPaymentDays = defaultDays,
            CurrentDebt = 0m,
            IsActive = true
        };
        db.Suppliers.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity;
    }

    private static async Task<ProductBundle> CreateProductAsync(
        AppDbContext db,
        string sku,
        string name,
        long categoryId,
        string location,
        string baseUom,
        decimal minStock,
        decimal maxStock,
        bool isActive,
        IReadOnlyList<UomSeed> uomSeeds,
        long gRetailId,
        long gMechId,
        long gDealerId,
        long gBulkId,
        CancellationToken ct)
    {
        var prod = new Product
        {
            Sku = sku,
            Name = name,
            CategoryId = categoryId,
            StorageLocation = location,
            BaseUomName = baseUom,
            OnHandQty = 0m,
            ReservedQty = 0m,
            AvgCostPrice = 0m,
            MinStock = minStock,
            MaxStock = maxStock,
            IsActive = isActive
        };
        db.Products.Add(prod);
        await db.SaveChangesAsync(ct);

        var createdUoms = new List<ProductUom>(uomSeeds.Count);
        foreach (var s in uomSeeds)
        {
            var uom = new ProductUom
            {
                ProductId = prod.Id,
                UomName = s.Name,
                Factor = s.Factor,
                IsBase = s.IsBase,
                Barcode = s.Barcode,
                AllowSale = s.AllowSale,
                IsDefaultPurchase = s.IsDefaultPurchase
            };
            db.ProductUoms.Add(uom);
            await db.SaveChangesAsync(ct);
            createdUoms.Add(uom);

            db.ProductGroupPrices.AddRange(
                new ProductGroupPrice { ProductId = prod.Id, UomId = uom.Id, CustomerGroupId = gRetailId, Price = s.RetailPrice },
                new ProductGroupPrice { ProductId = prod.Id, UomId = uom.Id, CustomerGroupId = gMechId, Price = s.MechanicPrice },
                new ProductGroupPrice { ProductId = prod.Id, UomId = uom.Id, CustomerGroupId = gDealerId, Price = s.DealerPrice },
                new ProductGroupPrice { ProductId = prod.Id, UomId = uom.Id, CustomerGroupId = gBulkId, Price = s.BulkPrice });

            foreach (var tier in s.Tiers)
            {
                db.ProductTieredPrices.Add(new ProductTieredPrice
                {
                    ProductId = prod.Id,
                    UomId = uom.Id,
                    MinQty = tier.MinQty,
                    TierName = tier.TierName,
                    DiscountType = tier.Type,
                    DiscountValue = tier.Value,
                    TargetGroupId = tier.GroupId
                });
            }
        }

        await db.SaveChangesAsync(ct);
        return new ProductBundle(prod, createdUoms);
    }

    private static async Task<PurchaseOrder> RecordCompletedPurchaseAsync(
        AppDbContext db,
        Supplier supplier,
        DateOnly orderDate,
        DateOnly? dueDate,
        string note,
        IReadOnlyList<PoLineSeed> lines,
        decimal orderDiscountAmount,
        (decimal Amount, FundAccount Wallet)? carrierCost,
        decimal supplierCost,
        IReadOnlyList<(FundAccount Wallet, decimal Amount)> payments,
        CancellationToken ct)
    {
        var ts = VietnamClock.ToUtcDateTimestamp(orderDate);
        var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.PurchaseOrder, orderDate, ct);

        var lineGross = lines.Select(l => MoneyMath.RoundVnd(l.Qty * l.VendorCost)).ToList();
        var subtotal = lineGross.Sum();
        var orderDiscAllocs = orderDiscountAmount > 0m
            ? MoneyMath.AllocateProportional(orderDiscountAmount, lineGross)
            : new decimal[lines.Count];

        var netLines = lineGross.Select((g, i) => g - orderDiscAllocs[i]).ToList();
        var netGoodsTotal = netLines.Sum();
        var totalExtraCost = (carrierCost?.Amount ?? 0m) + supplierCost;
        var costAllocs = totalExtraCost > 0m
            ? MoneyMath.AllocateProportional(totalExtraCost, netLines)
            : new decimal[lines.Count];

        var totalPayable = netGoodsTotal + supplierCost;
        var totalPaid = payments.Sum(p => p.Amount);
        var remainingDebt = totalPayable - totalPaid;

        var po = new PurchaseOrder
        {
            Code = code,
            SupplierId = supplier.Id,
            OrderDate = ts,
            DueDate = dueDate,
            Status = DocumentStatuses.Completed,
            PaymentStatus = remainingDebt == 0m ? PaymentStatuses.Paid : totalPaid > 0m ? PaymentStatuses.Partial : PaymentStatuses.Unpaid,
            AllocationMethod = PurchaseAllocationMethods.ByValue,
            SubtotalAfterItemCk = subtotal,
            OrderDiscountType = DiscountTypes.Amount,
            OrderDiscountValue = orderDiscountAmount,
            OrderDiscountAmount = orderDiscountAmount,
            NetGoodsTotal = netGoodsTotal,
            SupplierCostTotal = supplierCost,
            CarrierCostTotal = carrierCost?.Amount ?? 0m,
            TotalPayable = totalPayable,
            PaidAmount = totalPaid,
            RemainingDebt = remainingDebt,
            Note = note,
            CompletedAt = ts
        };
        db.PurchaseOrders.Add(po);
        await db.SaveChangesAsync(ct);

        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            var baseQty = l.Qty * l.Uom.Factor;
            var netLine = netLines[i];
            var allocCost = costAllocs[i];
            var totalLanded = netLine + allocCost;
            var actualUnitCost = MoneyMath.RoundUnitCost(totalLanded / baseQty);

            db.PurchaseOrderItems.Add(new PurchaseOrderItem
            {
                PurchaseOrderId = po.Id,
                ProductId = l.Bundle.Product.Id,
                UomId = l.Uom.Id,
                UomNameSnapshot = l.Uom.UomName,
                UomFactor = l.Uom.Factor,
                Qty = l.Qty,
                BaseQty = baseQty,
                VendorCost = l.VendorCost,
                ItemDiscountType = DiscountTypes.Amount,
                ItemDiscountValue = 0m,
                ItemDiscountAmount = 0m,
                AllocOrderDiscount = orderDiscAllocs[i],
                NetGoodsAmount = netLine,
                AllocPurchaseCost = allocCost,
                ActualUnitCost = actualUnitCost
            });

            var prod = l.Bundle.Product;
            if (prod.OnHandQty <= 0m)
            {
                prod.AvgCostPrice = actualUnitCost;
            }
            else
            {
                var oldVal = prod.OnHandQty * prod.AvgCostPrice;
                prod.AvgCostPrice = MoneyMath.RoundUnitCost((oldVal + totalLanded) / (prod.OnHandQty + baseQty));
            }
            prod.OnHandQty += baseQty;

            db.InventoryLedger.Add(new InventoryLedger
            {
                ProductId = prod.Id,
                ChangeType = InventoryChangeTypes.PurchaseIn,
                QtyDelta = baseQty,
                BalanceAfter = prod.OnHandQty,
                UnitCost = actualUnitCost,
                RefType = "PURCHASE_ORDER",
                RefId = po.Id,
                RefCode = code,
                CreatedAt = ts
            });
        }

        if (carrierCost.HasValue && carrierCost.Value.Amount > 0m)
        {
            var cc = carrierCost.Value;
            db.PurchaseOrderCosts.Add(new PurchaseOrderCost
            {
                PurchaseOrderId = po.Id,
                CostType = "Cước xe tải / Chành xe",
                Amount = cc.Amount,
                PaidTo = PurchaseCostPaidTo.Carrier,
                FundAccountId = cc.Wallet.Id
            });

            cc.Wallet.CurrentBalance -= cc.Amount;
            var pcCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashExpense, orderDate, ct);
            db.CashTransactions.Add(new CashTransaction
            {
                Code = pcCode,
                FundAccountId = cc.Wallet.Id,
                TxType = CashTxTypes.Expense,
                Amount = cc.Amount,
                BalanceAfter = cc.Wallet.CurrentBalance,
                TxDate = ts,
                IncludeInPnl = false,
                SegmentScope = SegmentScopes.Shared,
                SourceType = CashSourceTypes.AutoPurchase,
                RefType = "PURCHASE_ORDER",
                RefId = po.Id,
                RefCode = code,
                Note = $"Chi cước xe nhập hàng {code}"
            });
        }

        if (supplierCost > 0m)
        {
            db.PurchaseOrderCosts.Add(new PurchaseOrderCost
            {
                PurchaseOrderId = po.Id,
                CostType = "Phí trung chuyển NCC thu hộ",
                Amount = supplierCost,
                PaidTo = PurchaseCostPaidTo.Supplier,
                FundAccountId = null
            });
        }

        supplier.CurrentDebt += remainingDebt;

        foreach (var (wallet, amt) in payments)
        {
            wallet.CurrentBalance -= amt;
            var pcCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashExpense, orderDate, ct);
            var cashTx = new CashTransaction
            {
                Code = pcCode,
                FundAccountId = wallet.Id,
                TxType = CashTxTypes.Expense,
                Amount = amt,
                BalanceAfter = wallet.CurrentBalance,
                TxDate = ts,
                IncludeInPnl = false,
                SegmentScope = SegmentScopes.Shared,
                SourceType = CashSourceTypes.AutoPurchase,
                RefType = "PURCHASE_ORDER",
                RefId = po.Id,
                RefCode = code,
                Note = $"Thanh toán tiền nhập hàng {code} ({supplier.Name})"
            };
            db.CashTransactions.Add(cashTx);
            await db.SaveChangesAsync(ct);

            db.OrderPayments.Add(new OrderPayment
            {
                RefType = "PURCHASE_ORDER",
                RefId = po.Id,
                PaymentPhase = PaymentPhases.Checkout,
                FundAccountId = wallet.Id,
                Amount = amt,
                PaymentDate = ts,
                CashTransactionId = cashTx.Id
            });
        }

        await db.SaveChangesAsync(ct);
        return po;
    }

    private static async Task RecordCompletedPurchaseReturnAsync(
        AppDbContext db,
        Supplier supplier,
        PurchaseOrder sourcePo,
        DateOnly returnDate,
        ProductBundle bundle,
        ProductUom uom,
        decimal qty,
        decimal returnUnitPrice,
        string note,
        CancellationToken ct)
    {
        var ts = VietnamClock.ToUtcDateTimestamp(returnDate);
        var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.PurchaseReturn, returnDate, ct);
        var baseQty = qty * uom.Factor;
        var returnAmount = MoneyMath.RoundVnd(qty * returnUnitPrice);
        var costOut = MoneyMath.RoundVnd(baseQty * bundle.Product.AvgCostPrice);
        var variance = returnAmount - costOut;

        var pr = new PurchaseReturn
        {
            Code = code,
            SupplierId = supplier.Id,
            PurchaseOrderId = sourcePo.Id,
            ReturnDate = ts,
            Status = DocumentStatuses.Completed,
            TotalReturnAmount = returnAmount,
            TotalCostOut = costOut,
            ReturnVariance = variance,
            SettlementMode = PurchaseReturnSettlementModes.OffsetAp,
            ApOffsetAmount = returnAmount,
            CashRefundAmount = 0m,
            Note = note,
            CompletedAt = ts
        };
        db.PurchaseReturns.Add(pr);
        await db.SaveChangesAsync(ct);

        db.PurchaseReturnItems.Add(new PurchaseReturnItem
        {
            PurchaseReturnId = pr.Id,
            ProductId = bundle.Product.Id,
            UomId = uom.Id,
            UomFactor = uom.Factor,
            Qty = qty,
            BaseQty = baseQty,
            ReturnUnitPrice = returnUnitPrice,
            LineTotal = returnAmount,
            AvgCostSnapshot = bundle.Product.AvgCostPrice
        });

        bundle.Product.OnHandQty -= baseQty;
        db.InventoryLedger.Add(new InventoryLedger
        {
            ProductId = bundle.Product.Id,
            ChangeType = InventoryChangeTypes.PurchaseReturnOut,
            QtyDelta = -baseQty,
            BalanceAfter = bundle.Product.OnHandQty,
            UnitCost = bundle.Product.AvgCostPrice,
            RefType = "PURCHASE_RETURN",
            RefId = pr.Id,
            RefCode = code,
            CreatedAt = ts
        });

        var offset = Math.Min(returnAmount, sourcePo.RemainingDebt);
        sourcePo.RemainingDebt -= offset;
        sourcePo.PaymentStatus = sourcePo.RemainingDebt == 0m ? PaymentStatuses.Paid : PaymentStatuses.Partial;
        supplier.CurrentDebt = Math.Max(0m, supplier.CurrentDebt - offset);
        await db.SaveChangesAsync(ct);
    }

    private static async Task CreateDraftPurchaseOrderAsync(
        AppDbContext db,
        Supplier supplier,
        DateOnly orderDate,
        IReadOnlyList<(ProductBundle Bundle, ProductUom Uom, decimal Qty, decimal Cost)> lines,
        string note,
        CancellationToken ct)
    {
        var ts = VietnamClock.ToUtcDateTimestamp(orderDate);
        var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.PurchaseOrder, orderDate, ct);
        var total = lines.Sum(l => MoneyMath.RoundVnd(l.Qty * l.Cost));

        var po = new PurchaseOrder
        {
            Code = code,
            SupplierId = supplier.Id,
            OrderDate = ts,
            DueDate = orderDate.AddDays(supplier.DefaultPaymentDays),
            Status = DocumentStatuses.Draft,
            PaymentStatus = PaymentStatuses.Unpaid,
            SubtotalAfterItemCk = total,
            NetGoodsTotal = total,
            TotalPayable = total,
            RemainingDebt = total,
            Note = note
        };
        db.PurchaseOrders.Add(po);
        await db.SaveChangesAsync(ct);

        foreach (var l in lines)
        {
            var lineNet = MoneyMath.RoundVnd(l.Qty * l.Cost);
            db.PurchaseOrderItems.Add(new PurchaseOrderItem
            {
                PurchaseOrderId = po.Id,
                ProductId = l.Bundle.Product.Id,
                UomId = l.Uom.Id,
                UomNameSnapshot = l.Uom.UomName,
                UomFactor = l.Uom.Factor,
                Qty = l.Qty,
                BaseQty = l.Qty * l.Uom.Factor,
                VendorCost = l.Cost,
                NetGoodsAmount = lineNet,
                ActualUnitCost = MoneyMath.RoundUnitCost(l.Cost / l.Uom.Factor)
            });
        }
        await db.SaveChangesAsync(ct);
    }

    private static async Task<SalesOrder> RecordCompletedSaleAsync(
        AppDbContext db,
        Customer customer,
        long groupId,
        DateOnly orderDate,
        DateOnly? dueDate,
        string note,
        IReadOnlyList<SoLineSeed> lines,
        IReadOnlyList<(FundAccount Wallet, decimal Amount)> payments,
        bool isCreditOverride,
        string? overrideNote,
        CancellationToken ct)
    {
        var ts = VietnamClock.ToUtcDateTimestamp(orderDate);
        var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.SalesOrder, orderDate, ct);
        var total = lines.Sum(l => MoneyMath.RoundVnd(l.Qty * l.UnitPrice));
        var paid = payments.Sum(p => p.Amount);
        var debt = total - paid;

        var so = new SalesOrder
        {
            Code = code,
            CustomerId = customer.Id,
            CustomerGroupIdSnapshot = groupId,
            OrderDate = ts,
            DueDate = debt > 0m ? dueDate : null,
            Status = DocumentStatuses.Completed,
            PaymentStatus = debt == 0m ? PaymentStatuses.Paid : paid > 0m ? PaymentStatuses.Partial : PaymentStatuses.Unpaid,
            SubtotalAmount = total,
            OrderTotal = total,
            PaidAmount = paid,
            RemainingDebt = debt,
            IsCreditOverride = isCreditOverride,
            CreditOverrideNote = overrideNote,
            Note = note,
            CompletedAt = ts
        };
        db.SalesOrders.Add(so);
        await db.SaveChangesAsync(ct);

        foreach (var l in lines)
        {
            var baseQty = l.Qty * l.Uom.Factor;
            var lineTotal = MoneyMath.RoundVnd(l.Qty * l.UnitPrice);
            var prod = l.Bundle.Product;

            db.SalesOrderItems.Add(new SalesOrderItem
            {
                SalesOrderId = so.Id,
                ProductId = prod.Id,
                UomId = l.Uom.Id,
                UomNameSnapshot = l.Uom.UomName,
                UomFactor = l.Uom.Factor,
                Qty = l.Qty,
                BaseQty = baseQty,
                UnitPrice = l.UnitPrice,
                PriceRuleType = l.PriceRuleType,
                LineTotal = lineTotal,
                CostPriceSnapshot = prod.AvgCostPrice
            });

            prod.OnHandQty -= baseQty;
            db.InventoryLedger.Add(new InventoryLedger
            {
                ProductId = prod.Id,
                ChangeType = InventoryChangeTypes.SalesOut,
                QtyDelta = -baseQty,
                BalanceAfter = prod.OnHandQty,
                UnitCost = prod.AvgCostPrice,
                RefType = "SALES_ORDER",
                RefId = so.Id,
                RefCode = code,
                CreatedAt = ts
            });
        }

        customer.CurrentDebt += debt;

        var segScope = customer.Code == "KH-LE" ? SegmentScopes.Retail : SegmentScopes.Wholesale;
        foreach (var (wallet, amt) in payments)
        {
            wallet.CurrentBalance += amt;
            var ptCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashIncome, orderDate, ct);
            var cashTx = new CashTransaction
            {
                Code = ptCode,
                FundAccountId = wallet.Id,
                TxType = CashTxTypes.Income,
                Amount = amt,
                BalanceAfter = wallet.CurrentBalance,
                TxDate = ts,
                IncludeInPnl = false,
                SegmentScope = segScope,
                SourceType = CashSourceTypes.AutoSales,
                RefType = "SALES_ORDER",
                RefId = so.Id,
                RefCode = code,
                Note = $"Thu tiền đơn bán {code} ({customer.Name})"
            };
            db.CashTransactions.Add(cashTx);
            await db.SaveChangesAsync(ct);

            db.OrderPayments.Add(new OrderPayment
            {
                RefType = "SALES_ORDER",
                RefId = so.Id,
                PaymentPhase = PaymentPhases.Checkout,
                FundAccountId = wallet.Id,
                Amount = amt,
                PaymentDate = ts,
                CashTransactionId = cashTx.Id
            });
        }

        await db.SaveChangesAsync(ct);
        return so;
    }

    private static async Task RecordCompletedSalesReturnAsync(
        AppDbContext db,
        SalesOrder origOrder,
        DateOnly returnDate,
        IReadOnlyList<SalesReturnSeed> returnLines,
        string refundMode,
        FundAccount? refundWallet,
        string note,
        CancellationToken ct)
    {
        var ts = VietnamClock.ToUtcDateTimestamp(returnDate);
        var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.SalesReturn, returnDate, ct);

        var origItems = await db.SalesOrderItems
            .Include(i => i.Product)
            .Include(i => i.Uom)
            .Where(i => i.SalesOrderId == origOrder.Id)
            .ToListAsync(ct);

        decimal totalRet = 0m;
        var builtItems = new List<(SalesOrderItem OrigItem, decimal Qty, decimal BaseQty, decimal UnitPrice, decimal LineTotal)>();
        foreach (var rl in returnLines)
        {
            var origItem = origItems.First(i => i.ProductId == rl.ProductId);
            var baseQty = rl.Qty * origItem.UomFactor;
            var lt = MoneyMath.RoundVnd(rl.Qty * rl.ReturnUnitPrice);
            totalRet += lt;
            builtItems.Add((origItem, rl.Qty, baseQty, rl.ReturnUnitPrice, lt));
        }

        var cust = await db.Customers.FirstAsync(c => c.Id == origOrder.CustomerId, ct);
        decimal arOffset = 0m, creditAdd = 0m, cashRefund = 0m;
        if (refundMode == SalesReturnRefundModes.OffsetAr)
        {
            arOffset = Math.Min(totalRet, origOrder.RemainingDebt);
            origOrder.RemainingDebt -= arOffset;
            origOrder.PaymentStatus = origOrder.RemainingDebt == 0m ? PaymentStatuses.Paid : PaymentStatuses.Partial;
            cust.CurrentDebt = Math.Max(0m, cust.CurrentDebt - arOffset);
        }
        else if (refundMode == SalesReturnRefundModes.CustomerCredit)
        {
            creditAdd = totalRet;
            cust.CreditBalance += creditAdd;
        }
        else
        {
            cashRefund = totalRet;
        }

        var sr = new SalesReturn
        {
            Code = code,
            SalesOrderId = origOrder.Id,
            CustomerId = cust.Id,
            ReturnDate = ts,
            Status = DocumentStatuses.Completed,
            TotalReturnAmount = totalRet,
            RefundMode = refundMode,
            ArOffsetAmount = arOffset,
            CreditAddedAmount = creditAdd,
            CashRefundAmount = cashRefund,
            Note = note,
            CompletedAt = ts
        };
        db.SalesReturns.Add(sr);
        await db.SaveChangesAsync(ct);

        foreach (var (origItem, qty, baseQty, up, lt) in builtItems)
        {
            var prod = origItem.Product;
            if (prod.OnHandQty <= 0m)
            {
                prod.AvgCostPrice = origItem.CostPriceSnapshot;
            }
            else
            {
                var oldVal = prod.OnHandQty * prod.AvgCostPrice;
                var retVal = baseQty * origItem.CostPriceSnapshot;
                prod.AvgCostPrice = MoneyMath.RoundUnitCost((oldVal + retVal) / (prod.OnHandQty + baseQty));
            }
            prod.OnHandQty += baseQty;

            db.SalesReturnItems.Add(new SalesReturnItem
            {
                SalesReturnId = sr.Id,
                SalesOrderItemId = origItem.Id,
                ProductId = prod.Id,
                UomId = origItem.UomId,
                UomFactor = origItem.UomFactor,
                Qty = qty,
                BaseQty = baseQty,
                ReturnUnitPrice = up,
                LineTotal = lt,
                OrigCostSnapshot = origItem.CostPriceSnapshot
            });

            db.InventoryLedger.Add(new InventoryLedger
            {
                ProductId = prod.Id,
                ChangeType = InventoryChangeTypes.ReturnIn,
                QtyDelta = baseQty,
                BalanceAfter = prod.OnHandQty,
                UnitCost = origItem.CostPriceSnapshot,
                RefType = "SALES_RETURN",
                RefId = sr.Id,
                RefCode = code,
                CreatedAt = ts
            });
        }

        if (cashRefund > 0m && refundWallet is not null)
        {
            refundWallet.CurrentBalance -= cashRefund;
            var pcCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashExpense, returnDate, ct);
            var cashTx = new CashTransaction
            {
                Code = pcCode,
                FundAccountId = refundWallet.Id,
                TxType = CashTxTypes.Expense,
                Amount = cashRefund,
                BalanceAfter = refundWallet.CurrentBalance,
                TxDate = ts,
                IncludeInPnl = false,
                SegmentScope = cust.Code == "KH-LE" ? SegmentScopes.Retail : SegmentScopes.Wholesale,
                SourceType = CashSourceTypes.AutoReturn,
                RefType = "SALES_RETURN",
                RefId = sr.Id,
                RefCode = code,
                Note = $"Hoàn tiền khách trả hàng {code}"
            };
            db.CashTransactions.Add(cashTx);
            await db.SaveChangesAsync(ct);

            db.OrderPayments.Add(new OrderPayment
            {
                RefType = "SALES_RETURN",
                RefId = sr.Id,
                PaymentPhase = PaymentPhases.Refund,
                FundAccountId = refundWallet.Id,
                Amount = cashRefund,
                PaymentDate = ts,
                CashTransactionId = cashTx.Id
            });
        }

        await db.SaveChangesAsync(ct);
    }

    private static async Task RecordConfirmedOrderAsync(
        AppDbContext db,
        Customer customer,
        long groupId,
        DateOnly orderDate,
        DateOnly dueDate,
        IReadOnlyList<SoLineSeed> lines,
        (FundAccount Wallet, decimal Amount)? deposit,
        string note,
        CancellationToken ct)
    {
        var ts = VietnamClock.ToUtcDateTimestamp(orderDate);
        var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.SalesOrder, orderDate, ct);
        var total = lines.Sum(l => MoneyMath.RoundVnd(l.Qty * l.UnitPrice));
        var paid = deposit?.Amount ?? 0m;
        var debt = total - paid;

        var so = new SalesOrder
        {
            Code = code,
            CustomerId = customer.Id,
            CustomerGroupIdSnapshot = groupId,
            OrderDate = ts,
            DueDate = dueDate,
            Status = DocumentStatuses.Confirmed,
            PaymentStatus = paid == 0m ? PaymentStatuses.Unpaid : debt == 0m ? PaymentStatuses.Paid : PaymentStatuses.Partial,
            SubtotalAmount = total,
            OrderTotal = total,
            PaidAmount = paid,
            RemainingDebt = debt,
            Note = note,
            ConfirmedAt = ts
        };
        db.SalesOrders.Add(so);
        await db.SaveChangesAsync(ct);

        foreach (var l in lines)
        {
            var baseQty = l.Qty * l.Uom.Factor;
            var prod = l.Bundle.Product;
            prod.ReservedQty += baseQty;

            db.SalesOrderItems.Add(new SalesOrderItem
            {
                SalesOrderId = so.Id,
                ProductId = prod.Id,
                UomId = l.Uom.Id,
                UomNameSnapshot = l.Uom.UomName,
                UomFactor = l.Uom.Factor,
                Qty = l.Qty,
                BaseQty = baseQty,
                UnitPrice = l.UnitPrice,
                PriceRuleType = l.PriceRuleType,
                LineTotal = MoneyMath.RoundVnd(l.Qty * l.UnitPrice),
                CostPriceSnapshot = prod.AvgCostPrice
            });
        }

        if (deposit.HasValue && deposit.Value.Amount > 0m)
        {
            var dep = deposit.Value;
            dep.Wallet.CurrentBalance += dep.Amount;
            var ptCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashIncome, orderDate, ct);
            var cashTx = new CashTransaction
            {
                Code = ptCode,
                FundAccountId = dep.Wallet.Id,
                TxType = CashTxTypes.Income,
                Amount = dep.Amount,
                BalanceAfter = dep.Wallet.CurrentBalance,
                TxDate = ts,
                IncludeInPnl = false,
                SegmentScope = SegmentScopes.Wholesale,
                SourceType = CashSourceTypes.AutoSales,
                RefType = "SALES_ORDER",
                RefId = so.Id,
                RefCode = code,
                Note = $"Thu cọc giữ hàng {code} ({customer.Name})"
            };
            db.CashTransactions.Add(cashTx);
            await db.SaveChangesAsync(ct);

            db.OrderPayments.Add(new OrderPayment
            {
                RefType = "SALES_ORDER",
                RefId = so.Id,
                PaymentPhase = PaymentPhases.Deposit,
                FundAccountId = dep.Wallet.Id,
                Amount = dep.Amount,
                PaymentDate = ts,
                CashTransactionId = cashTx.Id
            });
        }

        await db.SaveChangesAsync(ct);
    }

    private static async Task CreateDraftSalesOrderAsync(
        AppDbContext db,
        Customer customer,
        long groupId,
        DateOnly orderDate,
        IReadOnlyList<SoLineSeed> lines,
        decimal orderDiscountAmount,
        decimal creditUsedAmount,
        string note,
        CancellationToken ct)
    {
        var ts = VietnamClock.ToUtcDateTimestamp(orderDate);
        var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.SalesOrder, orderDate, ct);
        var sub = lines.Sum(l => MoneyMath.RoundVnd(l.Qty * l.UnitPrice));
        var total = Math.Max(0m, sub - orderDiscountAmount);
        var creditUsed = Math.Min(creditUsedAmount, total);

        var so = new SalesOrder
        {
            Code = code,
            CustomerId = customer.Id,
            CustomerGroupIdSnapshot = groupId,
            OrderDate = ts,
            Status = DocumentStatuses.Draft,
            PaymentStatus = PaymentStatuses.Unpaid,
            SubtotalAmount = sub,
            OrderDiscountType = DiscountTypes.Amount,
            OrderDiscountValue = orderDiscountAmount,
            OrderDiscountAmount = orderDiscountAmount,
            CreditUsedAmount = creditUsed,
            OrderTotal = total,
            PaidAmount = 0m,
            RemainingDebt = Math.Max(0m, total - creditUsed),
            Note = note
        };
        db.SalesOrders.Add(so);
        await db.SaveChangesAsync(ct);

        foreach (var l in lines)
        {
            db.SalesOrderItems.Add(new SalesOrderItem
            {
                SalesOrderId = so.Id,
                ProductId = l.Bundle.Product.Id,
                UomId = l.Uom.Id,
                UomNameSnapshot = l.Uom.UomName,
                UomFactor = l.Uom.Factor,
                Qty = l.Qty,
                BaseQty = l.Qty * l.Uom.Factor,
                UnitPrice = l.UnitPrice,
                PriceRuleType = l.PriceRuleType,
                LineTotal = MoneyMath.RoundVnd(l.Qty * l.UnitPrice),
                CostPriceSnapshot = l.Bundle.Product.AvgCostPrice
            });
        }
        await db.SaveChangesAsync(ct);
    }

    private static async Task RecordBalancedStockTakeAsync(
        AppDbContext db,
        string location,
        DateOnly takeDate,
        ProductBundle bundle,
        decimal diffQty,
        string reason,
        CancellationToken ct)
    {
        var ts = VietnamClock.ToUtcDateTimestamp(takeDate);
        var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.StockTake, takeDate, ct);
        var prod = bundle.Product;
        var sysOnHand = prod.OnHandQty;
        var actualQty = sysOnHand + diffQty;
        var diffVal = MoneyMath.RoundVnd(diffQty * prod.AvgCostPrice);
        var baseUom = bundle.Uom(prod.BaseUomName);

        var st = new StockTake
        {
            Code = code,
            ScopeType = "LOCATION",
            ScopeLocation = location,
            TakeDate = ts,
            Status = DocumentStatuses.Balanced,
            TotalDiffQty = diffQty,
            TotalDiffValue = diffVal,
            Note = reason,
            BalancedAt = ts
        };
        db.StockTakes.Add(st);
        await db.SaveChangesAsync(ct);

        db.StockTakeItems.Add(new StockTakeItem
        {
            StockTakeId = st.Id,
            ProductId = prod.Id,
            CountedUomId = baseUom.Id,
            CountedQty = actualQty,
            SystemOnHandQty = sysOnHand,
            ActualBaseQty = actualQty,
            DiffBaseQty = diffQty,
            AvgCostSnapshot = prod.AvgCostPrice,
            DiffValue = diffVal,
            ReasonNote = reason
        });

        prod.OnHandQty = actualQty;
        db.InventoryLedger.Add(new InventoryLedger
        {
            ProductId = prod.Id,
            ChangeType = diffQty >= 0m ? InventoryChangeTypes.AdjustIn : InventoryChangeTypes.AdjustOut,
            QtyDelta = diffQty,
            BalanceAfter = prod.OnHandQty,
            UnitCost = prod.AvgCostPrice,
            RefType = "STOCK_TAKE",
            RefId = st.Id,
            RefCode = code,
            CreatedAt = ts
        });

        await db.SaveChangesAsync(ct);
    }

    private static async Task CreateDraftStockTakeAsync(
        AppDbContext db,
        string location,
        DateOnly takeDate,
        ProductBundle bundle,
        CancellationToken ct)
    {
        var ts = VietnamClock.ToUtcDateTimestamp(takeDate);
        var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.StockTake, takeDate, ct);
        var prod = bundle.Product;
        var baseUom = bundle.Uom(prod.BaseUomName);

        var st = new StockTake
        {
            Code = code,
            ScopeType = "LOCATION",
            ScopeLocation = location,
            TakeDate = ts,
            Status = DocumentStatuses.Draft,
            Note = "Kiểm tra nhanh phụ tùng kệ B1"
        };
        db.StockTakes.Add(st);
        await db.SaveChangesAsync(ct);

        db.StockTakeItems.Add(new StockTakeItem
        {
            StockTakeId = st.Id,
            ProductId = prod.Id,
            CountedUomId = baseUom.Id,
            CountedQty = prod.OnHandQty,
            SystemOnHandQty = prod.OnHandQty,
            ActualBaseQty = prod.OnHandQty,
            DiffBaseQty = 0m,
            AvgCostSnapshot = prod.AvgCostPrice,
            DiffValue = 0m
        });
        await db.SaveChangesAsync(ct);
    }

    private static async Task RecordCustomerDebtCollectionAsync(
        AppDbContext db,
        Customer customer,
        DateOnly payDate,
        FundAccount wallet,
        decimal amount,
        SalesOrder targetOrder,
        decimal maxCheck,
        string note,
        CancellationToken ct)
    {
        if (maxCheck <= 0m || customer.CurrentDebt <= 0m || targetOrder.CustomerId != customer.Id || targetOrder.RemainingDebt <= 0m)
            return;

        var collect = Math.Min(amount, targetOrder.RemainingDebt);
        var ts = VietnamClock.ToUtcDateTimestamp(payDate);
        var cnCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.DebtPayment, payDate, ct);

        var dp = new DebtPayment
        {
            Code = cnCode,
            PartyType = "CUSTOMER",
            PartyId = customer.Id,
            Mode = "FIFO",
            TotalAmount = collect,
            PaymentDate = ts,
            Note = note
        };
        db.DebtPayments.Add(dp);
        await db.SaveChangesAsync(ct);

        targetOrder.PaidAmount += collect;
        targetOrder.RemainingDebt -= collect;
        targetOrder.PaymentStatus = targetOrder.RemainingDebt == 0m ? PaymentStatuses.Paid : PaymentStatuses.Partial;
        customer.CurrentDebt = Math.Max(0m, customer.CurrentDebt - collect);

        db.DebtPaymentAllocations.Add(new DebtPaymentAllocation
        {
            DebtPaymentId = dp.Id,
            TargetType = "SALES_ORDER",
            TargetId = targetOrder.Id,
            AllocatedAmount = collect
        });

        wallet.CurrentBalance += collect;
        var ptCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashIncome, payDate, ct);
        var cashTx = new CashTransaction
        {
            Code = ptCode,
            FundAccountId = wallet.Id,
            TxType = CashTxTypes.Income,
            Amount = collect,
            BalanceAfter = wallet.CurrentBalance,
            TxDate = ts,
            IncludeInPnl = false,
            SegmentScope = SegmentScopes.Wholesale,
            SourceType = CashSourceTypes.AutoDebt,
            RefType = "DEBT_PAYMENT",
            RefId = dp.Id,
            RefCode = cnCode,
            Note = $"{note} — {customer.Name}"
        };
        db.CashTransactions.Add(cashTx);
        await db.SaveChangesAsync(ct);

        db.OrderPayments.Add(new OrderPayment
        {
            RefType = "DEBT_PAYMENT",
            RefId = dp.Id,
            PaymentPhase = PaymentPhases.Checkout,
            FundAccountId = wallet.Id,
            Amount = collect,
            PaymentDate = ts,
            CashTransactionId = cashTx.Id
        });
        await db.SaveChangesAsync(ct);
    }

    private static async Task RecordManualCashTxAsync(
        AppDbContext db,
        FundAccount wallet,
        string txType,
        decimal amount,
        DateOnly date,
        long? expenseCategoryId,
        bool includeInPnl,
        string segmentScope,
        string note,
        CancellationToken ct)
    {
        var ts = VietnamClock.ToUtcDateTimestamp(date);
        var docType = txType == CashTxTypes.Income ? DocTypes.CashIncome : DocTypes.CashExpense;
        var code = await DbTransactionHelpers.NextDocumentCodeAsync(db, docType, date, ct);
        wallet.CurrentBalance += txType == CashTxTypes.Income ? amount : -amount;

        db.CashTransactions.Add(new CashTransaction
        {
            Code = code,
            FundAccountId = wallet.Id,
            TxType = txType,
            Amount = amount,
            BalanceAfter = wallet.CurrentBalance,
            TxDate = ts,
            ExpenseCategoryId = expenseCategoryId,
            IncludeInPnl = includeInPnl,
            SegmentScope = segmentScope,
            SourceType = CashSourceTypes.Manual,
            Note = note
        });
        await db.SaveChangesAsync(ct);
    }

    private static async Task RecordInternalTransferAsync(
        AppDbContext db,
        FundAccount fromWallet,
        FundAccount toWallet,
        decimal amount,
        DateOnly date,
        string note,
        CancellationToken ct)
    {
        var ts = VietnamClock.ToUtcDateTimestamp(date);
        var outCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashTransfer, date, ct);
        var inCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashTransfer, date, ct);

        fromWallet.CurrentBalance -= amount;
        toWallet.CurrentBalance += amount;

        var txOut = new CashTransaction
        {
            Code = outCode,
            FundAccountId = fromWallet.Id,
            TxType = CashTxTypes.TransferOut,
            Amount = amount,
            BalanceAfter = fromWallet.CurrentBalance,
            TxDate = ts,
            IncludeInPnl = false,
            SegmentScope = SegmentScopes.Shared,
            SourceType = CashSourceTypes.AutoTransfer,
            RefType = "CASH_TRANSFER",
            RefCode = inCode,
            Note = note
        };
        var txIn = new CashTransaction
        {
            Code = inCode,
            FundAccountId = toWallet.Id,
            TxType = CashTxTypes.TransferIn,
            Amount = amount,
            BalanceAfter = toWallet.CurrentBalance,
            TxDate = ts,
            IncludeInPnl = false,
            SegmentScope = SegmentScopes.Shared,
            SourceType = CashSourceTypes.AutoTransfer,
            RefType = "CASH_TRANSFER",
            RefCode = outCode,
            Note = note
        };
        db.CashTransactions.AddRange(txOut, txIn);
        await db.SaveChangesAsync(ct);

        txOut.PairTxId = txIn.Id;
        txOut.RefId = txIn.Id;
        txIn.PairTxId = txOut.Id;
        txIn.RefId = txOut.Id;
        await db.SaveChangesAsync(ct);
    }

    private static async Task RecordReversedManualExpenseAsync(
        AppDbContext db,
        FundAccount wallet,
        decimal amount,
        DateOnly date,
        long expenseCategoryId,
        bool includeInPnl,
        string segmentScope,
        string note,
        CancellationToken ct)
    {
        var ts = VietnamClock.ToUtcDateTimestamp(date);
        var pcCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashExpense, date, ct);
        wallet.CurrentBalance -= amount;
        var orig = new CashTransaction
        {
            Code = pcCode,
            FundAccountId = wallet.Id,
            TxType = CashTxTypes.Expense,
            Amount = amount,
            BalanceAfter = wallet.CurrentBalance,
            TxDate = ts,
            ExpenseCategoryId = expenseCategoryId,
            IncludeInPnl = includeInPnl,
            SegmentScope = segmentScope,
            SourceType = CashSourceTypes.Manual,
            IsReversed = true,
            Note = note
        };
        db.CashTransactions.Add(orig);
        await db.SaveChangesAsync(ct);

        var ptCode = await DbTransactionHelpers.NextDocumentCodeAsync(db, DocTypes.CashIncome, date, ct);
        wallet.CurrentBalance += amount;
        var rev = new CashTransaction
        {
            Code = ptCode,
            FundAccountId = wallet.Id,
            TxType = CashTxTypes.Income,
            Amount = amount,
            BalanceAfter = wallet.CurrentBalance,
            TxDate = ts,
            ExpenseCategoryId = expenseCategoryId,
            IncludeInPnl = includeInPnl,
            SegmentScope = segmentScope,
            SourceType = CashSourceTypes.Reversal,
            RefType = "CASH_TRANSACTION",
            RefId = orig.Id,
            RefCode = orig.Code,
            PairTxId = orig.Id,
            Note = $"Đảo ngược hoàn tác cho phiếu {orig.Code}"
        };
        db.CashTransactions.Add(rev);
        await db.SaveChangesAsync(ct);

        orig.PairTxId = rev.Id;
        await db.SaveChangesAsync(ct);
    }

    #endregion
}
