/* ==========================================================================
   kiot-interop.js — Minimal Browser Interop (Print, Shortcuts, Session Draft)
   ========================================================================== */
window.kiotInterop = (function () {
  "use strict";

  var shortcutsBound = false;
  var escapeDotNetRef = null;
  var currentSearchInputId = "kiot-global-search-input";
  var navHoverTimers = new WeakMap();

  function clearAllNavHover() {
    document.querySelectorAll(".kiot-nav-item.hover-open").forEach(function (el) {
      var t = navHoverTimers.get(el);
      if (t) {
        clearTimeout(t);
        navHoverTimers.delete(el);
      }
      el.classList.remove("hover-open");
    });
  }

  function bindNavHoverMenus() {
    document.querySelectorAll(".kiot-nav-item[data-dropdown]").forEach(function (item) {
      if (item.dataset.hoverBound === "1") return;
      item.dataset.hoverBound = "1";

      item.addEventListener("mouseenter", function () {
        document.querySelectorAll(".kiot-nav-item.hover-open").forEach(function (other) {
          if (other !== item) {
            var ot = navHoverTimers.get(other);
            if (ot) {
              clearTimeout(ot);
              navHoverTimers.delete(other);
            }
            other.classList.remove("hover-open");
          }
        });

        var timer = navHoverTimers.get(item);
        if (timer) {
          clearTimeout(timer);
          navHoverTimers.delete(item);
        }
        item.classList.add("hover-open");
      });

      item.addEventListener("mouseleave", function () {
        var prev = navHoverTimers.get(item);
        if (prev) clearTimeout(prev);
        var timer = setTimeout(function () {
          item.classList.remove("hover-open");
          navHoverTimers.delete(item);
        }, 500);
        navHoverTimers.set(item, timer);
      });

      item.querySelectorAll(".kiot-dropdown-item").forEach(function (link) {
        link.addEventListener("click", function () {
          clearAllNavHover();
        });
      });
    });
  }

  var navActive = false;
  var navOverlayTimer = null;
  var navSafetyTimer = null;
  var navHideTimer = null;
  var navEventsBound = false;
  var lastKnownPath = window.location.pathname + window.location.search;

  function getNavEls() {
    return {
      bar: document.getElementById("kiot-nav-progress"),
      overlay: document.getElementById("kiot-nav-overlay")
    };
  }

  function startNavLoader() {
    if (navHideTimer) {
      clearTimeout(navHideTimer);
      navHideTimer = null;
    }

    var els = getNavEls();
    if (!els.bar) return;

    if (!navActive) {
      navActive = true;
      els.bar.classList.remove("finishing");
      void els.bar.offsetWidth;
      els.bar.classList.add("active");

      if (els.overlay && !navOverlayTimer) {
        navOverlayTimer = setTimeout(function () {
          navOverlayTimer = null;
          if (navActive && els.overlay) {
            els.overlay.classList.add("open");
          }
        }, 100);
      }
    }

    if (navSafetyTimer) clearTimeout(navSafetyTimer);
    navSafetyTimer = setTimeout(function () {
      finishNavLoader();
    }, 8000);
  }

  function finishNavLoader() {
    lastKnownPath = window.location.pathname + window.location.search;
    if (navOverlayTimer) {
      clearTimeout(navOverlayTimer);
      navOverlayTimer = null;
    }
    if (navSafetyTimer) {
      clearTimeout(navSafetyTimer);
      navSafetyTimer = null;
    }

    var els = getNavEls();
    if (els.overlay) {
      els.overlay.classList.remove("open");
    }
    if (!navActive || !els.bar) {
      navActive = false;
      return;
    }

    navActive = false;
    els.bar.classList.remove("active");
    els.bar.classList.add("finishing");
    if (navHideTimer) clearTimeout(navHideTimer);
    navHideTimer = setTimeout(function () {
      navHideTimer = null;
      if (!navActive && els.bar) {
        els.bar.classList.remove("finishing");
      }
    }, 220);
  }

  function bindNavTransitionEvents() {
    if (navEventsBound) return;
    navEventsBound = true;

    document.addEventListener("click", function (e) {
      if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
      var target = e.target;
      if (!target || !target.closest) return;
      var anchor = target.closest("a[href]");
      if (!anchor) return;
      if (anchor.hasAttribute("download")) return;
      var tgt = anchor.getAttribute("target");
      if (tgt && tgt.toLowerCase() !== "_self") return;

      var hrefAttr = anchor.getAttribute("href");
      if (!hrefAttr || hrefAttr.charAt(0) === "#" || /^(mailto:|tel:|javascript:)/i.test(hrefAttr)) return;

      var url;
      try {
        url = new URL(anchor.href, window.location.href);
      } catch (_) {
        return;
      }

      if (url.origin !== window.location.origin) return;
      if (url.pathname.indexOf("/api/") === 0 || url.pathname.indexOf("/auth/") === 0) return;

      var nextPath = url.pathname + url.search;
      var curPath = window.location.pathname + window.location.search;
      if (nextPath === curPath) return;

      startNavLoader();
    }, true);

    window.addEventListener("popstate", function () {
      var curPath = window.location.pathname + window.location.search;
      if (curPath !== lastKnownPath) {
        lastKnownPath = curPath;
        startNavLoader();
      }
    });
  }

  bindNavTransitionEvents();

  function registerGlobalShortcuts(searchInputId, dotNetRef) {
    if (searchInputId) currentSearchInputId = searchInputId;
    escapeDotNetRef = dotNetRef || null;
    bindNavHoverMenus();
    bindNavTransitionEvents();
    if (shortcutsBound) return;
    shortcutsBound = true;

    document.addEventListener("click", function (e) {
      if (!e.target || !e.target.closest || !e.target.closest(".kiot-nav-item")) {
        clearAllNavHover();
      }
    });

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
        clearAllNavHover();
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

  function printGuide() {
    var existing = document.getElementById("kiot-dynamic-page-style");
    if (existing) existing.remove();

    var style = document.createElement("style");
    style.id = "kiot-dynamic-page-style";
    style.textContent = "@page { size: A4 portrait; margin: 10mm; }";
    document.head.appendChild(style);

    document.body.classList.remove("kiot-printing");
    document.body.classList.add("kiot-printing-guide");

    var cleanup = function () {
      document.body.classList.remove("kiot-printing-guide");
      window.removeEventListener("afterprint", cleanup);
    };
    window.addEventListener("afterprint", cleanup);
    window.print();
    setTimeout(cleanup, 1500);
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

  function scrollToElement(elementId) {
    var el = document.getElementById(elementId);
    if (!el) return;
    try {
      el.scrollIntoView({ behavior: "smooth", block: "start" });
    } catch (_) { }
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

  function loadLocalStorage(key) {
    try {
      return localStorage.getItem(key);
    } catch (_) {
      return null;
    }
  }

  function saveLocalStorage(key, value) {
    try {
      localStorage.setItem(key, value);
    } catch (_) { }
  }

  var guideDotNetRef = null;
  var guideScrollBound = false;
  var guideRafPending = false;
  var guideLastActiveId = null;

  function syncGuideActiveOnScroll() {
    guideRafPending = false;
    if (!guideDotNetRef) return;
    var cards = document.querySelectorAll(".guide-section-card[data-section-id]");
    if (!cards || cards.length === 0) return;

    var hdr = document.querySelector(".kiot-header");
    var toc = document.getElementById("guide-toc-aside");
    var headerH = hdr ? hdr.offsetHeight : 64;
    var tocH = (toc && window.innerWidth <= 960) ? toc.offsetHeight : 0;
    var triggerY = headerH + tocH + 110;

    var activeId = cards[0].getAttribute("data-section-id");
    var doc = document.documentElement;
    var atBottom = (window.innerHeight + window.scrollY) >= (doc.scrollHeight - 28);
    if (atBottom) {
      activeId = cards[cards.length - 1].getAttribute("data-section-id");
    } else {
      for (var i = 0; i < cards.length; i++) {
        var rect = cards[i].getBoundingClientRect();
        if (rect.top <= triggerY) {
          activeId = cards[i].getAttribute("data-section-id");
        }
      }
    }

    if (activeId && activeId !== guideLastActiveId) {
      guideLastActiveId = activeId;
      var tocList = document.getElementById("guide-toc-list");
      var btn = document.getElementById("guide-toc-btn-" + activeId);
      if (tocList && btn && window.innerWidth <= 960) {
        var targetLeft = btn.offsetLeft - (tocList.clientWidth / 2) + (btn.offsetWidth / 2);
        try {
          tocList.scrollTo({ left: Math.max(0, targetLeft), behavior: "smooth" });
        } catch (_) {
          tocList.scrollLeft = Math.max(0, targetLeft);
        }
      }
      guideDotNetRef.invokeMethodAsync("OnScrollActiveSectionChanged", activeId).catch(function () { });
    }
  }

  function onGuideScrollOrResize() {
    if (!guideDotNetRef || guideRafPending) return;
    guideRafPending = true;
    window.requestAnimationFrame(syncGuideActiveOnScroll);
  }

  function registerGuideScrollspy(dotNetRef) {
    guideDotNetRef = dotNetRef || null;
    guideLastActiveId = null;
    if (!guideScrollBound) {
      guideScrollBound = true;
      window.addEventListener("scroll", onGuideScrollOrResize, { passive: true });
      window.addEventListener("resize", onGuideScrollOrResize, { passive: true });
    }
    window.requestAnimationFrame(syncGuideActiveOnScroll);
  }

  function unregisterGuideScrollspy() {
    guideDotNetRef = null;
    guideLastActiveId = null;
  }

  return {
    registerGlobalShortcuts: registerGlobalShortcuts,
    clearEscapeHandler: clearEscapeHandler,
    clearAllNavHover: clearAllNavHover,
    startNavLoader: startNavLoader,
    finishNavLoader: finishNavLoader,
    printWithPageSize: printWithPageSize,
    printGuide: printGuide,
    focusById: focusById,
    focusAndScroll: focusAndScroll,
    scrollToElement: scrollToElement,
    registerGuideScrollspy: registerGuideScrollspy,
    unregisterGuideScrollspy: unregisterGuideScrollspy,
    saveSessionDraft: saveSessionDraft,
    loadSessionDraft: loadSessionDraft,
    removeSessionDraft: removeSessionDraft,
    loadLocalStorage: loadLocalStorage,
    saveLocalStorage: saveLocalStorage,
    clearFileInput: clearFileInput,
    downloadBackupWithCsrf: downloadBackupWithCsrf,
    uploadRestoreWithCsrf: uploadRestoreWithCsrf
  };
})();
