(function (global) {
  "use strict";

  function renderGroupedBarChart(containerId, labels, series) {
    var el = document.getElementById(containerId);
    if (!el) return;
    var maxVal = 1;
    series.forEach(function (s) {
      s.data.forEach(function (v) { if (v > maxVal) maxVal = v; });
    });
    maxVal = Math.ceil(maxVal / 1000000) * 1000000 || 1000000;

    var w = 640;
    var h = 230;
    var padL = 54;
    var padR = 16;
    var padT = 18;
    var padB = 34;
    var plotW = w - padL - padR;
    var plotH = h - padT - padB;
    var groupW = plotW / labels.length;
    var barW = Math.min(22, (groupW - 14) / series.length);

    var gridHtml = "";
    for (var g = 0; g <= 4; g++) {
      var gy = padT + plotH - (plotH * g) / 4;
      var tickVal = Math.round((maxVal * g) / 4 / 1000000);
      gridHtml += '<line x1="' + padL + '" y1="' + gy + '" x2="' + (w - padR) + '" y2="' + gy + '" stroke="#e2e8f0" stroke-dasharray="3 3" />';
      gridHtml += '<text x="' + (padL - 8) + '" y="' + (gy + 4) + '" text-anchor="end" fill="#64748b" font-size="11">' + tickVal + 'tr</text>';
    }

    var barsHtml = "";
    labels.forEach(function (lbl, idx) {
      var cx = padL + idx * groupW + groupW / 2;
      var totalBarsW = series.length * barW + (series.length - 1) * 4;
      var startX = cx - totalBarsW / 2;

      series.forEach(function (s, sIdx) {
        var val = s.data[idx] || 0;
        var bh = Math.max(2, (val / maxVal) * plotH);
        var bx = startX + sIdx * (barW + 4);
        var by = padT + plotH - bh;
        var delayMs = (idx * 35) + (sIdx * 18);
        barsHtml +=
          '<rect class="kiot-chart-bar" style="animation-delay:' + delayMs + 'ms;" x="' + bx.toFixed(1) + '" y="' + by.toFixed(1) + '" width="' + barW.toFixed(1) + '" height="' + bh.toFixed(1) + '" rx="4" fill="' + s.color + '">' +
          "<title>" + lbl + " — " + s.name + ": " + global.KiotMock.utils.formatVND(val) + "</title>" +
          "</rect>";
      });
      barsHtml += '<text x="' + cx.toFixed(1) + '" y="' + (h - 10) + '" text-anchor="middle" fill="#475569" font-size="11.5" font-weight="600">' + lbl + "</text>";
    });

    var legendHtml =
      '<div style="display:flex;flex-wrap:wrap;gap:14px;margin-bottom:8px;font-size:12.5px;">' +
      series.map(function (s) {
        return '<span style="display:inline-flex;align-items:center;gap:6px;"><span style="width:10px;height:10px;border-radius:3px;background:' + s.color + ';display:inline-block;"></span>' + s.name + "</span>";
      }).join("") +
      "</div>";

    el.innerHTML =
      legendHtml +
      '<svg viewBox="0 0 ' + w + " " + h + '" style="width:100%;height:auto;display:block;">' +
      gridHtml +
      barsHtml +
      "</svg>";
  }

  function renderSegmentComparison(containerId, items) {
    var el = document.getElementById(containerId);
    if (!el) return;
    var maxVal = 1;
    items.forEach(function (it) {
      if (it.retail > maxVal) maxVal = it.retail;
      if (it.wholesale > maxVal) maxVal = it.wholesale;
    });

    el.innerHTML = items.map(function (it) {
      var rPct = Math.max(0, Math.min(100, Math.round((it.retail / maxVal) * 100)));
      var wPct = Math.max(0, Math.min(100, Math.round((it.wholesale / maxVal) * 100)));
      return (
        '<div style="margin-bottom:14px;">' +
        '<div style="display:flex;justify-content:space-between;font-size:13px;font-weight:600;margin-bottom:6px;">' +
        "<span>" + it.label + "</span>" +
        '<span class="text-xs text-muted">Lẻ vs Buôn</span>' +
        "</div>" +
        '<div style="display:flex;flex-direction:column;gap:5px;">' +
        '  <div style="display:flex;align-items:center;gap:8px;">' +
        '    <span style="width:74px;font-size:12px;color:#475569;">Khách lẻ</span>' +
        '    <div style="flex:1;height:10px;background:#f1f5f9;border-radius:99px;overflow:hidden;"><div class="kiot-seg-fill" data-target-scale="' + (rPct / 100).toFixed(2) + '" style="width:' + rPct + '%;background:#22c55e;transform:scaleX(0);"></div></div>' +
        '    <span style="width:98px;text-align:right;font-size:12.5px;font-weight:700;">' + global.KiotMock.utils.formatVND(it.retail) + "</span>" +
        "  </div>" +
        '  <div style="display:flex;align-items:center;gap:8px;">' +
        '    <span style="width:74px;font-size:12px;color:#475569;">Khách buôn</span>' +
        '    <div style="flex:1;height:10px;background:#f1f5f9;border-radius:99px;overflow:hidden;"><div class="kiot-seg-fill" data-target-scale="' + (wPct / 100).toFixed(2) + '" style="width:' + wPct + '%;background:#15803d;transform:scaleX(0);"></div></div>' +
        '    <span style="width:98px;text-align:right;font-size:12.5px;font-weight:700;">' + global.KiotMock.utils.formatVND(it.wholesale) + "</span>" +
        "  </div>" +
        "</div>" +
        "</div>"
      );
    }).join("");

    var raf = global.requestAnimationFrame || function (cb) { return setTimeout(cb, 16); };
    raf(function () {
      var fills = el.querySelectorAll ? el.querySelectorAll(".kiot-seg-fill") : [];
      fills.forEach(function (f) {
        f.style.transform = "scaleX(1)";
      });
    });
  }

  global.KiotCharts = {
    renderGroupedBarChart: renderGroupedBarChart,
    renderSegmentComparison: renderSegmentComparison
  };
})(window);
