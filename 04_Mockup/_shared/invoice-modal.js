(function (global) {
  "use strict";

  var currentOrder = null;
  var currentSize = "A5";
  var showDebtHistory = true;
  var showVietQr = true;

  function ensureModalDom() {
    if (document.getElementById("kiot-invoice-modal")) return;
    var I = global.KiotIcons.icon;
    var wrap = document.createElement("div");
    wrap.innerHTML =
      '<div class="modal-backdrop" id="kiot-invoice-modal">' +
      '  <div class="modal modal-lg">' +
      '    <div class="modal-header">' +
      '      <h3 class="modal-title">' + I("printer", 18) + ' Xem trước Hóa đơn & Xuất PDF gửi Zalo</h3>' +
      '      <button type="button" class="btn btn-ghost btn-sm" id="inv-close-btn">' + I("x", 18) + "</button>" +
      "    </div>" +
      '    <div class="modal-body" style="background:#f1f5f9;">' +
      '      <div class="inv-toolbar" style="display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:10px;margin-bottom:14px;background:#fff;padding:10px 14px;border-radius:10px;border:1px solid #e2e8f0;">' +
      '      <div class="tabs-pills">' +
      '          <button type="button" class="tab-btn active" data-inv-size="A5">Khổ A5</button>' +
      '          <button type="button" class="tab-btn" data-inv-size="A4">Khổ A4</button>' +
      '          <button type="button" class="tab-btn" data-inv-size="K80">Khổ K80</button>' +
      "        </div>" +
      '        <div style="display:flex;gap:14px;flex-wrap:wrap;font-size:13px;">' +
      '          <label style="display:inline-flex;align-items:center;gap:6px;cursor:pointer;"><input type="checkbox" id="inv-opt-debt" checked /> Hiện công nợ cũ & mới</label>' +
      '          <label style="display:inline-flex;align-items:center;gap:6px;cursor:pointer;"><input type="checkbox" id="inv-opt-qr" checked /> Hiện mã VietQR</label>' +
      "        </div>" +
      "      </div>" +
      '      <div id="invoice-print-sheet" style="margin:0 auto;background:#ffffff;border:1px solid #cbd5e1;border-radius:8px;padding:22px;color:#0f172a;font-family:Arial, \'Segoe UI\', Tahoma, sans-serif;box-shadow:0 4px 16px rgba(15,23,42,.08);"></div>' +
      "    </div>" +
      '    <div class="modal-footer">' +
      '      <a class="btn btn-ghost btn-sm" id="inv-goto-orders" href="../02_Ban_hang_POS/orders.html" style="margin-right:auto;">Xem danh sách đơn →</a>' +
      '      <button type="button" class="btn btn-outline" id="inv-close-btn-2">Đóng</button>' +
      '      <button type="button" class="btn btn-soft" id="inv-download-pdf">' + I("download", 16) + " Tải file PDF (Gửi Zalo)</button>" +
      '      <button type="button" class="btn btn-primary" id="inv-print-now">' + I("printer", 16) + " In ngay</button>" +
      "    </div>" +
      "  </div>" +
      "</div>";
    document.body.appendChild(wrap.firstChild);

    document.getElementById("inv-close-btn").addEventListener("click", closeInvoice);
    document.getElementById("inv-close-btn-2").addEventListener("click", closeInvoice);
    document.querySelectorAll("[data-inv-size]").forEach(function (btn) {
      btn.addEventListener("click", function () {
        document.querySelectorAll("[data-inv-size]").forEach(function (b) { b.classList.remove("active"); });
        btn.classList.add("active");
        currentSize = btn.getAttribute("data-inv-size");
        renderSheet();
      });
    });
    document.getElementById("inv-opt-debt").addEventListener("change", function (e) {
      showDebtHistory = e.target.checked;
      renderSheet();
    });
    document.getElementById("inv-opt-qr").addEventListener("change", function (e) {
      showVietQr = e.target.checked;
      renderSheet();
    });
    document.getElementById("inv-download-pdf").addEventListener("click", function () {
      if (!currentOrder) return;
      var safeName = (currentOrder.customerName || "KhachLe").replace(/[^a-zA-Z0-9\u00C0-\u1EF9]+/g, "_");
      var fileTitle = "HoaDon_" + currentOrder.code + "_" + safeName;
      var prevTitle = document.title;
      document.title = fileTitle;
      if (document.body && document.body.classList) document.body.classList.add("kiot-printing");
      global.KiotMock.utils.showToast("Trong hộp thoại In, chọn 'Lưu dưới dạng PDF (Save as PDF)' để lưu file " + fileTitle + ".pdf gửi Zalo!", "success");
      setTimeout(function () {
        try { window.print(); } catch (e) {}
        document.title = prevTitle;
      }, 120);
    });
    document.getElementById("inv-print-now").addEventListener("click", function () {
      if (document.body && document.body.classList) document.body.classList.add("kiot-printing");
      window.print();
    });
    if (global.addEventListener) {
      global.addEventListener("beforeprint", function () {
        var modal = document.getElementById("kiot-invoice-modal");
        var isOpen = !!(modal && modal.classList && modal.classList.contains("open"));
        if (document.body && document.body.classList) {
          if (isOpen) document.body.classList.add("kiot-printing");
          else document.body.classList.remove("kiot-printing");
        }
        var ps = document.getElementById("kiot-print-page-style");
        if (ps && !isOpen) ps.textContent = "";
      });
    }
  }

  function applyPageSizeCss() {
    if (!document.head || typeof document.createElement !== "function") return;
    var styleEl = document.getElementById("kiot-print-page-style");
    if (!styleEl) {
      styleEl = document.createElement("style");
      styleEl.id = "kiot-print-page-style";
      document.head.appendChild(styleEl);
    }
    var rule = "@page { size: A5 portrait; margin: 8mm; }";
    if (currentSize === "A4") rule = "@page { size: A4 portrait; margin: 10mm; }";
    else if (currentSize === "K80") rule = "@page { size: 80mm auto; margin: 3mm; }";
    styleEl.textContent = rule;
  }

  function closeInvoice() {
    if (document.body && document.body.classList) document.body.classList.remove("kiot-printing");
    var ps = document.getElementById("kiot-print-page-style");
    if (ps) ps.textContent = "";
    global.KiotMock.utils.closeModal("kiot-invoice-modal");
  }

  function renderQrSvg(size) {
    var s = size || 84;
    return (
      '<svg width="' + s + '" height="' + s + '" viewBox="0 0 36 36" xmlns="http://www.w3.org/2000/svg" style="border:1px solid #cbd5e1;border-radius:6px;background:#fff;padding:3px;">' +
      '<rect x="2" y="2" width="10" height="10" fill="none" stroke="#0f172a" stroke-width="2"/><rect x="5" y="5" width="4" height="4" fill="#16a34a"/>' +
      '<rect x="24" y="2" width="10" height="10" fill="none" stroke="#0f172a" stroke-width="2"/><rect x="27" y="5" width="4" height="4" fill="#16a34a"/>' +
      '<rect x="2" y="24" width="10" height="10" fill="none" stroke="#0f172a" stroke-width="2"/><rect x="5" y="27" width="4" height="4" fill="#16a34a"/>' +
      '<path d="M15 3h3v3h-3zM15 9h6v3h-6zM3 15h6v3H3zM12 15h6v6h-6zM21 15h4v4h-4zM28 15h5v3h-5zM15 24h5v3h-5zM24 24h4v4h-4zM30 24h4v10h-4zM18 30h6v4h-6z" fill="#0f172a"/>' +
      "</svg>"
    );
  }

  function renderSheet() {
    applyPageSizeCss();
    var sheet = document.getElementById("invoice-print-sheet");
    if (!sheet || !currentOrder) return;
    var M = global.KiotMock;
    var store = M.store;
    var o = currentOrder;
    var widthMap = { A4: "100%", A5: "580px", K80: "330px" };
    sheet.style.maxWidth = widthMap[currentSize] || "580px";
    var isK80 = currentSize === "K80";
    sheet.style.fontSize = isK80 ? "12px" : "13px";

    var statusLabel = o.status === "CONFIRMED" ? "ĐƠN GIỮ HÀNG" : o.remainingDebt > 0 ? "CÒN CÔNG NỢ" : "ĐÃ THANH TOÁN";
    var statusColor = o.remainingDebt > 0 ? "#dc2626" : "#15803d";

    var rowsHtml = (o.items || []).map(function (it, idx) {
      return (
        "<tr>" +
        '<td style="padding:6px 4px;border-bottom:1px solid #e2e8f0;text-align:center;">' + (idx + 1) + "</td>" +
        '<td style="padding:6px 4px;border-bottom:1px solid #e2e8f0;">' + it.name + (isK80 ? "<div style='color:#64748b;font-size:11px;'>" + it.qty + " " + it.uomName + " × " + M.utils.formatVND(it.unitPrice) + "</div>" : "") + "</td>" +
        (isK80 ? "" : '<td style="padding:6px 4px;border-bottom:1px solid #e2e8f0;text-align:center;">' + it.uomName + "</td>") +
        (isK80 ? "" : '<td style="padding:6px 4px;border-bottom:1px solid #e2e8f0;text-align:right;">' + it.qty + "</td>") +
        (isK80 ? "" : '<td style="padding:6px 4px;border-bottom:1px solid #e2e8f0;text-align:right;">' + M.utils.formatVND(it.unitPrice, false) + "</td>") +
        '<td style="padding:6px 4px;border-bottom:1px solid #e2e8f0;text-align:right;font-weight:600;">' + M.utils.formatVND(it.total, false) + "</td>" +
        "</tr>"
      );
    }).join("");

    var payLines = (o.payments && o.payments.length)
      ? o.payments.map(function (p) { return p.accountName + ": " + M.utils.formatVND(p.amount); }).join(" | ")
      : "Chưa thu tiền";

    var cust = M.customers.find(function (c) { return c.id === o.customerId; });
    var oldDebt = cust
      ? (typeof o.oldDebtSnapshot === "number"
          ? o.oldDebtSnapshot
          : (o.isNewOrder ? cust.currentDebt : Math.max(0, cust.currentDebt - (o.remainingDebt || 0))))
      : 0;
    var totalDebtNow = oldDebt + (o.remainingDebt || 0);

    sheet.innerHTML =
      '<div style="display:flex;justify-content:space-between;align-items:flex-start;gap:10px;border-bottom:2px solid #16a34a;padding-bottom:10px;margin-bottom:10px;">' +
      '  <div style="display:flex;align-items:flex-start;gap:10px;">' +
      (store.logoDataUrl ? '<img src="' + store.logoDataUrl + '" alt="Logo" style="width:44px;height:44px;object-fit:cover;border-radius:8px;border:1px solid #cbd5e1;flex-shrink:0;" />' : "") +
      '    <div>' +
      '      <div style="font-size:16px;font-weight:700;color:#15803d;">' + store.storeName + "</div>" +
      '      <div style="font-size:12px;color:#475569;">ĐT: ' + store.phone + " • " + store.address + "</div>" +
      "    </div>" +
      "  </div>" +
      '  <div style="text-align:right;">' +
      '    <div style="font-weight:700;font-size:14px;">HÓA ĐƠN BÁN HÀNG</div>' +
      '    <div style="font-size:12px;">Mã: <strong>' + o.code + "</strong></div>" +
      '    <div style="font-size:11px;color:#64748b;">' + o.orderDate + "</div>" +
      "  </div>" +
      "</div>" +
      '<div style="display:flex;justify-content:space-between;gap:10px;margin-bottom:10px;flex-wrap:wrap;">' +
      '  <div>' +
      '    <div><strong>Khách hàng:</strong> ' + o.customerName + "</div>" +
      "  </div>" +
      '  <span style="padding:3px 9px;border-radius:999px;font-size:11px;font-weight:700;border:1px solid ' + statusColor + ';color:' + statusColor + ';">' + statusLabel + "</span>" +
      "</div>" +
      '<table style="width:100%;border-collapse:collapse;margin-bottom:12px;">' +
      '  <thead><tr style="background:#f0fdf4;color:#15803d;font-size:12px;">' +
      '    <th style="padding:7px 4px;text-align:center;">#</th>' +
      '    <th style="padding:7px 4px;text-align:left;">Hàng hóa</th>' +
      (isK80 ? "" : '<th style="padding:7px 4px;text-align:center;">ĐVT</th><th style="padding:7px 4px;text-align:right;">SL</th><th style="padding:7px 4px;text-align:right;">Đơn giá</th>') +
      '    <th style="padding:7px 4px;text-align:right;">Thành tiền</th>' +
      "  </tr></thead>" +
      "  <tbody>" + rowsHtml + "</tbody>" +
      "</table>" +
      '<div style="display:flex;justify-content:space-between;gap:14px;align-items:flex-start;flex-wrap:wrap;border-top:1px dashed #cbd5e1;padding-top:10px;">' +
      '  <div style="flex:1;min-width:150px;font-size:12px;color:#475569;">' +
      '    <div><strong>Thanh toán:</strong> ' + payLines + "</div>" +
      (showDebtHistory && o.groupId !== "RETAIL"
        ? '<div style="margin-top:4px;">Nợ cũ: <strong>' + M.utils.formatVND(oldDebt) + "</strong> • Tổng nợ hiện tại: <strong style='color:#dc2626;'>" + M.utils.formatVND(totalDebtNow) + "</strong></div>"
        : "") +
      '    <div style="margin-top:8px;font-style:italic;color:#64748b;">' + store.footerNote + "</div>" +
      "  </div>" +
      '  <div style="text-align:right;min-width:165px;">' +
      (o.orderDiscount > 0 ? '<div style="font-size:12px;">Chiết khấu đơn: -' + M.utils.formatVND(o.orderDiscount) + "</div>" : "") +
      (o.creditUsed > 0 ? '<div style="font-size:12px;color:#15803d;">Cấn trừ trả hàng: -' + M.utils.formatVND(o.creditUsed) + "</div>" : "") +
      '    <div style="font-size:14.5px;font-weight:700;color:#15803d;margin:3px 0;">Tổng thanh toán: ' + M.utils.formatVND(o.orderTotal) + "</div>" +
      '    <div style="font-size:12.5px;">Đã thu: <strong>' + M.utils.formatVND(o.paidAmount) + "</strong></div>" +
      '    <div style="font-size:12.5px;color:' + (o.remainingDebt > 0 ? "#dc2626" : "#475569") + ';">Còn lại: <strong>' + M.utils.formatVND(o.remainingDebt) + "</strong></div>" +
      "  </div>" +
      (showVietQr
        ? '<div style="text-align:center;min-width:86px;flex-shrink:0;">' + renderQrSvg(76) + '<div style="font-size:10.5px;color:#475569;margin-top:3px;">VietQR • ' + store.vietqrBankName.split(" - ")[0] + "</div></div>"
        : "") +
      "</div>";
  }

  function openInvoice(orderObj) {
    ensureModalDom();
    currentOrder = orderObj || global.KiotMock.salesOrders[1];
    currentSize = (global.KiotMock && global.KiotMock.store && global.KiotMock.store.defaultPrintSize) || "A5";
    document.querySelectorAll("[data-inv-size]").forEach(function (b) {
      b.classList.toggle("active", b.getAttribute("data-inv-size") === currentSize);
    });
    if (document.body && document.body.classList) document.body.classList.add("kiot-printing");
    var goOrders = document.getElementById("inv-goto-orders");
    if (goOrders && currentOrder && currentOrder.code) {
      goOrders.href = "../02_Ban_hang_POS/orders.html?highlight=" + encodeURIComponent(currentOrder.code);
      goOrders.style.display = currentOrder.hideOrdersLink ? "none" : "inline-flex";
    }
    renderSheet();
    global.KiotMock.utils.openModal("kiot-invoice-modal");
  }

  global.KiotInvoice = {
    openInvoice: openInvoice
  };
})(window);
