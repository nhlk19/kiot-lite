(function (global) {
  "use strict";

  function unaccentVN(str) {
    if (!str) return "";
    return String(str)
      .normalize("NFD")
      .replace(/[\u0300-\u036f]/g, "")
      .replace(/đ/g, "d")
      .replace(/Đ/g, "D")
      .toLowerCase()
      .trim();
  }

  function formatVND(amount, withSuffix) {
    var num = Math.round(Number(amount) || 0);
    var formatted = num.toLocaleString("vi-VN");
    return withSuffix === false ? formatted : formatted + "đ";
  }

  function formatNumber(n) {
    var num = Number(n) || 0;
    return num.toLocaleString("vi-VN", { maximumFractionDigits: 2 });
  }

  function showToast(message, type) {
    var container = document.getElementById("kiot-toast-container");
    if (!container) {
      container = document.createElement("div");
      container.id = "kiot-toast-container";
      container.className = "toast-container";
      document.body.appendChild(container);
    }
    var toast = document.createElement("div");
    var variant = type === "error" ? "toast-error" : type === "warning" ? "toast-warning" : "toast-success";
    var iconName = type === "error" ? "x" : type === "warning" ? "alertTriangle" : "check";
    var iconHtml = (global.KiotIcons && global.KiotIcons.icon) ? global.KiotIcons.icon(iconName, 16) : "";
    toast.className = "toast " + variant;
    toast.innerHTML =
      '<div class="toast-body">' + iconHtml + "<span>" + message + "</span></div>" +
      '<button type="button" class="toast-close" aria-label="Đóng">✕</button>' +
      '<div class="toast-progress"></div>';
    container.appendChild(toast);

    function dismiss() {
      if (toast._dismissed) return;
      toast._dismissed = true;
      toast.style.opacity = "0";
      toast.style.transform = "translateY(-6px) scale(0.96)";
      toast.style.transition = "opacity 0.18s ease, transform 0.18s ease";
      setTimeout(function () {
        if (toast.parentNode) toast.parentNode.removeChild(toast);
      }, 200);
    }
    var closeBtn = toast.querySelector(".toast-close");
    if (closeBtn) closeBtn.addEventListener("click", dismiss);
    setTimeout(dismiss, 3200);
  }

  function openModal(id) {
    var el = document.getElementById(id);
    if (el) el.classList.add("open");
  }

  function closeModal(id) {
    var el = document.getElementById(id);
    if (el) el.classList.remove("open");
  }

  function getQueryParam(key) {
    try {
      return new URLSearchParams(window.location.search).get(key);
    } catch (e) {
      return null;
    }
  }

  var STORAGE_KEY = "kiot_lite_mockup_v2";

  var DEFAULT_ADMIN = {
    id: "ADMIN-1",
    username: "admin",
    displayName: "Chủ cửa hàng",
    phone: "0912 345 678",
    password: "123456",
    roleCode: "VT-01",
    roleLabel: "Quản trị & Chủ shop",
    failedAttempts: 0,
    lockedUntil: null,
    rememberMe: true,
    isLoggedIn: true,
    lastLoginAt: "07/12/2026 08:00"
  };

  var STORE = {
    storeName: "Cửa hàng Phụ tùng & Dầu nhớt Hùng Dũng",
    shortName: "kiot",
    ownerName: "Chủ cửa hàng",
    phone: "0912 345 678",
    address: "128 Đường Giải Phóng, Q. Hai Bà Trưng, Hà Nội",
    defaultPrintSize: "A5",
    apDueSoonDays: 2,
    footerNote: "Cảm ơn Quý khách đã ủng hộ! Hỗ trợ đổi trả trong 7 ngày còn nguyên tem.",
    vietqrBankId: "BNK-1",
    vietqrBankBin: "970418",
    vietqrBankName: "BIDV - NH Đầu tư & PT VN",
    vietqrAccountNo: "21510008899112",
    vietqrAccountName: "NGUYEN HUNG DUNG"
  };

  var CUSTOMER_GROUPS = [
    { id: "RETAIL", code: "RETAIL", name: "Khách lẻ (B2C)", badge: "badge-gray", defaultCreditLimit: 0, defaultPaymentDays: 0, isSystem: true, isActive: true },
    { id: "MECHANIC_GARAGE", code: "MECHANIC_GARAGE", name: "Thợ / Gara dịch vụ", badge: "badge-blue", defaultCreditLimit: 20000000, defaultPaymentDays: 15, isSystem: true, isActive: true },
    { id: "DEALER_L1", code: "DEALER_L1", name: "Đại lý cấp 1", badge: "badge-green", defaultCreditLimit: 50000000, defaultPaymentDays: 15, isSystem: true, isActive: true },
    { id: "WHOLESALE_BULK", code: "WHOLESALE_BULK", name: "Khách sỉ số lượng lớn", badge: "badge-amber", defaultCreditLimit: 100000000, defaultPaymentDays: 30, isSystem: true, isActive: true }
  ];

  var FUND_ACCOUNTS = [
    {
      id: "ACC_CASH",
      code: "CASH",
      name: "Tiền mặt tại quầy",
      type: "CASH",
      bankName: "Két thu ngân",
      accountNo: "Két quầy 01",
      openingBalance: 12000000,
      totalIn: 24850000,
      totalOut: 18400000,
      currentBalance: 18450000,
      isActive: true,
      hasTx: true
    },
    {
      id: "ACC_BUSINESS",
      code: "BUSINESS_BANK",
      name: "Ngân hàng Hộ KD (BIDV)",
      type: "BUSINESS_BANK",
      bankName: "BIDV",
      accountNo: "21510008899112",
      openingBalance: 80000000,
      totalIn: 77110000,
      totalOut: 44000000,
      currentBalance: 113110000,
      isActive: true,
      hasTx: true
    }
  ];

  var CATEGORIES = [
    { id: "CAT-1", name: "Dầu nhớt động cơ", count: 3, isActive: true, hasTx: true },
    { id: "CAT-2", name: "Phụ tùng bảo dưỡng", count: 3, isActive: true, hasTx: true },
    { id: "CAT-3", name: "Dung dịch làm mát & Phụ gia", count: 2, isActive: true, hasTx: true }
  ];

  var LOCATIONS = [
    { id: "LOC-1", name: "Kệ A1 - Tầng 1", zone: "Khu dầu nhớt cao cấp", isActive: true, hasTx: true },
    { id: "LOC-2", name: "Kệ A1 - Tầng 2", zone: "Khu dầu nhớt phổ thông", isActive: true, hasTx: true },
    { id: "LOC-3", name: "Kệ A2 - Tầng 1", zone: "Dung dịch làm mát", isActive: true, hasTx: true },
    { id: "LOC-4", name: "Kệ B1 - Tầng 2", zone: "Phụ tùng lọc & phanh", isActive: true, hasTx: true },
    { id: "LOC-5", name: "Kệ B2 - Tầng 1", zone: "Bugi & đánh lửa", isActive: true, hasTx: true },
    { id: "LOC-6", name: "Kệ C1 - Tầng 3", zone: "Mỡ bò & phụ gia", isActive: true, hasTx: true },
    { id: "LOC-7", name: "Khu D - Hàng thùng", zone: "Kho dự trữ nguyên thùng", isActive: true, hasTx: false }
  ];

  var UOM_TEMPLATES = [
    { id: "UOMT-1", name: "Chai", defaultFactor: 1, isActive: true },
    { id: "UOMT-2", name: "Hộp", defaultFactor: 2, isActive: true },
    { id: "UOMT-3", name: "Thùng", defaultFactor: 24, isActive: true },
    { id: "UOMT-4", name: "Cái", defaultFactor: 1, isActive: true },
    { id: "UOMT-5", name: "Bộ", defaultFactor: 1, isActive: true },
    { id: "UOMT-6", name: "Can", defaultFactor: 4, isActive: true }
  ];

  var EXPENSE_CATEGORIES = [
    { id: "EXP-1", name: "Ship nội thành / Giao hàng", defaultPnl: true, defaultScope: "SHARED", isSystem: false, isActive: true, hasTx: true },
    { id: "EXP-2", name: "Bao bì / Thùng carton đóng gói", defaultPnl: true, defaultScope: "WHOLESALE", isSystem: false, isActive: true, hasTx: false },
    { id: "EXP-3", name: "Thuê mặt bằng & Điện nước", defaultPnl: true, defaultScope: "SHARED", isSystem: false, isActive: true, hasTx: true },
    { id: "EXP-4", name: "Chi phí bán lẻ tại quầy", defaultPnl: true, defaultScope: "RETAIL", isSystem: false, isActive: true, hasTx: false },
    { id: "EXP-5", name: "Rút tiền cá nhân (Chủ shop)", defaultPnl: false, defaultScope: "SHARED", isSystem: true, isActive: true, hasTx: true }
  ];

  var PURCHASE_COST_TYPES = [
    { id: "PCT-1", name: "Cước xe tải / Chành xe", defaultPaidTo: "CARRIER", isActive: true },
    { id: "PCT-2", name: "Phí bốc xếp / Vận chuyển", defaultPaidTo: "CARRIER", isActive: true },
    { id: "PCT-3", name: "Phí trung chuyển NCC thu hộ", defaultPaidTo: "SUPPLIER", isActive: true }
  ];

  var VIETQR_BANKS = [
    { id: "BNK-1", bin: "970418", shortName: "BIDV", name: "BIDV - NH Đầu tư & PT VN", isActive: true },
    { id: "BNK-2", bin: "970436", shortName: "VCB", name: "Vietcombank - Ngoại thương VN", isActive: true },
    { id: "BNK-3", bin: "970407", shortName: "TCB", name: "Techcombank", isActive: true },
    { id: "BNK-4", bin: "970422", shortName: "MB", name: "MB Bank - Quân đội", isActive: true },
    { id: "BNK-5", bin: "970416", shortName: "ACB", name: "ACB - Á Châu", isActive: true },
    { id: "BNK-6", bin: "970415", shortName: "VTB", name: "VietinBank", isActive: true }
  ];

  var PRODUCTS = [
    {
      id: "SP-0001",
      sku: "DN-CAS-1L",
      name: "Dầu nhớt Castrol Power 1 4T 10W-40 (1 Lít)",
      category: "Dầu nhớt động cơ",
      location: "Kệ A1 - Tầng 2",
      baseUom: "Chai",
      onHand: 43,
      reserved: 12,
      minStock: 20,
      maxStock: 180,
      avgCost: 84500,
      isActive: true,
      hasTx: true,
      thumbBg: "#f0fdf4",
      thumbAccent: "#16a34a",
      shortTag: "CAS",
      uoms: [
        {
          id: "UOM-1-1", name: "Chai", factor: 1, isBase: true, barcode: "893501120001", allowSale: true, isDefaultPurchase: false,
          prices: { RETAIL: 120000, MECHANIC_GARAGE: 105000, DEALER_L1: 96000, WHOLESALE_BULK: 91000 },
          tiers: [
            { minQty: 10, tierName: "Mua từ 10 Chai", type: "FIXED_PRICE", value: 102000, targetGroupId: null },
            { minQty: 24, tierName: "Mua từ 24 Chai", type: "FIXED_PRICE", value: 94000, targetGroupId: null }
          ]
        },
        {
          id: "UOM-1-2", name: "Hộp (2 Chai)", factor: 2, isBase: false, barcode: "893501120002", allowSale: true, isDefaultPurchase: false,
          prices: { RETAIL: 235000, MECHANIC_GARAGE: 205000, DEALER_L1: 188000, WHOLESALE_BULK: 179000 },
          tiers: [
            { minQty: 5, tierName: "Từ 5 Hộp", type: "FIXED_PRICE", value: 196000, targetGroupId: null }
          ]
        },
        {
          id: "UOM-1-3", name: "Thùng (24 Chai)", factor: 24, isBase: false, barcode: "893501120024", allowSale: true, isDefaultPurchase: true,
          prices: { RETAIL: 2680000, MECHANIC_GARAGE: 2400000, DEALER_L1: 2220000, WHOLESALE_BULK: 2140000 },
          tiers: [
            { minQty: 3, tierName: "Ôm từ 3 Thùng", type: "FIXED_PRICE", value: 2100000, targetGroupId: null },
            { minQty: 5, tierName: "Ôm từ 5 Thùng", type: "PERCENT_OFF", value: 23, targetGroupId: null }
          ]
        }
      ]
    },
    {
      id: "SP-0002",
      sku: "LN-HON-WIN",
      name: "Lọc nhớt chính hãng Honda Winner / CBR150",
      category: "Phụ tùng bảo dưỡng",
      location: "Kệ B1 - Tầng 2",
      baseUom: "Cái",
      onHand: 18,
      reserved: 10,
      minStock: 15,
      maxStock: 120,
      avgCost: 34000,
      isActive: true,
      hasTx: true,
      thumbBg: "#ecfeff",
      thumbAccent: "#0284c7",
      shortTag: "LOC",
      uoms: [
        {
          id: "UOM-2-1", name: "Cái", factor: 1, isBase: true, barcode: "893501120101", allowSale: true, isDefaultPurchase: false,
          prices: { RETAIL: 55000, MECHANIC_GARAGE: 46000, DEALER_L1: 42000, WHOLESALE_BULK: 39000 },
          tiers: [
            { minQty: 10, tierName: "Từ 10 Cái", type: "FIXED_PRICE", value: 43000, targetGroupId: null }
          ]
        },
        {
          id: "UOM-2-2", name: "Hộp (10 Cái)", factor: 10, isBase: false, barcode: "893501120110", allowSale: true, isDefaultPurchase: true,
          prices: { RETAIL: 520000, MECHANIC_GARAGE: 430000, DEALER_L1: 400000, WHOLESALE_BULK: 375000 },
          tiers: []
        }
      ]
    },
    {
      id: "SP-0003",
      sku: "BG-NGK-IRD",
      name: "Bugi NGK Iridium IX CPR8EAIX-9",
      category: "Phụ tùng bảo dưỡng",
      location: "Kệ B2 - Tầng 1",
      baseUom: "Cái",
      onHand: 64,
      reserved: 8,
      minStock: 15,
      maxStock: 100,
      avgCost: 142000,
      isActive: true,
      hasTx: true,
      thumbBg: "#fefce8",
      thumbAccent: "#ca8a04",
      shortTag: "NGK",
      uoms: [
        {
          id: "UOM-3-1", name: "Cái", factor: 1, isBase: true, barcode: "893501120201", allowSale: true, isDefaultPurchase: false,
          prices: { RETAIL: 220000, MECHANIC_GARAGE: 190000, DEALER_L1: 175000, WHOLESALE_BULK: 168000 },
          tiers: [{ minQty: 4, tierName: "Từ 4 Cái", type: "FIXED_PRICE", value: 182000, targetGroupId: null }]
        },
        {
          id: "UOM-3-2", name: "Hộp (4 Cái)", factor: 4, isBase: false, barcode: "893501120204", allowSale: true, isDefaultPurchase: true,
          prices: { RETAIL: 840000, MECHANIC_GARAGE: 730000, DEALER_L1: 680000, WHOLESALE_BULK: 650000 },
          tiers: []
        }
      ]
    },
    {
      id: "SP-0004",
      sku: "NLM-LIQ-1L",
      name: "Nước làm mát Liqui Moly Coolant Ready Mix (1L)",
      category: "Dung dịch làm mát & Phụ gia",
      location: "Kệ A2 - Tầng 1",
      baseUom: "Chai",
      onHand: 16,
      reserved: 16,
      minStock: 12,
      maxStock: 80,
      avgCost: 118000,
      isActive: true,
      hasTx: true,
      thumbBg: "#fef2f2",
      thumbAccent: "#dc2626",
      shortTag: "LIQ",
      uoms: [
        {
          id: "UOM-4-1", name: "Chai", factor: 1, isBase: true, barcode: "893501120301", allowSale: true, isDefaultPurchase: false,
          prices: { RETAIL: 185000, MECHANIC_GARAGE: 160000, DEALER_L1: 148000, WHOLESALE_BULK: 140000 },
          tiers: []
        },
        {
          id: "UOM-4-2", name: "Thùng (12 Chai)", factor: 12, isBase: false, barcode: "893501120312", allowSale: true, isDefaultPurchase: true,
          prices: { RETAIL: 2100000, MECHANIC_GARAGE: 1850000, DEALER_L1: 1720000, WHOLESALE_BULK: 1640000 },
          tiers: []
        }
      ]
    },
    {
      id: "SP-0005",
      sku: "DN-MOT-7100",
      name: "Dầu nhớt Motul 7100 10W-50 Full Synthetic (1L)",
      category: "Dầu nhớt động cơ",
      location: "Kệ A1 - Tầng 1",
      baseUom: "Chai",
      onHand: 138,
      reserved: 12,
      minStock: 24,
      maxStock: 120,
      avgCost: 196000,
      isActive: true,
      hasTx: true,
      thumbBg: "#eff6ff",
      thumbAccent: "#2563eb",
      shortTag: "MOT",
      uoms: [
        {
          id: "UOM-5-1", name: "Chai", factor: 1, isBase: true, barcode: "893501120401", allowSale: true, isDefaultPurchase: false,
          prices: { RETAIL: 295000, MECHANIC_GARAGE: 260000, DEALER_L1: 242000, WHOLESALE_BULK: 230000 },
          tiers: [{ minQty: 6, tierName: "Từ 6 Chai", type: "FIXED_PRICE", value: 250000, targetGroupId: null }]
        },
        {
          id: "UOM-5-2", name: "Thùng (12 Chai)", factor: 12, isBase: false, barcode: "893501120412", allowSale: true, isDefaultPurchase: true,
          prices: { RETAIL: 3420000, MECHANIC_GARAGE: 3020000, DEALER_L1: 2840000, WHOLESALE_BULK: 2710000 },
          tiers: []
        }
      ]
    },
    {
      id: "SP-0006",
      sku: "MB-SKF-500G",
      name: "Mỡ bò chịu nhiệt SKF LGHP 2 (Hộp 500g)",
      category: "Dung dịch làm mát & Phụ gia",
      location: "Kệ C1 - Tầng 3",
      baseUom: "Hộp",
      onHand: 9,
      reserved: 0,
      minStock: 10,
      maxStock: 60,
      avgCost: 135000,
      isActive: true,
      hasTx: true,
      thumbBg: "#f5f3ff",
      thumbAccent: "#7c3aed",
      shortTag: "SKF",
      uoms: [
        {
          id: "UOM-6-1", name: "Hộp", factor: 1, isBase: true, barcode: "893501120501", allowSale: true, isDefaultPurchase: true,
          prices: { RETAIL: 210000, MECHANIC_GARAGE: 185000, DEALER_L1: 170000, WHOLESALE_BULK: 162000 },
          tiers: []
        }
      ]
    },
    {
      id: "SP-0007",
      sku: "MP-BRE-YAM",
      name: "Má phanh đĩa trước Brembo / Exciter 155",
      category: "Phụ tùng bảo dưỡng",
      location: "Kệ B1 - Tầng 2",
      baseUom: "Bộ",
      onHand: 32,
      reserved: 4,
      minStock: 10,
      maxStock: 80,
      avgCost: 112000,
      isActive: true,
      hasTx: true,
      thumbBg: "#fff7ed",
      thumbAccent: "#ea580c",
      shortTag: "MPH",
      uoms: [
        {
          id: "UOM-7-1", name: "Bộ", factor: 1, isBase: true, barcode: "893501120601", allowSale: true, isDefaultPurchase: true,
          prices: { RETAIL: 175000, MECHANIC_GARAGE: 150000, DEALER_L1: 138000, WHOLESALE_BULK: 130000 },
          tiers: [{ minQty: 5, tierName: "Từ 5 Bộ", type: "FIXED_PRICE", value: 142000, targetGroupId: null }]
        }
      ]
    },
    {
      id: "SP-0008",
      sku: "DN-SHL-AX7",
      name: "Dầu nhớt Shell Advance AX7 10W-40 (0.8L)",
      category: "Dầu nhớt động cơ",
      location: "Khu D - Hàng thùng",
      baseUom: "Chai",
      onHand: 0,
      reserved: 0,
      minStock: 24,
      maxStock: 200,
      avgCost: 68000,
      isActive: false,
      hasTx: false,
      thumbBg: "#f8fafc",
      thumbAccent: "#64748b",
      shortTag: "SHL",
      uoms: [
        {
          id: "UOM-8-1", name: "Chai", factor: 1, isBase: true, barcode: "893501120701", allowSale: true, isDefaultPurchase: false,
          prices: { RETAIL: 98000, MECHANIC_GARAGE: 86000, DEALER_L1: 80000, WHOLESALE_BULK: 76000 },
          tiers: []
        },
        {
          id: "UOM-8-2", name: "Thùng (24 Chai)", factor: 24, isBase: false, barcode: "893501120724", allowSale: true, isDefaultPurchase: true,
          prices: { RETAIL: 2220000, MECHANIC_GARAGE: 1980000, DEALER_L1: 1860000, WHOLESALE_BULK: 1780000 },
          tiers: []
        }
      ]
    }
  ];

  var CUSTOMERS = [
    {
      id: "CUST-00",
      code: "KH-LE",
      name: "Khách lẻ (B2C)",
      phone: "—",
      groupId: "RETAIL",
      address: "Mua trực tiếp tại cửa hàng",
      taxCompany: "",
      taxCode: "",
      taxAddress: "",
      fixedDiscountPct: 0,
      creditLimit: 0,
      defaultPaymentDays: 0,
      currentDebt: 0,
      overdueDebt: 0,
      overdueDays: 0,
      creditBalance: 0,
      customPrices: [],
      isActive: true
    },
    {
      id: "CUST-01",
      code: "KH-0001",
      name: "Gara Tuấn Phát",
      phone: "0983 412 560",
      groupId: "MECHANIC_GARAGE",
      address: "45 Ngọc Hồi, Hoàng Mai, Hà Nội",
      fixedDiscountPct: 5,
      creditLimit: 30000000,
      defaultPaymentDays: 15,
      currentDebt: 14500000,
      overdueDebt: 0,
      overdueDays: 0,
      creditBalance: 0,
      customPrices: [
        { productId: "SP-0001", uomId: "UOM-1-1", price: 92000, label: "Castrol 1L (Chai)" },
        { productId: "SP-0002", uomId: "UOM-2-1", price: 41000, label: "Lọc nhớt Winner (Cái)" }
      ],
      isActive: true
    },
    {
      id: "CUST-02",
      code: "KH-0002",
      name: "Đại lý Minh Phát",
      phone: "0904 778 812",
      groupId: "DEALER_L1",
      address: "Số 18 QL5, Gia Lâm, Hà Nội",
      fixedDiscountPct: 0,
      creditLimit: 50000000,
      defaultPaymentDays: 15,
      currentDebt: 48500000,
      overdueDebt: 12500000,
      overdueDays: 7,
      creditBalance: 0,
      customPrices: [
        { productId: "SP-0001", uomId: "UOM-1-3", price: 2150000, label: "Castrol 1L (Thùng 24)" }
      ],
      isActive: true
    },
    {
      id: "CUST-03",
      code: "KH-0003",
      name: "NPP Sỉ Hoàng Long",
      phone: "0918 660 339",
      groupId: "WHOLESALE_BULK",
      address: "KCN Bắc Thăng Long, Đông Anh, Hà Nội",
      fixedDiscountPct: 3,
      creditLimit: 120000000,
      defaultPaymentDays: 30,
      currentDebt: 32000000,
      overdueDebt: 0,
      overdueDays: 0,
      creditBalance: 2400000,
      customPrices: [],
      isActive: true
    },
    {
      id: "CUST-04",
      code: "KH-0004",
      name: "Anh Hải - Thợ sửa xe",
      phone: "0977 120 908",
      groupId: "MECHANIC_GARAGE",
      address: "Ngõ 88 Trương Định, Hà Nội",
      fixedDiscountPct: 0,
      creditLimit: 10000000,
      defaultPaymentDays: 7,
      currentDebt: 2800000,
      overdueDebt: 2800000,
      overdueDays: 3,
      creditBalance: 0,
      customPrices: [],
      isActive: true
    }
  ];

  var SUPPLIERS = [
    {
      id: "SUP-01",
      code: "NCC-001",
      name: "NPP Dầu Nhớt Miền Bắc",
      phone: "024 3868 9911",
      address: "KCN Sài Đồng B, Long Biên, Hà Nội",
      bankInfo: "Techcombank - 19033445566011 - CTY DAU NHOT MIEN BAC",
      defaultPaymentDays: 15,
      totalPurchased: 186000000,
      currentDebt: 34500000,
      dueSoonCount: 1,
      overdueCount: 0
    },
    {
      id: "SUP-02",
      code: "NCC-002",
      name: "Công ty Phụ tùng Á Châu",
      phone: "0903 221 778",
      address: "Chợ Trời, Phố Huế, Hai Bà Trưng, Hà Nội",
      bankInfo: "ACB - 8899112233 - CONG TY PHU TUNG A CHAU",
      defaultPaymentDays: 10,
      totalPurchased: 94000000,
      currentDebt: 14200000,
      dueSoonCount: 0,
      overdueCount: 1
    },
    {
      id: "SUP-03",
      code: "NCC-003",
      name: "NPP Bugi & Lọc Gió Việt Nhật",
      phone: "0912 889 004",
      address: "112 Tam Trinh, Hoàng Mai, Hà Nội",
      bankInfo: "VietinBank - 112000998877 - CTY VIET NHAT",
      defaultPaymentDays: 30,
      totalPurchased: 68500000,
      currentDebt: 0,
      dueSoonCount: 0,
      overdueCount: 0
    }
  ];

  var SALES_ORDERS = [
    {
      id: "SO-1",
      code: "DH-20261207-004",
      orderDate: "2026-12-07 14:15",
      dueDate: "2026-12-22",
      customerId: "CUST-01",
      customerName: "Gara Tuấn Phát",
      groupId: "MECHANIC_GARAGE",
      status: "CONFIRMED",
      paymentStatus: "PARTIAL",
      subtotal: 4920000,
      orderDiscount: 0,
      creditUsed: 0,
      orderTotal: 4920000,
      paidAmount: 1500000,
      remainingDebt: 3420000,
      cogsTotal: 3828000,
      isCreditOverride: false,
      payments: [{ phase: "DEPOSIT", accountName: "Ngân hàng Hộ KD (BIDV)", amount: 1500000, date: "07/12 14:15" }],
      items: [
        { productId: "SP-0001", name: "Dầu nhớt Castrol Power 1 4T 10W-40", uomName: "Thùng (24 Chai)", factor: 24, qty: 2, unitPrice: 2400000, ruleLabel: "Giá Thợ/Gara", discount: 0, total: 4800000, costSnap: 84500 },
        { productId: "SP-0002", name: "Lọc nhớt chính hãng Honda Winner", uomName: "Cái", factor: 1, qty: 3, unitPrice: 40000, ruleLabel: "Giá riêng", discount: 0, total: 120000, costSnap: 34000 }
      ]
    },
    {
      id: "SO-2",
      code: "DH-20261207-003",
      orderDate: "2026-12-07 11:30",
      dueDate: null,
      customerId: "CUST-00",
      customerName: "Khách lẻ (B2C)",
      groupId: "RETAIL",
      status: "COMPLETED",
      paymentStatus: "PAID",
      subtotal: 760000,
      orderDiscount: 0,
      creditUsed: 0,
      orderTotal: 760000,
      paidAmount: 760000,
      remainingDebt: 0,
      cogsTotal: 511000,
      isCreditOverride: false,
      payments: [
        { phase: "CHECKOUT", accountName: "Tiền mặt tại quầy", amount: 500000, date: "07/12 11:30" },
        { phase: "CHECKOUT", accountName: "Ngân hàng Hộ KD (BIDV)", amount: 260000, date: "07/12 11:30" }
      ],
      items: [
        { productId: "SP-0001", name: "Dầu nhớt Castrol Power 1 4T 10W-40", uomName: "Chai", factor: 1, qty: 2, unitPrice: 120000, ruleLabel: "Niêm yết", discount: 0, total: 240000, costSnap: 84500 },
        { productId: "SP-0003", name: "Bugi NGK Iridium IX CPR8EAIX-9", uomName: "Cái", factor: 1, qty: 2, unitPrice: 220000, ruleLabel: "Niêm yết", discount: 0, total: 440000, costSnap: 142000 },
        { productId: "SP-0002", name: "Lọc nhớt chính hãng Honda Winner", uomName: "Cái", factor: 1, qty: 2, unitPrice: 55000, ruleLabel: "Niêm yết", discount: 30000, total: 80000, costSnap: 34000 }
      ]
    },
    {
      id: "SO-3",
      code: "DH-20261128-019",
      orderDate: "2026-11-28 16:05",
      dueDate: "2026-11-30",
      customerId: "CUST-02",
      customerName: "Đại lý Minh Phát",
      groupId: "DEALER_L1",
      status: "COMPLETED",
      paymentStatus: "PARTIAL",
      subtotal: 21500000,
      orderDiscount: 0,
      creditUsed: 0,
      orderTotal: 21500000,
      paidAmount: 9000000,
      remainingDebt: 12500000,
      isOverdue: true,
      overdueDays: 7,
      cogsTotal: 17120000,
      isCreditOverride: true,
      creditOverrideNote: "Chủ shop đồng ý cho lấy tiếp — đại lý hẹn tất toán thứ 6",
      payments: [{ phase: "CHECKOUT", accountName: "Ngân hàng Hộ KD (BIDV)", amount: 9000000, date: "28/11 16:05" }],
      items: [
        { productId: "SP-0001", name: "Dầu nhớt Castrol Power 1 4T 10W-40", uomName: "Thùng (24 Chai)", factor: 24, qty: 10, unitPrice: 2150000, ruleLabel: "Giá riêng", discount: 0, total: 21500000, costSnap: 84500 }
      ]
    },
    {
      id: "SO-4",
      code: "DH-20261205-011",
      orderDate: "2026-12-05 09:40",
      dueDate: "2026-12-20",
      customerId: "CUST-01",
      customerName: "Gara Tuấn Phát",
      groupId: "MECHANIC_GARAGE",
      status: "COMPLETED",
      paymentStatus: "UNPAID",
      subtotal: 6500000,
      orderDiscount: 0,
      creditUsed: 0,
      orderTotal: 6500000,
      paidAmount: 0,
      remainingDebt: 6500000,
      cogsTotal: 4980000,
      isCreditOverride: false,
      payments: [],
      items: [
        { productId: "SP-0005", name: "Dầu nhớt Motul 7100 10W-50", uomName: "Thùng (12 Chai)", factor: 12, qty: 2, unitPrice: 3020000, ruleLabel: "Giá Thợ/Gara", discount: 0, total: 6040000, costSnap: 196000 },
        { productId: "SP-0001", name: "Dầu nhớt Castrol Power 1 4T 10W-40", uomName: "Chai", factor: 1, qty: 5, unitPrice: 92000, ruleLabel: "Giá riêng", discount: 0, total: 460000, costSnap: 84500 }
      ]
    },
    {
      id: "SO-5",
      code: "DH-20261207-001",
      orderDate: "2026-12-07 08:25",
      dueDate: null,
      customerId: "CUST-03",
      customerName: "NPP Sỉ Hoàng Long",
      groupId: "WHOLESALE_BULK",
      status: "DRAFT",
      paymentStatus: "UNPAID",
      subtotal: 16260000,
      orderDiscount: 260000,
      creditUsed: 2400000,
      orderTotal: 16000000,
      paidAmount: 0,
      remainingDebt: 13600000,
      cogsTotal: 12960000,
      isCreditOverride: false,
      payments: [],
      items: [
        { productId: "SP-0005", name: "Dầu nhớt Motul 7100 10W-50", uomName: "Thùng (12 Chai)", factor: 12, qty: 6, unitPrice: 2710000, ruleLabel: "Giá Sỉ lớn", discount: 0, total: 16260000, costSnap: 196000 }
      ]
    }
  ];

  var PURCHASE_ORDERS = [
    {
      id: "PO-1",
      code: "PN-20261206-002",
      date: "2026-12-06",
      dueDate: "2026-12-09",
      supplierId: "SUP-01",
      supplierName: "NPP Dầu Nhớt Miền Bắc",
      status: "COMPLETED",
      paymentStatus: "PARTIAL",
      allocationMethod: "BY_VALUE",
      netGoodsTotal: 42000000,
      supplierCostTotal: 0,
      carrierCostTotal: 450000,
      totalPayable: 42000000,
      paidAmount: 20000000,
      remainingDebt: 22000000,
      dueBadge: "Sắp đến hạn (2 ngày)",
      itemsCount: 3
    },
    {
      id: "PO-2",
      code: "PN-20261122-008",
      date: "2026-11-22",
      dueDate: "2026-12-02",
      supplierId: "SUP-02",
      supplierName: "Công ty Phụ tùng Á Châu",
      status: "COMPLETED",
      paymentStatus: "PARTIAL",
      allocationMethod: "BY_VALUE",
      netGoodsTotal: 24200000,
      supplierCostTotal: 200000,
      carrierCostTotal: 0,
      totalPayable: 24400000,
      paidAmount: 10200000,
      remainingDebt: 14200000,
      dueBadge: "Quá hạn 5 ngày",
      itemsCount: 2
    },
    {
      id: "PO-3",
      code: "PN-20261201-001",
      date: "2026-12-01",
      dueDate: "2026-12-16",
      supplierId: "SUP-01",
      supplierName: "NPP Dầu Nhớt Miền Bắc",
      status: "COMPLETED",
      paymentStatus: "PARTIAL",
      allocationMethod: "BY_QUANTITY",
      netGoodsTotal: 22500000,
      supplierCostTotal: 0,
      carrierCostTotal: 300000,
      totalPayable: 22500000,
      paidAmount: 10000000,
      remainingDebt: 12500000,
      dueBadge: "Trong hạn",
      itemsCount: 2
    }
  ];

  var STOCK_TAKES = [
    {
      id: "ST-1",
      code: "KK-20261205-001",
      date: "2026-12-05 17:45",
      scopeType: "Theo Vị trí kệ",
      scopeLocation: "Kệ A1 - Tầng 2",
      totalDiffQty: -2,
      totalDiffValue: -169000,
      status: "BALANCED",
      note: "Vỡ 2 chai Castrol khi sắp xếp kệ"
    },
    {
      id: "ST-2",
      code: "KK-20261207-001",
      date: "2026-12-07 15:00",
      scopeType: "Theo Vị trí kệ",
      scopeLocation: "Kệ B1 - Tầng 2",
      totalDiffQty: 0,
      totalDiffValue: 0,
      status: "DRAFT",
      note: "Kiểm tra nhanh hàng phụ tùng cuối tuần"
    }
  ];

  var CASH_TRANSACTIONS = [
    { id: "TX-1", code: "PT-20261207-005", time: "07/12 14:15", accountId: "ACC_BUSINESS", accountName: "Ngân hàng Hộ KD (BIDV)", type: "INCOME", amount: 1500000, balanceAfter: 113110000, includeInPnl: false, segment: "WHOLESALE", source: "Tự động", refCode: "DH-20261207-004", note: "Thu tiền đặt cọc giữ hàng Gara Tuấn Phát" },
    { id: "TX-2", code: "PT-20261207-004", time: "07/12 11:30", accountId: "ACC_CASH", accountName: "Tiền mặt tại quầy", type: "INCOME", amount: 500000, balanceAfter: 18450000, includeInPnl: false, segment: "RETAIL", source: "Tự động", refCode: "DH-20261207-003", note: "Thu tiền mặt đơn lẻ DH-20261207-003" },
    { id: "TX-3", code: "PT-20261207-003", time: "07/12 11:30", accountId: "ACC_BUSINESS", accountName: "Ngân hàng Hộ KD (BIDV)", type: "INCOME", amount: 260000, balanceAfter: 111610000, includeInPnl: false, segment: "RETAIL", source: "Tự động", refCode: "DH-20261207-003", note: "Thu chuyển khoản kết hợp đơn DH-20261207-003" },
    { id: "TX-4", code: "PC-20261207-002", time: "07/12 10:15", accountId: "ACC_CASH", accountName: "Tiền mặt tại quầy", type: "EXPENSE", amount: 180000, balanceAfter: 17950000, includeInPnl: true, segment: "RETAIL", source: "Thủ công", refCode: "—", note: "Trả shipper giao hàng nội thành" },
    { id: "TX-5", code: "PC-20261206-009", time: "06/12 16:40", accountId: "ACC_CASH", accountName: "Tiền mặt tại quầy", type: "EXPENSE", amount: 450000, balanceAfter: 18130000, includeInPnl: false, segment: "SHARED", source: "Tự động", refCode: "PN-20261206-002", note: "Trả tiền xe tải giao lô Castrol (đã cộng Giá vốn)" },
    { id: "TX-6", code: "CK-20261206-001", time: "06/12 17:10", accountId: "ACC_CASH", toAccountId: "ACC_BUSINESS", accountName: "Tiền mặt → BIDV Hộ KD", type: "TRANSFER", amount: 10000000, balanceAfter: 18580000, includeInPnl: false, segment: "SHARED", source: "Thủ công", refCode: "—", note: "Chuyển quỹ nội bộ nộp tiền mặt cuối ngày" },
    { id: "TX-7", code: "PC-20261205-004", time: "05/12 19:00", accountId: "ACC_CASH", accountName: "Tiền mặt tại quầy", type: "EXPENSE", amount: 3000000, balanceAfter: 28580000, includeInPnl: false, segment: "SHARED", source: "Thủ công", refCode: "—", note: "Rút tiền cá nhân chủ shop chi tiêu gia đình" },
    { id: "TX-8", code: "PC-20261201-001", time: "01/12 09:00", accountId: "ACC_BUSINESS", accountName: "Ngân hàng Hộ KD (BIDV)", type: "EXPENSE", amount: 12000000, balanceAfter: 111350000, includeInPnl: true, segment: "SHARED", source: "Thủ công", refCode: "—", note: "Tiền thuê mặt bằng tháng 12 + điện nước" }
  ];

  var ALERTS = {
    stock: [
      { productId: "SP-0006", name: "Mỡ bò chịu nhiệt SKF 500g", location: "Kệ C1 - Tầng 3", badge: "Dưới Min-Stock (9 / 10)", tone: "red" },
      { productId: "SP-0004", name: "Nước làm mát Liqui Moly 1L", location: "Kệ A2 - Tầng 1", badge: "Khả dụng = 0 (Giữ hết 16)", tone: "amber" },
      { productId: "SP-0005", name: "Dầu nhớt Motul 7100 1L", location: "Kệ A1 - Tầng 1", badge: "Hàng tồn thực (138 / 120)", tone: "blue" }
    ],
    arDebt: [
      { customerId: "CUST-02", name: "Đại lý Minh Phát", debt: 48500000, detail: "Quá hạn 7 ngày (12.500.000đ)", tone: "red" },
      { customerId: "CUST-04", name: "Anh Hải - Thợ sửa xe", debt: 2800000, detail: "Quá hạn 3 ngày", tone: "amber" }
    ],
    apDebt: [
      { supplierId: "SUP-02", code: "PN-20261122-008", name: "Công ty Phụ tùng Á Châu", debt: 14200000, detail: "Quá hạn 5 ngày", tone: "red" },
      { supplierId: "SUP-01", code: "PN-20261206-002", name: "NPP Dầu Nhớt Miền Bắc", debt: 22000000, detail: "Đến hạn sau 2 ngày", tone: "amber" }
    ]
  };

  function resolveUnitPrice(customerId, productId, uomId, qty) {
    var customer = CUSTOMERS.find(function (c) { return c.id === customerId; }) || CUSTOMERS[0];
    var product = PRODUCTS.find(function (p) { return p.id === productId; });
    if (!product) return { unitPrice: 0, ruleType: "RETAIL_BASE", ruleLabel: "Niêm yết", candidates: [] };
    var uom = product.uoms.find(function (u) { return u.id === uomId; }) || product.uoms[0];
    var q = Math.max(1, Number(qty) || 1);

    var pRetail = (uom.prices && uom.prices.RETAIL) || 0;
    var candidates = [{ price: pRetail, ruleType: "RETAIL_BASE", ruleLabel: "Niêm yết" }];

    var groupPrice = uom.prices && uom.prices[customer.groupId];
    if (groupPrice && groupPrice > 0 && customer.groupId !== "RETAIL") {
      var groupObj = CUSTOMER_GROUPS.find(function (g) { return g.id === customer.groupId; });
      candidates.push({
        price: groupPrice,
        ruleType: "GROUP_FIXED",
        ruleLabel: groupObj ? groupObj.name.split(" (")[0] : "Giá nhóm"
      });
    }

    if (uom.tiers && uom.tiers.length > 0) {
      uom.tiers.forEach(function (t) {
        if (q >= t.minQty && (!t.targetGroupId || t.targetGroupId === customer.groupId)) {
          var tp = t.type === "PERCENT_OFF"
            ? Math.round(pRetail * (1 - t.value / 100))
            : Math.round(t.value);
          candidates.push({
            price: tp,
            ruleType: "TIERED_QTY",
            ruleLabel: "Bậc thang (" + t.tierName + ")"
          });
        }
      });
    }

    if (customer.customPrices && customer.customPrices.length > 0) {
      var custom = customer.customPrices.find(function (cp) {
        return cp.productId === productId && cp.uomId === uom.id;
      });
      if (custom && custom.price > 0) {
        candidates.push({
          price: custom.price,
          ruleType: "CUSTOMER_CUSTOM",
          ruleLabel: "Giá riêng khách"
        });
      }
    }

    if (customer.fixedDiscountPct > 0) {
      var baseForPct = (groupPrice && groupPrice > 0) ? groupPrice : pRetail;
      var pCustPct = Math.round(baseForPct * (1 - customer.fixedDiscountPct / 100));
      candidates.push({
        price: pCustPct,
        ruleType: "CUSTOMER_PCT",
        ruleLabel: "CK riêng -" + customer.fixedDiscountPct + "%"
      });
    }

    var best = candidates[0];
    for (var i = 1; i < candidates.length; i++) {
      if (candidates[i].price < best.price) {
        best = candidates[i];
      }
    }
    return {
      unitPrice: best.price,
      ruleType: best.ruleType,
      ruleLabel: best.ruleLabel,
      candidates: candidates
    };
  }

  function formatStockBreakdown(product) {
    if (!product || !product.uoms || product.uoms.length <= 1) {
      return formatNumber(product.onHand) + " " + product.baseUom;
    }
    var sorted = product.uoms.slice().sort(function (a, b) { return b.factor - a.factor; });
    var largest = sorted[0];
    if (largest.factor <= 1 || product.onHand < largest.factor) {
      return formatNumber(product.onHand) + " " + product.baseUom;
    }
    var bigQty = Math.floor(product.onHand / largest.factor);
    var rem = product.onHand % largest.factor;
    var shortUom = largest.name.split(" (")[0];
    var breakdown = bigQty + " " + shortUom + (rem > 0 ? " + " + rem + " " + product.baseUom : "");
    return formatNumber(product.onHand) + " " + product.baseUom + " (" + breakdown + ")";
  }

  function clone(obj) {
    return JSON.parse(JSON.stringify(obj));
  }

  function replaceArrayInPlace(target, nextItems) {
    target.length = 0;
    if (Array.isArray(nextItems)) {
      Array.prototype.push.apply(target, nextItems);
    }
  }

  function replaceObjectInPlace(target, nextObj) {
    Object.keys(target).forEach(function (k) { delete target[k]; });
    Object.assign(target, nextObj || {});
  }

  var DEFAULTS_SNAPSHOT = clone({
    adminAccount: DEFAULT_ADMIN,
    store: STORE,
    customerGroups: CUSTOMER_GROUPS,
    fundAccounts: FUND_ACCOUNTS,
    categories: CATEGORIES,
    locations: LOCATIONS,
    uomTemplates: UOM_TEMPLATES,
    expenseCategories: EXPENSE_CATEGORIES,
    purchaseCostTypes: PURCHASE_COST_TYPES,
    vietqrBanks: VIETQR_BANKS,
    products: PRODUCTS,
    customers: CUSTOMERS,
    suppliers: SUPPLIERS,
    salesOrders: SALES_ORDERS,
    purchaseOrders: PURCHASE_ORDERS,
    stockTakes: STOCK_TAKES,
    cashTransactions: CASH_TRANSACTIONS
  });

  function loadPersistedState() {
    try {
      if (!global.localStorage) return null;
      var raw = global.localStorage.getItem(STORAGE_KEY);
      return raw ? JSON.parse(raw) : null;
    } catch (e) {
      return null;
    }
  }

  var saved = loadPersistedState();
  var ADMIN_ACCOUNT = saved && saved.adminAccount ? saved.adminAccount : clone(DEFAULT_ADMIN);
  if (saved) {
    if (saved.store) STORE = saved.store;
    if (Array.isArray(saved.customerGroups)) CUSTOMER_GROUPS = saved.customerGroups;
    if (Array.isArray(saved.fundAccounts)) FUND_ACCOUNTS = saved.fundAccounts;
    if (Array.isArray(saved.categories)) CATEGORIES = saved.categories;
    if (Array.isArray(saved.locations)) LOCATIONS = saved.locations;
    if (Array.isArray(saved.uomTemplates)) UOM_TEMPLATES = saved.uomTemplates;
    if (Array.isArray(saved.expenseCategories)) EXPENSE_CATEGORIES = saved.expenseCategories;
    if (Array.isArray(saved.purchaseCostTypes)) PURCHASE_COST_TYPES = saved.purchaseCostTypes;
    if (Array.isArray(saved.vietqrBanks)) VIETQR_BANKS = saved.vietqrBanks;
    if (Array.isArray(saved.products)) PRODUCTS = saved.products;
    if (Array.isArray(saved.customers)) CUSTOMERS = saved.customers;
    if (Array.isArray(saved.suppliers)) SUPPLIERS = saved.suppliers;
    if (Array.isArray(saved.salesOrders)) SALES_ORDERS = saved.salesOrders;
    if (Array.isArray(saved.purchaseOrders)) PURCHASE_ORDERS = saved.purchaseOrders;
    if (Array.isArray(saved.stockTakes)) STOCK_TAKES = saved.stockTakes;
    if (Array.isArray(saved.cashTransactions)) CASH_TRANSACTIONS = saved.cashTransactions;
  }
  if (typeof STORE.apDueSoonDays !== "number" || isNaN(STORE.apDueSoonDays)) {
    STORE.apDueSoonDays = 2;
  }

  function sanitizeLegacyPersonalAccount() {
    var changed = false;
    for (var i = FUND_ACCOUNTS.length - 1; i >= 0; i--) {
      var fa = FUND_ACCOUNTS[i];
      if (fa && (fa.id === "ACC_PERSONAL" || fa.code === "PERSONAL_BANK" || fa.type === "PERSONAL_BANK")) {
        FUND_ACCOUNTS.splice(i, 1);
        changed = true;
      }
    }
    var bizAcc = FUND_ACCOUNTS.find(function (a) { return a.id === "ACC_BUSINESS"; }) || FUND_ACCOUNTS[0];
    var cashAcc = FUND_ACCOUNTS.find(function (a) { return a.id === "ACC_CASH"; }) || FUND_ACCOUNTS[0];
    CASH_TRANSACTIONS.forEach(function (tx) {
      if (tx.accountId === "ACC_PERSONAL") {
        var targetAcc = (tx.type === "INCOME" && bizAcc) ? bizAcc : cashAcc;
        if (targetAcc) {
          tx.accountId = targetAcc.id;
          tx.accountName = targetAcc.name;
          changed = true;
        }
      }
      if (tx.toAccountId === "ACC_PERSONAL" && bizAcc) {
        tx.toAccountId = bizAcc.id;
        tx.accountName = (tx.accountName || "").replace(/VCB Cá nhân/gi, bizAcc.name);
        changed = true;
      }
    });
    SALES_ORDERS.forEach(function (o) {
      if (Array.isArray(o.payments)) {
        o.payments.forEach(function (p) {
          if (p.accountId === "ACC_PERSONAL" || (p.accountName && p.accountName.indexOf("Ngân hàng cá nhân") !== -1)) {
            if (bizAcc) {
              p.accountId = bizAcc.id;
              p.accountName = bizAcc.name;
              changed = true;
            }
          }
        });
      }
    });
    return changed;
  }

  function stripLegacySyntheticDiffCostType() {
    var removed = false;
    for (var i = PURCHASE_COST_TYPES.length - 1; i >= 0; i--) {
      if (PURCHASE_COST_TYPES[i] && PURCHASE_COST_TYPES[i].id === "PCT-4" && PURCHASE_COST_TYPES[i].name === "Tiền chênh lệch") {
        PURCHASE_COST_TYPES.splice(i, 1);
        removed = true;
      }
    }
    return removed;
  }

  var migratedOnLoad = false;
  if (saved) {
    migratedOnLoad = sanitizeLegacyPersonalAccount() || migratedOnLoad;
    migratedOnLoad = stripLegacySyntheticDiffCostType() || migratedOnLoad;
  }
  if (saved && migratedOnLoad) {
    try {
      if (global.localStorage) {
        saved.fundAccounts = FUND_ACCOUNTS;
        saved.cashTransactions = CASH_TRANSACTIONS;
        saved.salesOrders = SALES_ORDERS;
        saved.purchaseCostTypes = PURCHASE_COST_TYPES;
        global.localStorage.setItem(STORAGE_KEY, JSON.stringify(saved));
      }
    } catch (e) {}
  }

  var CATALOG_MAP = {
    categories: function () { return CATEGORIES; },
    locations: function () { return LOCATIONS; },
    uomTemplates: function () { return UOM_TEMPLATES; },
    expenseCategories: function () { return EXPENSE_CATEGORIES; },
    purchaseCostTypes: function () { return PURCHASE_COST_TYPES; },
    fundAccounts: function () { return FUND_ACCOUNTS; },
    customerGroups: function () { return CUSTOMER_GROUPS; },
    vietqrBanks: function () { return VIETQR_BANKS; }
  };

  function persist() {
    try {
      if (!global.localStorage) return;
      global.localStorage.setItem(STORAGE_KEY, JSON.stringify({
        adminAccount: ADMIN_ACCOUNT,
        store: STORE,
        customerGroups: CUSTOMER_GROUPS,
        fundAccounts: FUND_ACCOUNTS,
        categories: CATEGORIES,
        locations: LOCATIONS,
        uomTemplates: UOM_TEMPLATES,
        expenseCategories: EXPENSE_CATEGORIES,
        purchaseCostTypes: PURCHASE_COST_TYPES,
        vietqrBanks: VIETQR_BANKS,
        products: PRODUCTS,
        customers: CUSTOMERS,
        suppliers: SUPPLIERS,
        salesOrders: SALES_ORDERS,
        purchaseOrders: PURCHASE_ORDERS,
        stockTakes: STOCK_TAKES,
        cashTransactions: CASH_TRANSACTIONS
      }));
    } catch (e) {
      // Ignore storage quota / private mode errors
    }
  }

  function resetToDefault() {
    try {
      if (global.localStorage) global.localStorage.removeItem(STORAGE_KEY);
      if (global.sessionStorage) global.sessionStorage.removeItem("kiot_flash_banner");
    } catch (e) {}
    var fresh = clone(DEFAULTS_SNAPSHOT);
    replaceObjectInPlace(ADMIN_ACCOUNT, fresh.adminAccount);
    replaceObjectInPlace(STORE, fresh.store);
    replaceArrayInPlace(CUSTOMER_GROUPS, fresh.customerGroups);
    replaceArrayInPlace(FUND_ACCOUNTS, fresh.fundAccounts);
    replaceArrayInPlace(CATEGORIES, fresh.categories);
    replaceArrayInPlace(LOCATIONS, fresh.locations);
    replaceArrayInPlace(UOM_TEMPLATES, fresh.uomTemplates);
    replaceArrayInPlace(EXPENSE_CATEGORIES, fresh.expenseCategories);
    replaceArrayInPlace(PURCHASE_COST_TYPES, fresh.purchaseCostTypes);
    replaceArrayInPlace(VIETQR_BANKS, fresh.vietqrBanks);
    replaceArrayInPlace(PRODUCTS, fresh.products);
    replaceArrayInPlace(CUSTOMERS, fresh.customers);
    replaceArrayInPlace(SUPPLIERS, fresh.suppliers);
    replaceArrayInPlace(SALES_ORDERS, fresh.salesOrders);
    replaceArrayInPlace(PURCHASE_ORDERS, fresh.purchaseOrders);
    replaceArrayInPlace(STOCK_TAKES, fresh.stockTakes);
    replaceArrayInPlace(CASH_TRANSACTIONS, fresh.cashTransactions);
  }

  var catalogs = {
    getAll: function (key) {
      var getter = CATALOG_MAP[key];
      return getter ? getter() : [];
    },
    getActive: function (key) {
      return catalogs.getAll(key).filter(function (x) { return x.isActive !== false; });
    },
    upsert: function (key, item) {
      var list = catalogs.getAll(key);
      if (!item || !String(item.name || "").trim()) {
        return { ok: false, reason: "Tên danh mục không được để trống." };
      }
      var trimmedName = String(item.name).trim();
      var duplicate = list.find(function (x) {
        return x.id !== item.id && unaccentVN(x.name) === unaccentVN(trimmedName);
      });
      if (duplicate) {
        return { ok: false, reason: "Tên danh mục \"" + trimmedName + "\" đã tồn tại." };
      }
      if (item.id) {
        var idx = list.findIndex(function (x) { return x.id === item.id; });
        if (idx !== -1) {
          list[idx] = Object.assign({}, list[idx], item, { name: trimmedName });
          persist();
          return { ok: true, item: list[idx] };
        }
      }
      var newItem = Object.assign({
        id: key.slice(0, 3).toUpperCase() + "-" + Date.now(),
        isActive: true,
        isSystem: false,
        hasTx: false
      }, item, { name: trimmedName });
      list.push(newItem);
      persist();
      return { ok: true, item: newItem };
    },
    toggleActive: function (key, id) {
      var list = catalogs.getAll(key);
      var target = list.find(function (x) { return x.id === id; });
      if (!target) return { ok: false, reason: "Không tìm thấy mục cần cập nhật." };
      if (target.isSystem && target.isActive !== false) {
        return { ok: false, reason: "Mục hệ thống cốt lõi không được tắt để bảo toàn nghiệp vụ." };
      }
      target.isActive = target.isActive === false;
      persist();
      return { ok: true, item: target };
    },
    removeIfUnused: function (key, id) {
      var list = catalogs.getAll(key);
      var idx = list.findIndex(function (x) { return x.id === id; });
      if (idx === -1) return { ok: false, reason: "Không tìm thấy mục cần xóa." };
      var target = list[idx];
      if (target.isSystem || target.hasTx) {
        return { ok: false, reason: "Danh mục hệ thống hoặc đã phát sinh giao dịch — chỉ cho phép Ngừng dùng (BR-01)." };
      }
      list.splice(idx, 1);
      persist();
      return { ok: true };
    }
  };

  var auth = {
    isLocked: function () {
      return !!(ADMIN_ACCOUNT.lockedUntil && ADMIN_ACCOUNT.lockedUntil > Date.now());
    },
    getLockRemainingSeconds: function () {
      if (!ADMIN_ACCOUNT.lockedUntil) return 0;
      return Math.max(0, Math.ceil((ADMIN_ACCOUNT.lockedUntil - Date.now()) / 1000));
    },
    login: function (username, password, rememberMe) {
      if (auth.isLocked()) {
        return { ok: false, locked: true, remainingSeconds: auth.getLockRemainingSeconds() };
      }
      var u = String(username || "").trim();
      var p = String(password || "");
      if (u === ADMIN_ACCOUNT.username && p === ADMIN_ACCOUNT.password) {
        ADMIN_ACCOUNT.failedAttempts = 0;
        ADMIN_ACCOUNT.lockedUntil = null;
        ADMIN_ACCOUNT.rememberMe = !!rememberMe;
        ADMIN_ACCOUNT.isLoggedIn = true;
        var now = new Date();
        ADMIN_ACCOUNT.lastLoginAt =
          String(now.getDate()).padStart(2, "0") + "/" +
          String(now.getMonth() + 1).padStart(2, "0") + "/" +
          now.getFullYear() + " " +
          String(now.getHours()).padStart(2, "0") + ":" +
          String(now.getMinutes()).padStart(2, "0");
        persist();
        return { ok: true, admin: ADMIN_ACCOUNT };
      }
      ADMIN_ACCOUNT.failedAttempts = (ADMIN_ACCOUNT.failedAttempts || 0) + 1;
      if (ADMIN_ACCOUNT.failedAttempts >= 5) {
        ADMIN_ACCOUNT.lockedUntil = Date.now() + 15 * 60 * 1000;
        persist();
        return { ok: false, locked: true, remainingSeconds: 15 * 60 };
      }
      persist();
      return { ok: false, locked: false, remainingAttempts: 5 - ADMIN_ACCOUNT.failedAttempts };
    },
    logout: function () {
      ADMIN_ACCOUNT.isLoggedIn = false;
      persist();
    },
    resetLock: function () {
      ADMIN_ACCOUNT.failedAttempts = 0;
      ADMIN_ACCOUNT.lockedUntil = null;
      persist();
    },
    updateProfile: function (payload) {
      var uname = String((payload && payload.username) || "").trim();
      var dname = String((payload && payload.displayName) || "").trim();
      if (!uname || !dname) {
        return { ok: false, reason: "Tên đăng nhập và tên hiển thị không được để trống." };
      }
      ADMIN_ACCOUNT.username = uname;
      ADMIN_ACCOUNT.displayName = dname;
      ADMIN_ACCOUNT.phone = String((payload && payload.phone) || "").trim();
      STORE.ownerName = dname;
      persist();
      return { ok: true, admin: ADMIN_ACCOUNT };
    },
    changePassword: function (oldPw, newPw) {
      if (String(oldPw || "") !== ADMIN_ACCOUNT.password) {
        return { ok: false, reason: "Mật khẩu hiện tại không đúng." };
      }
      if (String(newPw || "").length < 6) {
        return { ok: false, reason: "Mật khẩu mới phải từ 6 ký tự trở lên." };
      }
      ADMIN_ACCOUNT.password = String(newPw);
      persist();
      return { ok: true };
    }
  };

  function confirmDialog(opts) {
    var o = opts || {};
    var onConfirm = typeof o.onConfirm === "function" ? o.onConfirm : function () {};
    if (typeof document === "undefined" || !document.body) {
      onConfirm();
      return;
    }
    var modal = document.getElementById("kiot-confirm-modal");
    var I = (global.KiotIcons && global.KiotIcons.icon) ? global.KiotIcons.icon : function () { return ""; };
    if (!modal) {
      var wrap = document.createElement("div");
      wrap.innerHTML =
        '<div class="modal-backdrop" id="kiot-confirm-modal" style="z-index:210;">' +
        '  <div class="modal" style="max-width:440px;">' +
        '    <div class="modal-header">' +
        '      <h3 class="modal-title" id="kc-title">Xác nhận thao tác</h3>' +
        '      <button type="button" class="btn btn-ghost btn-sm" id="kc-x">' + I("x", 16) + "</button>" +
        "    </div>" +
        '    <div class="modal-body">' +
        '      <p id="kc-msg" style="margin:0;font-size:14px;line-height:1.55;color:#334155;"></p>' +
        "    </div>" +
        '    <div class="modal-footer">' +
        '      <button type="button" class="btn btn-outline" id="kc-cancel">Hủy bỏ</button>' +
        '      <button type="button" class="btn btn-primary" id="kc-ok">Xác nhận</button>' +
        "    </div>" +
        "  </div>" +
        "</div>";
      document.body.appendChild(wrap.firstChild);
      modal = document.getElementById("kiot-confirm-modal");
    }
    document.getElementById("kc-title").textContent = o.title || "Xác nhận thao tác";
    document.getElementById("kc-msg").innerHTML = o.message || "Bạn chắc chắn muốn thực hiện thao tác này?";
    var okBtn = document.getElementById("kc-ok");
    okBtn.textContent = o.confirmText || "Xác nhận";
    okBtn.className = "btn " + (o.confirmTone === "danger" ? "btn-danger" : "btn-primary");

    function close() {
      closeModal("kiot-confirm-modal");
    }
    document.getElementById("kc-x").onclick = close;
    document.getElementById("kc-cancel").onclick = close;
    okBtn.onclick = function () {
      close();
      onConfirm();
    };
    openModal("kiot-confirm-modal");
  }

  function showActionBanner(targetElOrId, opts) {
    if (typeof document === "undefined") return;
    var el = typeof targetElOrId === "string" ? document.getElementById(targetElOrId) : targetElOrId;
    if (!el) return;
    var o = opts || {};
    var I = (global.KiotIcons && global.KiotIcons.icon) ? global.KiotIcons.icon : function () { return ""; };
    var toneClass = o.tone === "amber" ? " tone-amber" : o.tone === "blue" ? " tone-blue" : "";
    var linksHtml = (o.links || []).map(function (lnk) {
      if (lnk.href) {
        return '<a class="btn ' + (lnk.primary ? "btn-primary" : "btn-outline") + ' btn-sm" href="' + lnk.href + '">' + lnk.label + "</a>";
      }
      return '<button type="button" class="btn ' + (lnk.primary ? "btn-primary" : "btn-outline") + ' btn-sm" data-banner-btn="' + (lnk.actionId || "") + '">' + lnk.label + "</button>";
    }).join("");

    el.innerHTML =
      '<div class="action-result-banner' + toneClass + '">' +
      '  <div style="display:flex;align-items:flex-start;gap:10px;flex:1;min-width:220px;">' +
      '    <span style="width:28px;height:28px;border-radius:999px;background:#dcfce7;color:#15803d;display:inline-flex;align-items:center;justify-content:center;flex-shrink:0;">' + I("check", 16) + "</span>" +
      '    <div>' +
      '      <div style="font-weight:700;font-size:14px;color:#0f172a;">' + (o.title || "Đã lưu thành công!") + "</div>" +
      (o.detail ? '<div class="text-xs text-muted" style="margin-top:2px;">' + o.detail + "</div>" : "") +
      "    </div>" +
      "  </div>" +
      '  <div class="action-result-actions">' +
           linksHtml +
      '    <button type="button" class="btn btn-ghost btn-sm" data-banner-close="1" title="Ẩn thông báo">✕</button>' +
      "  </div>" +
      "</div>";
    el.classList.remove("hidden");
    var closeBtn = el.querySelector("[data-banner-close]");
    if (closeBtn) {
      closeBtn.addEventListener("click", function () {
        el.innerHTML = "";
        el.classList.add("hidden");
      });
    }
    (o.links || []).forEach(function (lnk) {
      if (lnk.actionId && typeof lnk.onClick === "function") {
        var b = el.querySelector('[data-banner-btn="' + lnk.actionId + '"]');
        if (b) b.addEventListener("click", lnk.onClick);
      }
    });
  }

  function setFlashBanner(payload) {
    try {
      if (global.sessionStorage) {
        global.sessionStorage.setItem("kiot_flash_banner", JSON.stringify(payload));
      }
    } catch (e) {}
  }

  function consumeFlashBanner() {
    try {
      if (!global.sessionStorage) return null;
      var raw = global.sessionStorage.getItem("kiot_flash_banner");
      if (!raw) return null;
      global.sessionStorage.removeItem("kiot_flash_banner");
      return JSON.parse(raw);
    } catch (e) {
      return null;
    }
  }

  function importStateSnapshot(data) {
    if (!data || typeof data !== "object") return { ok: false, reason: "File sao lưu JSON không hợp lệ." };
    var hasKnown = !!(data.store || data.adminAccount || Array.isArray(data.products) || Array.isArray(data.categories));
    if (!hasKnown) return { ok: false, reason: "Không tìm thấy cấu trúc dữ liệu kiot-lite trong file." };
    if (data.adminAccount) replaceObjectInPlace(ADMIN_ACCOUNT, data.adminAccount);
    if (data.store) replaceObjectInPlace(STORE, data.store);
    if (Array.isArray(data.customerGroups)) replaceArrayInPlace(CUSTOMER_GROUPS, data.customerGroups);
    if (Array.isArray(data.fundAccounts)) replaceArrayInPlace(FUND_ACCOUNTS, data.fundAccounts);
    if (Array.isArray(data.categories)) replaceArrayInPlace(CATEGORIES, data.categories);
    if (Array.isArray(data.locations)) replaceArrayInPlace(LOCATIONS, data.locations);
    if (Array.isArray(data.uomTemplates)) replaceArrayInPlace(UOM_TEMPLATES, data.uomTemplates);
    if (Array.isArray(data.expenseCategories)) replaceArrayInPlace(EXPENSE_CATEGORIES, data.expenseCategories);
    if (Array.isArray(data.purchaseCostTypes)) replaceArrayInPlace(PURCHASE_COST_TYPES, data.purchaseCostTypes);
    if (Array.isArray(data.vietqrBanks)) replaceArrayInPlace(VIETQR_BANKS, data.vietqrBanks);
    if (Array.isArray(data.products)) replaceArrayInPlace(PRODUCTS, data.products);
    if (Array.isArray(data.customers)) replaceArrayInPlace(CUSTOMERS, data.customers);
    if (Array.isArray(data.suppliers)) replaceArrayInPlace(SUPPLIERS, data.suppliers);
    if (Array.isArray(data.salesOrders)) replaceArrayInPlace(SALES_ORDERS, data.salesOrders);
    if (Array.isArray(data.purchaseOrders)) replaceArrayInPlace(PURCHASE_ORDERS, data.purchaseOrders);
    if (Array.isArray(data.stockTakes)) replaceArrayInPlace(STOCK_TAKES, data.stockTakes);
    if (Array.isArray(data.cashTransactions)) replaceArrayInPlace(CASH_TRANSACTIONS, data.cashTransactions);
    sanitizeLegacyPersonalAccount();
    persist();
    return { ok: true };
  }

  function exportStateSnapshot() {
    return clone({
      exportedAt: new Date().toISOString(),
      app: "kiot-lite",
      adminAccount: ADMIN_ACCOUNT,
      store: STORE,
      customerGroups: CUSTOMER_GROUPS,
      fundAccounts: FUND_ACCOUNTS,
      categories: CATEGORIES,
      locations: LOCATIONS,
      uomTemplates: UOM_TEMPLATES,
      expenseCategories: EXPENSE_CATEGORIES,
      purchaseCostTypes: PURCHASE_COST_TYPES,
      vietqrBanks: VIETQR_BANKS,
      products: PRODUCTS,
      customers: CUSTOMERS,
      suppliers: SUPPLIERS,
      salesOrders: SALES_ORDERS,
      purchaseOrders: PURCHASE_ORDERS,
      stockTakes: STOCK_TAKES,
      cashTransactions: CASH_TRANSACTIONS
    });
  }

  function downloadFile(filename, content, mimeType) {
    if (typeof document === "undefined" || typeof Blob === "undefined" || typeof URL === "undefined" || !URL.createObjectURL) {
      return false;
    }
    try {
      var blob = new Blob([content], { type: mimeType || "application/octet-stream" });
      var url = URL.createObjectURL(blob);
      var a = document.createElement("a");
      a.href = url;
      a.download = filename;
      document.body.appendChild(a);
      a.click();
      setTimeout(function () {
        if (a.parentNode) a.parentNode.removeChild(a);
        URL.revokeObjectURL(url);
      }, 250);
      return true;
    } catch (e) {
      return false;
    }
  }

  function downloadCsv(filename, headers, rows) {
    function csvCell(v) {
      var s = v === null || v === undefined ? "" : String(v);
      return '"' + s.replace(/"/g, '""') + '"';
    }
    var lines = [headers.map(csvCell).join(",")];
    (rows || []).forEach(function (r) {
      lines.push(r.map(csvCell).join(","));
    });
    return downloadFile(filename, "\uFEFF" + lines.join("\r\n"), "text/csv;charset=utf-8;");
  }

  function downloadExcelXml(filename, sheetName, headers, rows) {
    function escXml(v) {
      return String(v === null || v === undefined ? "" : v)
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;");
    }
    var headCells = headers.map(function (h) {
      return '<Cell><Data ss:Type="String">' + escXml(h) + "</Data></Cell>";
    }).join("");
    var bodyRows = (rows || []).map(function (r) {
      var cells = r.map(function (val) {
        var isNum = typeof val === "number" && !isNaN(val);
        return '<Cell><Data ss:Type="' + (isNum ? "Number" : "String") + '">' + escXml(val) + "</Data></Cell>";
      }).join("");
      return "<Row>" + cells + "</Row>";
    }).join("");
    var xml =
      '<?xml version="1.0" encoding="UTF-8"?>\n' +
      '<?mso-application progid="Excel.Sheet"?>\n' +
      '<Workbook xmlns="urn:schemas-microsoft-com:office:spreadsheet" xmlns:ss="urn:schemas-microsoft-com:office:spreadsheet">\n' +
      '<Worksheet ss:Name="' + escXml((sheetName || "BaoCao").slice(0, 30)) + '"><Table>\n' +
      "<Row>" + headCells + "</Row>\n" +
      bodyRows +
      "\n</Table></Worksheet></Workbook>";
    return downloadFile(filename, "\uFEFF" + xml, "application/vnd.ms-excel;charset=utf-8;");
  }

  function compressImageFile(file, maxPx, callback) {
    var done = typeof callback === "function" ? callback : function () {};
    if (!file || typeof FileReader === "undefined") {
      done(null);
      return;
    }
    var fr = new FileReader();
    fr.onerror = function () { done(null); };
    fr.onload = function (ev) {
      var rawUrl = ev && ev.target ? ev.target.result : null;
      if (!rawUrl || typeof document === "undefined" || typeof Image === "undefined") {
        done(rawUrl);
        return;
      }
      var img = new Image();
      img.onerror = function () { done(rawUrl); };
      img.onload = function () {
        try {
          var limit = maxPx || 320;
          var w = img.width || limit;
          var h = img.height || limit;
          var scale = Math.min(1, limit / Math.max(w, h));
          var cw = Math.max(1, Math.round(w * scale));
          var ch = Math.max(1, Math.round(h * scale));
          var canvas = document.createElement("canvas");
          canvas.width = cw;
          canvas.height = ch;
          var ctx = canvas.getContext("2d");
          ctx.drawImage(img, 0, 0, cw, ch);
          var out = canvas.toDataURL("image/jpeg", 0.82);
          done(out || rawUrl);
        } catch (err) {
          done(rawUrl);
        }
      };
      img.src = rawUrl;
    };
    fr.readAsDataURL(file);
  }

  function renderProductThumb(prod, sizePx) {
    var s = sizePx || 44;
    var p = prod || {};
    var prim = Array.isArray(p.images) ? (p.images.find(function (im) { return im.primary && im.dataUrl; }) || p.images.find(function (im) { return !!im.dataUrl; })) : null;
    var dataUrl = p.primaryImageDataUrl || (prim && prim.dataUrl) || "";
    if (dataUrl) {
      return '<img src="' + dataUrl + '" alt="' + (p.name || "SP") + '" style="width:' + s + "px;height:" + s + 'px;object-fit:cover;border-radius:10px;display:block;" />';
    }
    var svg = (global.KiotIcons && global.KiotIcons.productThumbSvg)
      ? global.KiotIcons.productThumbSvg(p.shortTag, p.thumbBg, p.thumbAccent)
      : "";
    return s === 44 ? svg : svg.replace('width="44" height="44"', 'width="' + s + '" height="' + s + '"');
  }

  var MOCK_TODAY = "2026-12-07";

  function getApDueSoonDays() {
    var d = STORE && STORE.apDueSoonDays;
    return (typeof d === "number" && !isNaN(d)) ? Math.max(0, d) : 2;
  }

  function computePoDueBadge(dueDateStr, remainingDebt, refDateStr) {
    if ((Number(remainingDebt) || 0) <= 0) return "Đã thanh toán";
    if (!dueDateStr) return "Trong hạn";
    var refStr = refDateStr || MOCK_TODAY;
    var dueMs = Date.parse(dueDateStr + "T00:00:00Z");
    var refMs = Date.parse(refStr + "T00:00:00Z");
    if (isNaN(dueMs) || isNaN(refMs)) return "Trong hạn";
    var diffDays = Math.round((dueMs - refMs) / 86400000);
    var daysBefore = getApDueSoonDays();
    if (diffDays < 0) return "Quá hạn " + Math.abs(diffDays) + " ngày";
    if (diffDays === 0) return "Đến hạn hôm nay";
    if (diffDays <= daysBefore) return "Sắp đến hạn (" + diffDays + " ngày)";
    return "Trong hạn";
  }

  function refreshSupplierDueCounts(supplierId) {
    var list = supplierId
      ? SUPPLIERS.filter(function (s) { return s.id === supplierId; })
      : SUPPLIERS;
    list.forEach(function (s) {
      var openPos = PURCHASE_ORDERS.filter(function (po) {
        return po.supplierId === s.id && po.status !== "DRAFT" && (Number(po.remainingDebt) || 0) > 0;
      });
      openPos.forEach(function (po) {
        po.dueBadge = computePoDueBadge(po.dueDate, po.remainingDebt);
      });
      s.overdueCount = openPos.filter(function (po) {
        return po.dueBadge && po.dueBadge.indexOf("Quá hạn") !== -1;
      }).length;
      s.dueSoonCount = openPos.filter(function (po) {
        return po.dueBadge && (po.dueBadge.indexOf("Sắp đến hạn") !== -1 || po.dueBadge.indexOf("Đến hạn hôm nay") !== -1);
      }).length;
    });
  }

  refreshSupplierDueCounts();

  global.KiotMock = {
    adminAccount: ADMIN_ACCOUNT,
    store: STORE,
    customerGroups: CUSTOMER_GROUPS,
    fundAccounts: FUND_ACCOUNTS,
    categories: CATEGORIES,
    locations: LOCATIONS,
    uomTemplates: UOM_TEMPLATES,
    expenseCategories: EXPENSE_CATEGORIES,
    purchaseCostTypes: PURCHASE_COST_TYPES,
    vietqrBanks: VIETQR_BANKS,
    products: PRODUCTS,
    customers: CUSTOMERS,
    suppliers: SUPPLIERS,
    salesOrders: SALES_ORDERS,
    purchaseOrders: PURCHASE_ORDERS,
    stockTakes: STOCK_TAKES,
    cashTransactions: CASH_TRANSACTIONS,
    alerts: ALERTS,
    persist: persist,
    resetToDefault: resetToDefault,
    importStateSnapshot: importStateSnapshot,
    exportStateSnapshot: exportStateSnapshot,
    catalogs: catalogs,
    auth: auth,
    utils: {
      unaccentVN: unaccentVN,
      formatVND: formatVND,
      formatNumber: formatNumber,
      showToast: showToast,
      openModal: openModal,
      closeModal: closeModal,
      getQueryParam: getQueryParam,
      resolveUnitPrice: resolveUnitPrice,
      formatStockBreakdown: formatStockBreakdown,
      confirmDialog: confirmDialog,
      showActionBanner: showActionBanner,
      setFlashBanner: setFlashBanner,
      consumeFlashBanner: consumeFlashBanner,
      downloadFile: downloadFile,
      downloadCsv: downloadCsv,
      downloadExcelXml: downloadExcelXml,
      compressImageFile: compressImageFile,
      renderProductThumb: renderProductThumb,
      getApDueSoonDays: getApDueSoonDays,
      computePoDueBadge: computePoDueBadge,
      refreshSupplierDueCounts: refreshSupplierDueCounts
    }
  };
})(window);
