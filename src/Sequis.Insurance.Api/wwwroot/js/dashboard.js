/* ==========================================================================
   dashboard.js - public dashboard: summary counters + paginated, filterable,
   sortable applications table. Every value comes from the API.
   ========================================================================== */

(function () {
  "use strict";

  const { Api, UI } = window;

  const els = {
    rows: document.getElementById("rows"),
    tableState: document.getElementById("tableState"),
    tableMeta: document.getElementById("tableMeta"),
    pager: document.getElementById("pager"),
    pagerInfo: document.getElementById("pagerInfo"),
    pagerControls: document.getElementById("pagerControls"),
    statusFilter: document.getElementById("statusFilter"),
    pageSize: document.getElementById("pageSize"),
    sortBtn: document.getElementById("sortBtn"),
    sortArrow: document.getElementById("sortArrow"),
    refreshBtn: document.getElementById("refreshBtn"),
    refreshIcon: document.getElementById("refreshIcon"),
    lastUpdated: document.getElementById("lastUpdated"),
    summaryGrid: document.getElementById("summaryGrid"),
  };

  const params = UI.queryParams();

  const state = {
    page: Math.max(1, Number(params.get("page")) || 1),
    pageSize: [10, 25, 50, 100].includes(Number(params.get("pageSize")))
      ? Number(params.get("pageSize"))
      : 10,
    status: ["Submitted", "Underwriting", "Approved", "Rejected"].includes(params.get("status"))
      ? params.get("status")
      : "",
    sort: params.get("sort") === "createdAt asc" ? "createdAt asc" : "createdAt desc",
    loading: false,
    requestId: 0,
  };

  /* ------------------------------------------------------------- summary */

  async function loadSummary() {
    try {
      const summary = await Api.dashboard.summary();
      setStat("total", summary.totalApplications);
      setStat("submitted", summary.submitted);
      setStat("underwriting", summary.underwriting);
      setStat("approved", summary.approved);
      setStat("rejected", summary.rejected);
    } catch (error) {
      ["total", "submitted", "underwriting", "approved", "rejected"].forEach((key) =>
        setStat(key, "—")
      );
      UI.toast(`Could not load summary: ${error.message}`, "error");
    }
  }

  function setStat(key, value) {
    const node = els.summaryGrid.querySelector(`[data-stat="${key}"]`);
    if (!node) return;
    node.textContent = typeof value === "number" ? UI.formatNumber(value) : value;
  }

  /* --------------------------------------------------------------- table */

  function showLoading() {
    els.tableState.classList.add("hidden");
    els.pager.classList.remove("hidden");
    els.rows.innerHTML = UI.loadingRows(7, state.pageSize > 10 ? 10 : 6);
    els.tableMeta.textContent = "Loading applications…";
  }

  function showError(message, retry) {
    els.rows.innerHTML = "";
    els.pager.classList.add("hidden");
    els.tableState.classList.remove("hidden");
    els.tableState.innerHTML = UI.stateBlock({
      kind: "error",
      icon: "⚠",
      title: "Unable to load applications",
      text: message,
      actionLabel: "Try again",
      actionId: "retryBtn",
    });
    const btn = document.getElementById("retryBtn");
    if (btn) btn.addEventListener("click", retry);
  }

  function showEmpty() {
    els.rows.innerHTML = "";
    els.pager.classList.add("hidden");
    els.tableState.classList.remove("hidden");

    const filtered = Boolean(state.status);
    const outOfRange = state.page > 1;

    const title = outOfRange
      ? "No applications on this page"
      : filtered
        ? `No ${state.status} applications`
        : "No applications yet";
    const text = outOfRange
      ? "You have navigated past the last page of results."
      : filtered
        ? "There are no applications with this status. Try a different filter."
        : "Once applications are submitted they will appear here.";

    els.tableState.innerHTML = UI.stateBlock({
      kind: "empty",
      icon: "◍",
      title,
      text,
      actionLabel: outOfRange ? "Go to first page" : filtered ? "Clear filter" : null,
      actionId: "emptyAction",
    });

    const btn = document.getElementById("emptyAction");
    if (btn) {
      btn.addEventListener("click", () => {
        if (outOfRange) {
          state.page = 1;
        } else {
          state.status = "";
          state.page = 1;
          els.statusFilter.value = "";
        }
        syncUrl();
        loadTable();
      });
    }
  }

  function renderRows(items) {
    els.tableState.classList.add("hidden");
    els.pager.classList.remove("hidden");

    els.rows.innerHTML = items
      .map((item) => {
        const detailHref = `/application.html?id=${encodeURIComponent(item.id)}`;
        return `
          <tr>
            <td><span class="app-no">${UI.escapeHtml(item.applicationNumber)}</span></td>
            <td><span class="customer">${UI.escapeHtml(item.customerName)}</span></td>
            <td><span class="product">${UI.escapeHtml(item.productCode)}</span></td>
            <td class="num">${UI.formatCurrency(item.premium)}</td>
            <td>${UI.statusBadge(item.status)}</td>
            <td class="date" title="${UI.escapeHtml(item.createdAt)}">${UI.formatDateTime(item.createdAt)}</td>
            <td style="text-align:right">
              <a class="btn btn-ghost btn-sm" href="${detailHref}">View</a>
            </td>
          </tr>`;
      })
      .join("");
  }

  function renderPager(result) {
    const { page, pageSize, totalItems, totalPages } = result;

    if (totalItems === 0) {
      els.pagerInfo.textContent = "No records";
      els.pagerControls.innerHTML = "";
      return;
    }

    const from = (page - 1) * pageSize + 1;
    const to = Math.min(page * pageSize, totalItems);
    els.pagerInfo.innerHTML = `Showing <strong>${UI.formatNumber(from)}–${UI.formatNumber(to)}</strong> of <strong>${UI.formatNumber(totalItems)}</strong> applications`;

    const buttons = [];
    buttons.push(
      `<button type="button" class="page-btn" data-page="${page - 1}" ${page <= 1 ? "disabled" : ""} aria-label="Previous page">‹</button>`
    );

    UI.pageNumbers(page, Math.max(1, totalPages)).forEach((entry) => {
      if (entry === "…") {
        buttons.push('<span class="page-ellipsis">…</span>');
      } else {
        buttons.push(
          `<button type="button" class="page-btn ${entry === page ? "is-current" : ""}" data-page="${entry}" ${entry === page ? 'aria-current="page"' : ""}>${entry}</button>`
        );
      }
    });

    buttons.push(
      `<button type="button" class="page-btn" data-page="${page + 1}" ${page >= totalPages ? "disabled" : ""} aria-label="Next page">›</button>`
    );

    els.pagerControls.innerHTML = buttons.join("");
  }

  async function loadTable() {
    const requestId = ++state.requestId;
    state.loading = true;
    showLoading();

    try {
      const result = await Api.dashboard.list({
        page: state.page,
        pageSize: state.pageSize,
        status: state.status || undefined,
        sort: state.sort,
      });

      if (requestId !== state.requestId) return; // a newer request superseded this one

      if (!result.data || result.data.length === 0) {
        showEmpty();
        els.tableMeta.textContent = state.status
          ? `0 results for status “${state.status}”`
          : "0 results";
        renderPager(result);
        return;
      }

      renderRows(result.data);
      renderPager(result);

      const from = (result.page - 1) * result.pageSize + 1;
      const to = Math.min(result.page * result.pageSize, result.totalItems);
      els.tableMeta.textContent = state.status
        ? `${UI.formatNumber(result.totalItems)} ${state.status.toLowerCase()} applications · showing ${from}–${to}`
        : `${UI.formatNumber(result.totalItems)} applications · showing ${from}–${to}`;
    } catch (error) {
      if (requestId !== state.requestId) return;
      showError(error.message, loadTable);
      els.tableMeta.textContent = "Failed to load";
    } finally {
      if (requestId === state.requestId) state.loading = false;
    }
  }

  /* ----------------------------------------------------------- behaviour */

  function syncUrl() {
    UI.setQueryParams({
      page: state.page > 1 ? state.page : "",
      pageSize: state.pageSize !== 10 ? state.pageSize : "",
      status: state.status,
      sort: state.sort === "createdAt asc" ? "createdAt asc" : "",
    });
  }

  function applySortIndicator() {
    const ascending = state.sort === "createdAt asc";
    els.sortArrow.textContent = ascending ? "↑" : "↓";
    els.sortBtn.classList.add("is-active");
    els.sortBtn.setAttribute("aria-label", ascending ? "Sorted by created date ascending" : "Sorted by created date descending");
  }

  els.statusFilter.addEventListener("change", () => {
    state.status = els.statusFilter.value;
    state.page = 1;
    syncUrl();
    loadTable();
  });

  els.pageSize.addEventListener("change", () => {
    state.pageSize = Number(els.pageSize.value);
    state.page = 1;
    syncUrl();
    loadTable();
  });

  els.sortBtn.addEventListener("click", () => {
    state.sort = state.sort === "createdAt desc" ? "createdAt asc" : "createdAt desc";
    state.page = 1;
    applySortIndicator();
    syncUrl();
    loadTable();
  });

  els.pagerControls.addEventListener("click", (event) => {
    const button = event.target.closest("[data-page]");
    if (!button || button.disabled) return;
    const target = Number(button.dataset.page);
    if (!Number.isFinite(target) || target < 1 || target === state.page) return;
    state.page = target;
    syncUrl();
    loadTable();
    document.querySelector(".card").scrollIntoView({ behavior: "smooth", block: "start" });
  });

  els.refreshBtn.addEventListener("click", async () => {
    els.refreshBtn.disabled = true;
    els.refreshIcon.style.display = "inline-block";
    els.refreshIcon.classList.add("spinner", "is-dark");
    await Promise.all([loadSummary(), loadTable()]);
    els.refreshIcon.classList.remove("spinner", "is-dark");
    els.refreshBtn.disabled = false;
  });

  /* ---------------------------------------------------------------- init */

  function init() {
    UI.mountShell({ active: "dashboard" });

    els.statusFilter.value = state.status;
    els.pageSize.value = String(state.pageSize);
    applySortIndicator();

    loadSummary();
    loadTable();

    els.lastUpdated.textContent = "Updated just now";
    setInterval(() => {
      const stamp = new Date();
      els.lastUpdated.textContent = `Updated ${stamp.toLocaleTimeString("en-GB", { hour12: false })}`;
    }, 60000);
  }

  init();
})();
