/* ==========================================================================
   kiot-interop.js — Minimal Browser Interop (Print, Shortcuts, Session Draft)
   ========================================================================== */
window.kiotInterop = (function () {
  "use strict";

  var shortcutsBound = false;
  var escapeDotNetRef = null;
  var currentSearchInputId = "kiot-global-search-input";

  function registerGlobalShortcuts(searchInputId, dotNetRef) {
    if (searchInputId) currentSearchInputId = searchInputId;
    escapeDotNetRef = dotNetRef || null;
    if (shortcutsBound) return;
    shortcutsBound = true;

    document.addEventListener("keydown", function (e) {
      var active = document.activeElement;
      var tag = active ? active.tagName : "";
      if (e.key === "/" && !/INPUT|TEXTAREA|SELECT/.test(tag)) {
        var inp = document.getElementById(currentSearchInputId || "kiot-global-search-input");
        if (inp) {
          e.preventDefault();
          inp.focus();
        }
      } else if (e.key === "Escape") {
        window.dispatchEvent(new CustomEvent("kiot:escape"));
        if (escapeDotNetRef) {
          escapeDotNetRef.invokeMethodAsync("OnEscapePressed").catch(function () { });
        }
      }
    });

    window.addEventListener("scroll", function () {
      var hdr = document.querySelector(".kiot-header");
      if (hdr) {
        hdr.classList.toggle("scrolled", (window.scrollY || window.pageYOffset || 0) > 8);
      }
    }, { passive: true });
  }

  function clearEscapeHandler() {
    escapeDotNetRef = null;
  }

  function printWithPageSize(pageSize) {
    var existing = document.getElementById("kiot-dynamic-page-style");
    if (existing) existing.remove();

    var style = document.createElement("style");
    style.id = "kiot-dynamic-page-style";
    if (pageSize === "K80") {
      style.textContent = "@page { size: 80mm auto; margin: 3mm; }";
    } else if (pageSize === "A4") {
      style.textContent = "@page { size: A4 portrait; margin: 10mm; }";
    } else {
      style.textContent = "@page { size: A5 portrait; margin: 8mm; }";
    }
    document.head.appendChild(style);
    document.body.classList.add("kiot-printing");
    window.print();
    setTimeout(function () {
      document.body.classList.remove("kiot-printing");
    }, 500);
  }

  function focusById(elementId) {
    var el = document.getElementById(elementId);
    if (el) el.focus();
  }

  function focusAndScroll(elementId) {
    var el = document.getElementById(elementId);
    if (!el) return;
    try {
      el.scrollIntoView({ behavior: "smooth", block: "center" });
    } catch (_) { }
    el.focus();
  }

  function saveSessionDraft(key, json) {
    try {
      sessionStorage.setItem(key, json);
    } catch (_) { }
  }

  function loadSessionDraft(key) {
    try {
      return sessionStorage.getItem(key);
    } catch (_) {
      return null;
    }
  }

  function removeSessionDraft(key) {
    try {
      sessionStorage.removeItem(key);
    } catch (_) { }
  }

  function clearFileInput(inputId) {
    var inp = document.getElementById(inputId);
    if (inp) inp.value = "";
  }

  function getAntiforgeryToken(containerId) {
    var root = containerId ? document.getElementById(containerId) : document;
    var el = root ? root.querySelector('input[name="__RequestVerificationToken"]') : null;
    return el ? el.value : "";
  }

  function parseFileNameFromHeader(cd, fallbackName) {
    if (!cd) return fallbackName;
    var utf8 = /filename\*=UTF-8''([^;\n]+)/i.exec(cd);
    if (utf8 && utf8[1]) {
      try { return decodeURIComponent(utf8[1].trim()); } catch (_) { }
    }
    var ascii = /filename="?([^";\n]+)"?/i.exec(cd);
    if (ascii && ascii[1]) return ascii[1].trim();
    return fallbackName;
  }

  async function downloadBackupWithCsrf(formId, url) {
    try {
      var token = getAntiforgeryToken(formId);
      var fd = new FormData();
      if (token) fd.append("__RequestVerificationToken", token);

      var resp = await fetch(url, { method: "POST", body: fd, credentials: "same-origin" });
      if (!resp.ok) {
        var msg = "Không thể tạo bản sao lưu.";
        try {
          var errJson = await resp.json();
          if (errJson && errJson.error && errJson.error.message) msg = errJson.error.message;
        } catch (_) { }
        return { ok: false, message: msg };
      }

      var blob = await resp.blob();
      var fileName = parseFileNameFromHeader(resp.headers.get("content-disposition"), "kiot-backup.tar.gz");
      var blobUrl = URL.createObjectURL(blob);
      var a = document.createElement("a");
      a.href = blobUrl;
      a.download = fileName;
      document.body.appendChild(a);
      a.click();
      a.remove();
      setTimeout(function () { URL.revokeObjectURL(blobUrl); }, 2000);
      return { ok: true, message: fileName };
    } catch (_) {
      return { ok: false, message: "Lỗi kết nối khi tải bản sao lưu." };
    }
  }

  async function uploadRestoreWithCsrf(inputId, formId, url) {
    try {
      var inp = document.getElementById(inputId);
      var file = inp && inp.files && inp.files.length > 0 ? inp.files[0] : null;
      if (!file) return { ok: false, message: "Vui lòng chọn tệp sao lưu (.tar.gz)." };

      var token = getAntiforgeryToken(formId);
      var fd = new FormData();
      if (token) fd.append("__RequestVerificationToken", token);
      fd.append("file", file);

      var resp = await fetch(url, { method: "POST", body: fd, credentials: "same-origin" });
      var payload = null;
      try { payload = await resp.json(); } catch (_) { }
      if (!resp.ok || !payload || !payload.success) {
        var msg = (payload && payload.error && payload.error.message)
          ? payload.error.message
          : "Khôi phục dữ liệu thất bại (HTTP " + resp.status + ").";
        return { ok: false, message: msg };
      }
      return { ok: true, message: (payload.data && payload.data.message) ? payload.data.message : "Đã khôi phục dữ liệu thành công." };
    } catch (_) {
      return { ok: false, message: "Lỗi kết nối trong quá trình tải lên bản sao lưu." };
    } finally {
      clearFileInput(inputId);
    }
  }

  return {
    registerGlobalShortcuts: registerGlobalShortcuts,
    clearEscapeHandler: clearEscapeHandler,
    printWithPageSize: printWithPageSize,
    focusById: focusById,
    focusAndScroll: focusAndScroll,
    saveSessionDraft: saveSessionDraft,
    loadSessionDraft: loadSessionDraft,
    removeSessionDraft: removeSessionDraft,
    clearFileInput: clearFileInput,
    downloadBackupWithCsrf: downloadBackupWithCsrf,
    uploadRestoreWithCsrf: uploadRestoreWithCsrf
  };
})();
