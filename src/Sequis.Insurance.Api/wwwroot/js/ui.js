/* ==========================================================================
   ui.js - shared presentation helpers: shell/nav, toasts, modals, formatting
   and the loading / error / empty state renderers used by every page.
   ========================================================================== */

(function (global) {
  "use strict";

  const STATUS_META = {
    Submitted: { label: "Submitted", className: "badge-submitted" },
    Underwriting: { label: "Underwriting", className: "badge-underwriting" },
    Approved: { label: "Approved", className: "badge-approved" },
    Rejected: { label: "Rejected", className: "badge-rejected" },
  };

  const STATUS_ORDER = ["Submitted", "Underwriting", "Approved", "Rejected"];

  /* ---------------------------------------------------------- formatting */

  const currencyFormatter = new Intl.NumberFormat("id-ID", {
    style: "currency",
    currency: "IDR",
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  });

  function escapeHtml(value) {
    if (value === null || value === undefined) return "";
    return String(value)
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;")
      .replace(/'/g, "&#39;");
  }

  function formatCurrency(value) {
    const number = Number(value);
    if (Number.isNaN(number)) return "-";
    return currencyFormatter.format(number);
  }

  function formatNumber(value) {
    return new Intl.NumberFormat("id-ID").format(Number(value) || 0);
  }

  /** ISO-8601 UTC from the API -> readable local date-time. */
  function formatDateTime(iso) {
    if (!iso) return "-";
    const date = new Date(iso);
    if (Number.isNaN(date.getTime())) return "-";
    return new Intl.DateTimeFormat("en-GB", {
      day: "2-digit",
      month: "short",
      year: "numeric",
      hour: "2-digit",
      minute: "2-digit",
      hour12: false,
    }).format(date);
  }

  function formatDate(iso) {
    if (!iso) return "-";
    const date = new Date(iso);
    if (Number.isNaN(date.getTime())) return "-";
    return new Intl.DateTimeFormat("en-GB", {
      day: "2-digit",
      month: "short",
      year: "numeric",
    }).format(date);
  }

  function formatBytes(bytes) {
    const value = Number(bytes) || 0;
    if (value < 1024) return `${value} B`;
    if (value < 1024 * 1024) return `${(value / 1024).toFixed(1)} KB`;
    return `${(value / (1024 * 1024)).toFixed(2)} MB`;
  }

  function statusBadge(status) {
    const meta = STATUS_META[status] || {
      label: status || "Unknown",
      className: "badge-submitted",
    };
    return `<span class="badge ${meta.className}">${escapeHtml(meta.label)}</span>`;
  }

  /* -------------------------------------------------------------- toasts */

  function toastStack() {
    let stack = document.querySelector(".toast-stack");
    if (!stack) {
      stack = document.createElement("div");
      stack.className = "toast-stack";
      stack.setAttribute("role", "status");
      stack.setAttribute("aria-live", "polite");
      document.body.appendChild(stack);
    }
    return stack;
  }

  function toast(message, kind = "info", timeout = 4200) {
    const stack = toastStack();
    const el = document.createElement("div");
    el.className = `toast is-${kind}`;
    const icon = kind === "error" ? "!" : kind === "success" ? "✓" : "i";
    el.innerHTML = `<span class="toast-icon">${icon}</span><span>${escapeHtml(message)}</span>`;
    stack.appendChild(el);
    global.setTimeout(() => {
      el.style.transition = "opacity .2s ease, transform .2s ease";
      el.style.opacity = "0";
      el.style.transform = "translateY(6px)";
      global.setTimeout(() => el.remove(), 220);
    }, timeout);
  }

  /* --------------------------------------------------------------- modal */

  /**
   * Opens a modal. Returns a promise resolving to the value passed to
   * `close(value)`; resolves to null when dismissed.
   */
  function modal({ title, body, confirmLabel = "Confirm", cancelLabel = "Cancel", danger = false, onConfirm }) {
    return new Promise((resolve) => {
      const backdrop = document.createElement("div");
      backdrop.className = "modal-backdrop";
      backdrop.innerHTML = `
        <div class="modal" role="dialog" aria-modal="true" aria-label="${escapeHtml(title)}">
          <div class="modal-head">
            <h3 class="card-title">${escapeHtml(title)}</h3>
            <button type="button" class="btn btn-subtle btn-icon" data-close aria-label="Close">✕</button>
          </div>
          <div class="modal-body">${body}</div>
          <div class="modal-foot">
            <button type="button" class="btn btn-ghost" data-close>${escapeHtml(cancelLabel)}</button>
            <button type="button" class="btn ${danger ? "btn-danger" : "btn-primary"}" data-confirm>
              ${escapeHtml(confirmLabel)}
            </button>
          </div>
        </div>`;

      const close = (value) => {
        document.removeEventListener("keydown", onKey);
        backdrop.remove();
        resolve(value);
      };

      const onKey = (event) => {
        if (event.key === "Escape") close(null);
      };

      backdrop.addEventListener("click", (event) => {
        if (event.target === backdrop) close(null);
        if (event.target.closest("[data-close]")) close(null);
      });

      backdrop.querySelector("[data-confirm]").addEventListener("click", async (event) => {
        const button = event.currentTarget;
        if (onConfirm) {
          button.disabled = true;
          try {
            const result = await onConfirm(backdrop);
            if (result !== false) close(result ?? true);
          } catch (error) {
            toast(error.message || "Action failed.", "error");
          } finally {
            button.disabled = false;
          }
        } else {
          close(true);
        }
      });

      document.addEventListener("keydown", onKey);
      document.body.appendChild(backdrop);

      const focusable = backdrop.querySelector("input, select, textarea, [data-confirm]");
      if (focusable) focusable.focus();
    });
  }

  function confirmDialog({ title, message, confirmLabel = "Delete", danger = true }) {
    return modal({
      title,
      body: `<p class="text-sm" style="color:var(--ink-600)">${escapeHtml(message)}</p>`,
      confirmLabel,
      danger,
    }).then((result) => result === true);
  }

  /* --------------------------------------------------------------- shell */

  const NAV = [
    { href: "/index.html", label: "Dashboard", key: "dashboard" },
    { href: "/applications.html", label: "Applications", key: "applications", auth: true },
    { href: "/swagger", label: "API Docs", key: "docs", external: true },
  ];

  /**
   * Renders the sticky header + footer around the page content.
   * @param {{active?: string, requireAuth?: boolean}} options
   */
  function mountShell({ active = "", requireAuth = false } = {}) {
    const session = global.Api.Session;
    const user = session.user;

    if (requireAuth && !session.isAuthenticated()) {
      const target = encodeURIComponent(location.pathname + location.search);
      location.replace(`/login.html?redirect=${target}`);
      return null;
    }

    const links = NAV.filter((item) => !item.auth || session.isAuthenticated())
      .map((item) => {
        const cls = `nav-link${item.key === active ? " is-active" : ""}`;
        const attrs = item.external ? ' target="_blank" rel="noopener"' : "";
        return `<a class="${cls}" href="${item.href}"${attrs}>${item.label}</a>`;
      })
      .join("");

    const actions = session.isAuthenticated()
      ? `<span class="user-chip" title="${escapeHtml(user?.role || "")}">
           <span class="avatar">${escapeHtml((user?.username || "?").slice(0, 1))}</span>
           <span class="name">${escapeHtml(user?.username || "signed in")}</span>
         </span>
         <button type="button" class="btn btn-ghost btn-sm" id="logoutBtn">Sign out</button>`
      : `<a class="btn btn-ghost btn-sm" href="/login.html">Sign in</a>
         <a class="btn btn-primary btn-sm" href="/login.html?mode=register">Create account</a>`;

    const header = document.createElement("header");
    header.className = "topbar";
    header.innerHTML = `
      <div class="topbar-inner">
        <a class="brand" href="/index.html">
          <span class="brand-mark">S</span>
          <span>Sequis Insurance<span class="brand-sub">Application Management</span></span>
        </a>
        <nav class="nav" aria-label="Main">${links}</nav>
        <div class="nav-actions">${actions}</div>
      </div>`;

    const footer = document.createElement("footer");
    footer.className = "footer";
    footer.innerHTML = `
      <div class="footer-inner">
        <span>Sequis Insurance Application Management API · ASP.NET Core 8 · PostgreSQL</span>
        <span>Data shown comes live from the REST API — nothing is hardcoded.</span>
      </div>`;

    const shell = document.querySelector(".app-shell");
    if (shell) {
      shell.prepend(header);
      shell.appendChild(footer);
    }

    const logoutBtn = header.querySelector("#logoutBtn");
    if (logoutBtn) {
      logoutBtn.addEventListener("click", async () => {
        logoutBtn.disabled = true;
        await global.Api.auth.logout();
        location.href = "/index.html";
      });
    }

    return { header, footer, user };
  }

  /* --------------------------------------------------------------- states */

  function loadingRows(columns, rows = 6) {
    let html = "";
    for (let i = 0; i < rows; i += 1) {
      html += "<tr>";
      for (let c = 0; c < columns; c += 1) {
        html += `<td><div class="skeleton sk-line ${c === 0 ? "w60" : "w80"}"></div></td>`;
      }
      html += "</tr>";
    }
    return html;
  }

  function stateBlock({ kind = "empty", icon = "◍", title, text, actionLabel, actionId }) {
    const action = actionLabel
      ? `<button type="button" class="btn ${kind === "error" ? "btn-ghost" : "btn-primary"}" id="${actionId || "stateAction"}">${escapeHtml(actionLabel)}</button>`
      : "";
    return `
      <div class="state ${kind === "error" ? "is-error" : ""}">
        <div class="state-icon">${icon}</div>
        <p class="state-title">${escapeHtml(title)}</p>
        <p class="state-text">${escapeHtml(text || "")}</p>
        ${action}
      </div>`;
  }

  /* ------------------------------------------------------------ utilities */

  function debounce(fn, wait = 300) {
    let timer;
    return (...args) => {
      global.clearTimeout(timer);
      timer = global.setTimeout(() => fn(...args), wait);
    };
  }

  function queryParams() {
    return new URLSearchParams(location.search);
  }

  function setQueryParams(values) {
    const params = new URLSearchParams(location.search);
    Object.entries(values).forEach(([key, value]) => {
      if (value === null || value === undefined || value === "") params.delete(key);
      else params.set(key, value);
    });
    const qs = params.toString();
    history.replaceState(null, "", `${location.pathname}${qs ? `?${qs}` : ""}`);
  }

  /** Builds page numbers with ellipsis, e.g. 1 … 4 5 6 … 20 */
  function pageNumbers(current, total) {
    if (total <= 7) return Array.from({ length: total }, (_, i) => i + 1);
    const pages = new Set([1, total, current, current - 1, current + 1]);
    if (current <= 3) [2, 3, 4].forEach((p) => pages.add(p));
    if (current >= total - 2) [total - 1, total - 2, total - 3].forEach((p) => pages.add(p));
    const sorted = [...pages].filter((p) => p >= 1 && p <= total).sort((a, b) => a - b);
    const result = [];
    sorted.forEach((page, index) => {
      if (index > 0 && page - sorted[index - 1] > 1) result.push("…");
      result.push(page);
    });
    return result;
  }

  global.UI = {
    STATUS_META,
    STATUS_ORDER,
    escapeHtml,
    formatCurrency,
    formatNumber,
    formatDateTime,
    formatDate,
    formatBytes,
    statusBadge,
    toast,
    modal,
    confirmDialog,
    mountShell,
    loadingRows,
    stateBlock,
    debounce,
    queryParams,
    setQueryParams,
    pageNumbers,
  };
})(window);
