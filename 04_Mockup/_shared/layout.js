(function (global) {
  "use strict";

  var MENU_GROUPS = [
    {
      id: "dashboard",
      label: "Tổng quan",
      icon: "home",
      href: "01_Tong_quan/dashboard.html",
      screenCode: "MH-01"
    },
    {
      id: "sales",
      label: "Bán hàng",
      icon: "pos",
      isCta: true,
      children: [
        {
          id: "pos",
          label: "Bán hàng POS",
          icon: "pos",
          href: "02_Ban_hang_POS/pos.html"
        },
        {
          id: "orders",
          label: "Đơn hàng & Trả hàng",
          icon: "receipt",
          href: "02_Ban_hang_POS/orders.html"
        }
      ]
    },
    {
      id: "inventory",
      label: "Kho hàng",
      icon: "box",
      children: [
        {
          id: "products",
          label: "Danh sách Sản phẩm",
          icon: "box",
          href: "03_Kho_hang_hoa/products.html"
        },
        {
          id: "product-form",
          label: "Thêm / Sửa Sản phẩm",
          icon: "plusCircle",
          href: "03_Kho_hang_hoa/product-form.html"
        },
        {
          id: "stock-takes",
          label: "Kiểm kho",
          icon: "clipboardCheck",
          href: "03_Kho_hang_hoa/stock-takes.html"
        }
      ]
    },
    {
      id: "partners",
      label: "Đối tác",
      icon: "users",
      children: [
        {
          id: "purchases",
          label: "Nhập & Trả hàng NCC",
          icon: "truck",
          href: "04_Nhap_hang_Doi_tac/purchases.html"
        },
        {
          id: "customers",
          label: "Khách hàng & Thu nợ",
          icon: "users",
          href: "04_Nhap_hang_Doi_tac/customers.html"
        },
        {
          id: "suppliers",
          label: "Nhà cung cấp & Trả nợ",
          icon: "building",
          href: "04_Nhap_hang_Doi_tac/suppliers.html"
        }
      ]
    },
    {
      id: "cashbook",
      label: "Sổ quỹ",
      icon: "wallet",
      href: "05_Tai_chinh_Bao_cao/cashbook.html"
    },
    {
      id: "reports",
      label: "Báo cáo",
      icon: "barChart",
      children: [
        {
          id: "reports-pnl",
          label: "Báo cáo Lãi / Lỗ",
          icon: "barChart",
          href: "05_Tai_chinh_Bao_cao/reports-pnl.html"
        },
        {
          id: "reports-other",
          label: "Báo cáo Kho & Công nợ",
          icon: "fileText",
          href: "05_Tai_chinh_Bao_cao/reports-other.html"
        }
      ]
    },
    {
      id: "settings",
      label: "Cài đặt",
      icon: "settings",
      href: "06_Cai_dat_He_thong/settings.html"
    }
  ];

  function resolveUrl(basePath, relPath) {
    var base = basePath === undefined || basePath === null ? ".." : basePath;
    if (!base || base === ".") return relPath;
    return base.replace(/\/+$/, "") + "/" + relPath;
  }

  function buildDesktopNav(activeMenu, activeSub, basePath) {
    var I = global.KiotIcons.icon;
    return MENU_GROUPS.map(function (group) {
      var isGroupActive = activeMenu === group.id;
      if (!group.children) {
        return (
          '<div class="kiot-nav-item">' +
          '<a class="kiot-nav-link' + (isGroupActive ? " active" : "") + '" href="' + resolveUrl(basePath, group.href) + '">' +
          I(group.icon, 16) +
          "<span>" + group.label + "</span>" +
          "</a>" +
          "</div>"
        );
      }

      var cls = "kiot-nav-link" + (group.isCta ? " nav-pos-cta" : "") + (isGroupActive ? " active" : "");
      var itemsHtml = group.children.map(function (child) {
        var isSubActive = activeSub === child.id;
        return (
          '<a class="kiot-dropdown-item' + (isSubActive ? " active" : "") + '" href="' + resolveUrl(basePath, child.href) + '" style="align-items:center;">' +
          '<span class="kiot-dropdown-icon" style="margin-top:0;">' + I(child.icon, 16) + "</span>" +
          '<span class="kiot-dropdown-title">' + child.label + "</span>" +
          "</a>"
        );
      }).join("");

      return (
        '<div class="kiot-nav-item" data-dropdown="' + group.id + '">' +
        '<button type="button" class="' + cls + '" data-dropdown-toggle="' + group.id + '">' +
        I(group.icon, 16) +
        "<span>" + group.label + "</span>" +
        I("chevronDown", 14, "kiot-chevron") +
        "</button>" +
        '<div class="kiot-nav-dropdown">' + itemsHtml + "</div>" +
        "</div>"
      );
    }).join("");
  }

  function buildMobileDrawer(activeMenu, activeSub, basePath) {
    var I = global.KiotIcons.icon;
    var groupsHtml = MENU_GROUPS.map(function (group) {
      if (!group.children) {
        var active = activeMenu === group.id ? " active" : "";
        return (
          '<a class="kiot-dropdown-item' + active + '" href="' + resolveUrl(basePath, group.href) + '" style="align-items:center;">' +
          '<span class="kiot-dropdown-icon" style="margin-top:0;">' + I(group.icon, 16) + "</span>" +
          '<span class="kiot-dropdown-title">' + group.label + "</span>" +
          "</a>"
        );
      }
      var subHtml = group.children.map(function (c) {
        var active = activeSub === c.id ? " active" : "";
        return (
          '<a class="kiot-dropdown-item' + active + '" href="' + resolveUrl(basePath, c.href) + '" style="align-items:center;">' +
          '<span class="kiot-dropdown-icon" style="margin-top:0;">' + I(c.icon, 16) + "</span>" +
          '<span class="kiot-dropdown-title">' + c.label + "</span>" +
          "</a>"
        );
      }).join("");
      return (
        '<div style="margin-top:10px;">' +
        '<div style="font-size:11px;font-weight:700;text-transform:uppercase;letter-spacing:.05em;color:#64748b;padding:4px 10px;">' + group.label + "</div>" +
        subHtml +
        "</div>"
      );
    }).join("");

    return (
      '<div class="kiot-drawer-backdrop" id="kiot-drawer-backdrop"></div>' +
      '<aside class="kiot-mobile-drawer" id="kiot-mobile-drawer">' +
      '<div style="padding:14px 16px;border-bottom:1px solid #ccebd7;display:flex;align-items:center;justify-content:space-between;background:#f0fdf4;">' +
      '<div style="display:flex;align-items:center;gap:9px;">' +
      '<span class="kiot-brand-mark">' + I("box", 18) + '</span>' +
      '<span class="kiot-brand-text">kiot</span>' +
      "</div>" +
      '<button type="button" class="kiot-icon-btn" id="kiot-drawer-close">' + I("x", 18) + "</button>" +
      "</div>" +
      '<div style="padding:10px;flex:1;">' + groupsHtml + "</div>" +
      '<div style="padding:12px 14px;border-top:1px solid #e2e8f0;background:#f8fafc;display:flex;flex-direction:column;gap:8px;">' +
      '<a class="btn btn-danger-outline btn-sm w-full" data-logout-link="1" href="' + resolveUrl(basePath, "00_Login/login.html") + '">' + I("logout", 15) + " Đăng xuất</a>" +
      "</div>" +
      "</aside>"
    );
  }

  function buildBottomNav(activeSub, activeMenu, basePath) {
    var I = global.KiotIcons.icon;
    var items = [
      { label: "Tổng quan", icon: "home", href: "01_Tong_quan/dashboard.html", active: activeMenu === "dashboard" },
      { label: "Bán POS", icon: "pos", href: "02_Ban_hang_POS/pos.html", active: activeSub === "pos" },
      { label: "Sản phẩm", icon: "box", href: "03_Kho_hang_hoa/products.html", active: activeSub === "products" },
      { label: "Đơn hàng", icon: "receipt", href: "02_Ban_hang_POS/orders.html", active: activeSub === "orders" }
    ];
    return (
      '<nav class="kiot-bottom-nav" aria-label="Điều hướng nhanh Mobile">' +
      items.map(function (it) {
        return (
          '<a class="kiot-bottom-nav-item' + (it.active ? " active" : "") + '" href="' + resolveUrl(basePath, it.href) + '">' +
          I(it.icon, 19) +
          "<span>" + it.label + "</span>" +
          "</a>"
        );
      }).join("") +
      '<button type="button" class="kiot-bottom-nav-item" id="kiot-bottom-more">' +
      I("menu", 19) +
      "<span>Menu</span>" +
      "</button>" +
      "</nav>"
    );
  }

  function computeLiveAlerts() {
    var M = global.KiotMock;
    var stock = (M.products || []).filter(function (p) {
      var avail = (p.onHand || 0) - (p.reserved || 0);
      return p.isActive && (avail <= p.minStock || p.onHand >= p.maxStock);
    }).map(function (p) {
      var avail = (p.onHand || 0) - (p.reserved || 0);
      return {
        productId: p.id,
        name: p.name,
        location: p.location,
        badge: avail <= 0 ? "Khả dụng = 0 (Giữ hết " + p.reserved + ")" : avail <= p.minStock ? "Dưới Min (" + avail + " / " + p.minStock + ")" : "Hàng tồn thực (" + p.onHand + " / " + p.maxStock + ")",
        tone: avail <= p.minStock ? "red" : avail <= 0 ? "amber" : "blue"
      };
    });
    var arDebt = (M.customers || []).filter(function (c) {
      return c.overdueDebt > 0;
    }).map(function (c) {
      return {
        customerId: c.id,
        name: c.name,
        debt: c.currentDebt,
        detail: "Quá hạn " + c.overdueDays + " ngày (" + M.utils.formatVND(c.overdueDebt) + ")"
      };
    });
    var apDebt = (M.purchaseOrders || []).filter(function (po) {
      return po.status !== "DRAFT" && po.remainingDebt > 0 && po.dueBadge && po.dueBadge !== "Trong hạn";
    }).map(function (po) {
      return {
        supplierId: po.supplierId,
        code: po.code,
        name: po.supplierName,
        debt: po.remainingDebt,
        detail: po.dueBadge
      };
    });
    return { stock: stock, arDebt: arDebt, apDebt: apDebt };
  }

  function buildAlertList(basePath) {
    var M = global.KiotMock;
    var live = computeLiveAlerts();
    var stockRows = live.stock.map(function (a) {
      return (
        '<a class="kiot-search-row" href="' + resolveUrl(basePath, "03_Kho_hang_hoa/product-form.html?id=" + a.productId) + '">' +
        '<div><div class="font-semibold text-sm">' + a.name + '</div><div class="text-xs text-muted">Vị trí: ' + a.location + '</div></div>' +
        '<span class="badge badge-' + a.tone + '">' + a.badge + "</span>" +
        "</a>"
      );
    }).join("") || '<div class="text-xs text-muted" style="padding:6px 10px;">Kho đang ở mức an toàn.</div>';
    var debtRows = live.arDebt.map(function (a) {
      return (
        '<a class="kiot-search-row" href="' + resolveUrl(basePath, "04_Nhap_hang_Doi_tac/customers.html?collect=" + a.customerId) + '">' +
        '<div><div class="font-semibold text-sm">' + a.name + '</div><div class="text-xs text-red">' + a.detail + '</div></div>' +
        '<span class="font-bold text-sm text-red">' + M.utils.formatVND(a.debt) + "</span>" +
        "</a>"
      );
    }).join("") || '<div class="text-xs text-muted" style="padding:6px 10px;">Không có khách quá hạn.</div>';
    var apRows = live.apDebt.map(function (a) {
      return (
        '<a class="kiot-search-row" href="' + resolveUrl(basePath, "04_Nhap_hang_Doi_tac/suppliers.html?pay=" + a.supplierId) + '">' +
        '<div><div class="font-semibold text-sm">' + a.name + ' (' + a.code + ')</div><div class="text-xs text-amber">' + a.detail + '</div></div>' +
        '<span class="font-bold text-sm">' + M.utils.formatVND(a.debt) + "</span>" +
        "</a>"
      );
    }).join("") || '<div class="text-xs text-muted" style="padding:6px 10px;">Không có phiếu NCC đến/quá hạn.</div>';

    return (
      '<div style="display:flex;align-items:center;justify-content:space-between;padding:4px 6px 8px;border-bottom:1px solid #e2e8f0;">' +
      '<span class="font-bold text-sm">Cảnh báo cần xử lý</span>' +
      '<a class="text-xs font-semibold text-green" href="' + resolveUrl(basePath, "01_Tong_quan/dashboard.html#alerts") + '">Xem tất cả</a>' +
      "</div>" +
      '<div class="kiot-search-group-title">Kho & Tồn an toàn</div>' + stockRows +
      '<div class="kiot-search-group-title">Công nợ Khách quá hạn</div>' + debtRows +
      '<div class="kiot-search-group-title">Nợ Nhà cung cấp đến hạn</div>' + apRows
    );
  }

  function renderGlobalSearch(query, basePath) {
    var M = global.KiotMock;
    var q = M.utils.unaccentVN(query);
    if (!q) return "";

    var matchedProducts = M.products.filter(function (p) {
      var hay = M.utils.unaccentVN(p.name + " " + p.sku + " " + p.location);
      return hay.indexOf(q) !== -1;
    }).slice(0, 4);

    var matchedCustomers = M.customers.filter(function (c) {
      var hay = M.utils.unaccentVN(c.name + " " + c.phone + " " + c.code);
      return hay.indexOf(q) !== -1;
    }).slice(0, 3);

    var matchedOrders = M.salesOrders.filter(function (o) {
      var hay = M.utils.unaccentVN(o.code + " " + o.customerName);
      return hay.indexOf(q) !== -1;
    }).slice(0, 3);

    if (!matchedProducts.length && !matchedCustomers.length && !matchedOrders.length) {
      return '<div style="padding:18px;text-align:center;color:#64748b;">Không tìm thấy kết quả cho "<strong>' + query + '</strong>"</div>';
    }

    var html = "";
    if (matchedProducts.length) {
      html += '<div class="kiot-search-group-title">Sản phẩm & Vị trí kệ</div>';
      html += matchedProducts.map(function (p) {
        var avail = p.onHand - p.reserved;
        return (
          '<a class="kiot-search-row" href="' + resolveUrl(basePath, "03_Kho_hang_hoa/product-form.html?id=" + p.id) + '">' +
          '<div style="min-width:0;">' +
          '<div class="font-semibold text-sm" style="white-space:nowrap;overflow:hidden;text-overflow:ellipsis;max-width:240px;">' + p.name + "</div>" +
          '<div class="text-xs text-muted">' + p.sku + " • <strong>" + p.location + "</strong></div>" +
          "</div>" +
          '<div class="text-right">' +
          '<div class="font-bold text-xs text-green">' + M.utils.formatVND((p.uoms && p.uoms[0] && p.uoms[0].prices && p.uoms[0].prices.RETAIL) || 0) + "</div>" +
          '<div class="text-xs ' + (avail <= 0 ? "text-red" : "text-muted") + '">Khả dụng: ' + avail + " " + p.baseUom + "</div>" +
          "</div>" +
          "</a>"
        );
      }).join("");
    }
    if (matchedCustomers.length) {
      html += '<div class="kiot-search-group-title">Khách hàng</div>';
      html += matchedCustomers.map(function (c) {
        return (
          '<a class="kiot-search-row" href="' + resolveUrl(basePath, "04_Nhap_hang_Doi_tac/customers.html?open=" + c.id) + '">' +
          '<div><div class="font-semibold text-sm">' + c.name + '</div><div class="text-xs text-muted">' + c.phone + "</div></div>" +
          '<span class="text-xs font-semibold ' + (c.currentDebt > 0 ? "text-red" : "text-green") + '">' + (c.currentDebt > 0 ? "Nợ " + M.utils.formatVND(c.currentDebt) : "Không nợ") + "</span>" +
          "</a>"
        );
      }).join("");
    }
    if (matchedOrders.length) {
      html += '<div class="kiot-search-group-title">Đơn hàng</div>';
      html += matchedOrders.map(function (o) {
        return (
          '<a class="kiot-search-row" href="' + resolveUrl(basePath, "02_Ban_hang_POS/orders.html?highlight=" + encodeURIComponent(o.code) + "&open=" + o.id) + '">' +
          '<div><div class="font-semibold text-sm">' + o.code + '</div><div class="text-xs text-muted">' + o.customerName + "</div></div>" +
          '<span class="font-bold text-xs">' + M.utils.formatVND(o.orderTotal) + "</span>" +
          "</a>"
        );
      }).join("");
    }
    return html;
  }

  function renderAppShell(opts) {
    var options = opts || {};
    var basePath = options.basePath || "..";
    var activeMenu = options.activeMenu || "dashboard";
    var activeSub = options.activeSub || "";
    var I = global.KiotIcons.icon;
    var admin = global.KiotMock.adminAccount || { displayName: "Chủ cửa hàng", username: "admin", roleCode: "VT-01" };
    var initials = String(admin.displayName || "AD").trim().split(/\s+/).slice(0, 2).map(function (w) { return w[0]; }).join("").toUpperCase() || "AD";
    var liveAlerts = computeLiveAlerts();
    var alertsCount = liveAlerts.stock.length + liveAlerts.arDebt.length + liveAlerts.apDebt.length;

    var headerEl = document.getElementById("app-header");
    if (!headerEl) return;

    headerEl.innerHTML =
      '<header class="kiot-header">' +
      '<div class="kiot-header-inner">' +
      '  <div class="kiot-header-left">' +
      '    <button type="button" class="kiot-mobile-toggle" id="kiot-mobile-open" aria-label="Mở menu">' + I("menu", 20) + "</button>" +
      '    <a class="kiot-brand" href="' + resolveUrl(basePath, "01_Tong_quan/dashboard.html") + '" title="Về Tổng quan kiot">' +
      '      <span class="kiot-brand-mark">' + I("box", 18) + "</span>" +
      '      <span class="kiot-brand-text">kiot</span>' +
      "    </a>" +
      "  </div>" +
      '  <nav class="kiot-top-nav" aria-label="Menu chính trên Header">' + buildDesktopNav(activeMenu, activeSub, basePath) + "</nav>" +
      '  <div class="kiot-header-right">' +
      '    <div class="kiot-global-search">' +
      '      <div class="kiot-global-search-input-wrap">' +
      '        <span class="kiot-global-search-icon">' + I("search", 15) + "</span>" +
      '        <input id="kiot-global-search-input" type="search" autocomplete="off" placeholder="Tìm hàng, vị trí kệ, khách..." />' +
      '        <span class="kiot-kbd-hint">/</span>' +
      "      </div>" +
      '      <div class="kiot-search-results" id="kiot-search-results"></div>' +
      "    </div>" +
      '    <div class="kiot-popover" id="kiot-bell-popover">' +
      '      <button type="button" class="kiot-icon-btn" id="kiot-bell-btn" title="Cảnh báo kho & công nợ">' +
               I("bell", 18) +
      '        <span class="kiot-bell-badge">' + alertsCount + "</span>" +
      "      </button>" +
      '      <div class="kiot-popover-panel" style="width:360px;">' + buildAlertList(basePath) + "</div>" +
      "    </div>" +
      '    <div class="kiot-popover" id="kiot-user-popover">' +
      '      <button type="button" class="kiot-user-btn" id="kiot-user-btn">' +
      '        <span class="kiot-avatar">' + initials + "</span>" +
      '        <span class="kiot-user-name">' + admin.displayName + "</span>" +
               I("chevronDown", 14) +
      "      </button>" +
      '      <div class="kiot-popover-panel" style="width:260px;padding:8px;">' +
      '        <div style="padding:8px 10px;border-bottom:1px solid #e2e8f0;margin-bottom:4px;">' +
      '          <div class="font-bold text-sm">' + global.KiotMock.store.storeName + "</div>" +
      '          <div class="text-xs text-green font-semibold">' + admin.displayName + " (@" + admin.username + ")</div>" +
      "        </div>" +
      '        <a class="kiot-dropdown-item" href="' + resolveUrl(basePath, "06_Cai_dat_He_thong/settings.html?tab=admin") + '"><span class="kiot-dropdown-icon">' + I("shield", 15) + '</span><span><span class="kiot-dropdown-title">Tài khoản</span></span></a>' +
      '        <a class="kiot-dropdown-item" href="' + resolveUrl(basePath, "06_Cai_dat_He_thong/settings.html?tab=dicts") + '"><span class="kiot-dropdown-icon">' + I("settings", 15) + '</span><span><span class="kiot-dropdown-title">Cài đặt & Danh mục</span></span></a>' +
      '        <a class="kiot-dropdown-item" data-logout-link="1" href="' + resolveUrl(basePath, "00_Login/login.html") + '"><span class="kiot-dropdown-icon" style="background:#fef2f2;color:#dc2626;">' + I("logout", 15) + '</span><span><span class="kiot-dropdown-title text-red">Đăng xuất</span></span></a>' +
      "      </div>" +
      "    </div>" +
      "  </div>" +
      "</div>" +
      "</header>" +
      buildMobileDrawer(activeMenu, activeSub, basePath) +
      buildBottomNav(activeSub, activeMenu, basePath);

    // Dropdown toggles on desktop click
    var toggles = headerEl.querySelectorAll("[data-dropdown-toggle]");
    toggles.forEach(function (btn) {
      btn.addEventListener("click", function (e) {
        e.stopPropagation();
        var parent = btn.closest(".kiot-nav-item");
        var wasOpen = parent.classList.contains("open");
        headerEl.querySelectorAll(".kiot-nav-item.open").forEach(function (el) {
          el.classList.remove("open");
        });
        if (!wasOpen) parent.classList.add("open");
      });
    });

    // Bell & User popovers
    var bellPop = document.getElementById("kiot-bell-popover");
    var userPop = document.getElementById("kiot-user-popover");
    document.getElementById("kiot-bell-btn").addEventListener("click", function (e) {
      e.stopPropagation();
      userPop.classList.remove("open");
      bellPop.classList.toggle("open");
    });
    document.getElementById("kiot-user-btn").addEventListener("click", function (e) {
      e.stopPropagation();
      bellPop.classList.remove("open");
      userPop.classList.toggle("open");
    });

    // Global unaccent search on header right
    var searchInput = document.getElementById("kiot-global-search-input");
    var searchResults = document.getElementById("kiot-search-results");
    searchInput.addEventListener("input", function () {
      var val = searchInput.value.trim();
      if (!val) {
        searchResults.classList.remove("open");
        searchResults.innerHTML = "";
        return;
      }
      searchResults.innerHTML = renderGlobalSearch(val, basePath);
      searchResults.classList.add("open");
    });
    searchInput.addEventListener("focus", function () {
      if (searchInput.value.trim()) {
        searchResults.innerHTML = renderGlobalSearch(searchInput.value.trim(), basePath);
        searchResults.classList.add("open");
      }
    });

    // Global listeners bound once (safe when renderAppShell is called multiple times)
    if (!global.__kiotGlobalListenersBound) {
      global.__kiotGlobalListenersBound = true;
      document.addEventListener("keydown", function (e) {
        var sInp = document.getElementById("kiot-global-search-input");
        var sRes = document.getElementById("kiot-search-results");
        var bPop = document.getElementById("kiot-bell-popover");
        var uPop = document.getElementById("kiot-user-popover");
        if (e.key === "/" && document.activeElement && !/INPUT|TEXTAREA|SELECT/.test(document.activeElement.tagName)) {
          if (sInp) {
            e.preventDefault();
            sInp.focus();
          }
        } else if (e.key === "Escape") {
          if (sRes) sRes.classList.remove("open");
          if (bPop) bPop.classList.remove("open");
          if (uPop) uPop.classList.remove("open");
          document.querySelectorAll("#app-header .kiot-nav-item.open").forEach(function (el) { el.classList.remove("open"); });
          document.querySelectorAll(".modal-backdrop.open").forEach(function (m) { m.classList.remove("open"); });
          document.querySelectorAll(".drawer-backdrop.open").forEach(function (d) { d.classList.remove("open"); });
          if (document.body && document.body.classList) document.body.classList.remove("kiot-printing");
        }
      });

      document.addEventListener("click", function (e) {
        var sRes = document.getElementById("kiot-search-results");
        var bPop = document.getElementById("kiot-bell-popover");
        var uPop = document.getElementById("kiot-user-popover");
        if (sRes && !e.target.closest(".kiot-global-search")) sRes.classList.remove("open");
        if (bPop && !e.target.closest("#kiot-bell-popover")) bPop.classList.remove("open");
        if (uPop && !e.target.closest("#kiot-user-popover")) uPop.classList.remove("open");
        if (!e.target.closest(".kiot-nav-item")) {
          document.querySelectorAll("#app-header .kiot-nav-item.open").forEach(function (el) { el.classList.remove("open"); });
        }
      });

      global.addEventListener("scroll", function () {
        var hdr = document.querySelector("#app-header .kiot-header");
        if (hdr) {
          hdr.classList.toggle("scrolled", (global.scrollY || global.pageYOffset || 0) > 8);
        }
      }, { passive: true });
    }

    // Mobile Drawer controls
    var drawer = document.getElementById("kiot-mobile-drawer");
    var backdrop = document.getElementById("kiot-drawer-backdrop");
    function openDrawer() {
      drawer.classList.add("open");
      backdrop.classList.add("open");
    }
    function closeDrawer() {
      drawer.classList.remove("open");
      backdrop.classList.remove("open");
    }
    document.getElementById("kiot-mobile-open").addEventListener("click", openDrawer);
    document.getElementById("kiot-bottom-more").addEventListener("click", openDrawer);
    document.getElementById("kiot-drawer-close").addEventListener("click", closeDrawer);
    backdrop.addEventListener("click", closeDrawer);
    headerEl.querySelectorAll("[data-logout-link]").forEach(function (lnk) {
      lnk.addEventListener("click", function () {
        if (global.KiotMock && global.KiotMock.auth) global.KiotMock.auth.logout();
      });
    });

    var hdrNow = headerEl.querySelector(".kiot-header");
    if (hdrNow) {
      hdrNow.classList.toggle("scrolled", (global.scrollY || global.pageYOffset || 0) > 8);
    }
  }

  global.KiotLayout = {
    MENU_GROUPS: MENU_GROUPS,
    renderAppShell: renderAppShell
  };
})(window);
