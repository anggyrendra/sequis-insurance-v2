/* ==========================================================================
   applications.js - authenticated CRUD for insurance applications.
   ========================================================================== */

(function () {
  "use strict";

  const { Api, UI } = window;

  const shell = UI.mountShell({ active: "applications", requireAuth: true });
  if (!shell) return;

  const els = {
    rows: document.getElementById("rows"),
    tableState: document.getElementById("tableState"),
    tableMeta: document.getElementById("tableMeta"),
    pager: document.getElementById("pager"),
    pagerInfo: document.getElementById("pagerInfo"),
    pagerControls: document.getElementById("pagerControls"),
    statusFilter: document.getElementById("statusFilter"),
    pageSize: document.getElementById("pageSize"),
    search: document.getElementById("search"),
    sortBtn: document.getElementById("sortBtn"),
    sortArrow: document.getElementById("sortArrow"),
    newBtn: document.getElementById("newBtn"),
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
    search: params.get("search") || "",
    sort: params.get("sort") === "createdAt asc" ? "createdAt asc" : "createdAt desc",
    requestId: 0,
  };

  const ALLOWED_TRANSITIONS = {
    Submitted: ["Underwriting", "Rejected"],
    Underwriting: ["Approved", "Rejected"],
    Approved: [],
    Rejected: [],
  };

  /* --------------------------------------------------------------- table */

  function showLoading() {
    els.tableState.classList.add("hidden");
    els.pager.classList.remove("hidden");
    els.rows.innerHTML = UI.loadingRows(7, 6);
    els.tableMeta.textContent = "Loading applications…";
  }

  function showError(message) {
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
    document.getElementById("retryBtn").addEventListener("click", loadTable);
  }

  function showEmpty() {
    els.rows.innerHTML = "";
    els.pager.classList.add("hidden");
    els.tableState.classList.remove("hidden");
    const filtered = Boolean(state.status || state.search);
    els.tableState.innerHTML = UI.stateBlock({
      kind: "empty",
      icon: "◍",
      title: filtered ? "No matching applications" : "No applications yet",
      text: filtered
        ? "Nothing matches the current search and filter. Try widening your criteria."
        : "Create your first insurance application to get started.",
      actionLabel: filtered ? "Reset filters" : "New application",
      actionId: "emptyAction",
    });
    document.getElementById("emptyAction").addEventListener("click", () => {
      if (filtered) {
        state.status = "";
        state.search = "";
        state.page = 1;
        els.statusFilter.value = "";
        els.search.value = "";
        syncUrl();
        loadTable();
      } else {
        openForm();
      }
    });
  }

  function renderRows(items) {
    els.tableState.classList.add("hidden");
    els.pager.classList.remove("hidden");

    els.rows.innerHTML = items
      .map(
        (item) => `
        <tr>
          <td><a class="app-no" href="/application.html?id=${encodeURIComponent(item.id)}">${UI.escapeHtml(item.applicationNumber)}</a></td>
          <td><span class="customer">${UI.escapeHtml(item.customerName)}</span></td>
          <td><span class="product">${UI.escapeHtml(item.productCode)}</span></td>
          <td class="num">${UI.formatCurrency(item.premium)}</td>
          <td>${UI.statusBadge(item.status)}</td>
          <td class="date" title="${UI.escapeHtml(item.createdAt)}">${UI.formatDateTime(item.createdAt)}</td>
          <td style="text-align:right;white-space:nowrap">
            <button type="button" class="btn btn-ghost btn-sm" data-action="edit" data-id="${item.id}">Edit</button>
            <button type="button" class="btn btn-danger btn-sm" data-action="delete" data-id="${item.id}"
                    data-number="${UI.escapeHtml(item.applicationNumber)}">Delete</button>
          </td>
        </tr>`
      )
      .join("");
  }

  function renderPager(result) {
    if (result.totalItems === 0) {
      els.pagerInfo.textContent = "No records";
      els.pagerControls.innerHTML = "";
      return;
    }

    const from = (result.page - 1) * result.pageSize + 1;
    const to = Math.min(result.page * result.pageSize, result.totalItems);
    els.pagerInfo.innerHTML = `Showing <strong>${UI.formatNumber(from)}–${UI.formatNumber(to)}</strong> of <strong>${UI.formatNumber(result.totalItems)}</strong>`;

    const buttons = [
      `<button type="button" class="page-btn" data-page="${result.page - 1}" ${result.page <= 1 ? "disabled" : ""} aria-label="Previous page">‹</button>`,
    ];

    UI.pageNumbers(result.page, Math.max(1, result.totalPages)).forEach((entry) => {
      if (entry === "…") {
        buttons.push('<span class="page-ellipsis">…</span>');
      } else {
        buttons.push(
          `<button type="button" class="page-btn ${entry === result.page ? "is-current" : ""}" data-page="${entry}">${entry}</button>`
        );
      }
    });

    buttons.push(
      `<button type="button" class="page-btn" data-page="${result.page + 1}" ${result.page >= result.totalPages ? "disabled" : ""} aria-label="Next page">›</button>`
    );

    els.pagerControls.innerHTML = buttons.join("");
  }

  async function loadTable() {
    const requestId = ++state.requestId;
    showLoading();

    try {
      const result = await Api.applications.list({
        page: state.page,
        pageSize: state.pageSize,
        status: state.status || undefined,
        search: state.search || undefined,
        sort: state.sort,
      });

      if (requestId !== state.requestId) return;

      if (!result.data || result.data.length === 0) {
        showEmpty();
        els.tableMeta.textContent = "0 results";
        renderPager(result);
        return;
      }

      renderRows(result.data);
      renderPager(result);
      const from = (result.page - 1) * result.pageSize + 1;
      const to = Math.min(result.page * result.pageSize, result.totalItems);
      els.tableMeta.textContent = `${UI.formatNumber(result.totalItems)} applications · showing ${from}–${to}`;
    } catch (error) {
      if (requestId !== state.requestId) return;
      if (error.status === 401) {
        location.replace(`/login.html?redirect=${encodeURIComponent(location.pathname)}`);
        return;
      }
      showError(error.message);
      els.tableMeta.textContent = "Failed to load";
    }
  }

  /* ---------------------------------------------------------------- form */

  function formBody(application) {
    const isEdit = Boolean(application);
    const currentStatus = application?.status || "Submitted";
    const nextStatuses = isEdit ? ALLOWED_TRANSITIONS[currentStatus] || [] : [];

    const statusField = isEdit
      ? `<div class="field span-2">
           <label class="label" for="fStatus">Status</label>
           <select class="select" id="fStatus">
             <option value="${currentStatus}">${currentStatus} (current)</option>
             ${nextStatuses
               .map((s) => `<option value="${s}">${s}</option>`)
               .join("")}
           </select>
           <p class="hint">
             ${
               nextStatuses.length
                 ? `Allowed next: ${nextStatuses.join(", ")}. Terminal statuses cannot be changed.`
                 : "This status is terminal and cannot be changed."
             }
           </p>
         </div>`
      : "";

    return `
      <form id="appForm" novalidate>
        <div class="alert alert-error hidden" id="formError" role="alert"></div>
        <div class="form-grid">
          <div class="field">
            <label class="label" for="fNumber">Application Number <span class="req">*</span></label>
            <input class="input" id="fNumber" maxlength="50" required
                   value="${UI.escapeHtml(application?.applicationNumber || "")}"
                   placeholder="APP-0001" />
            <p class="field-error hidden" data-error="applicationNumber"></p>
          </div>
          <div class="field">
            <label class="label" for="fProduct">Product Code <span class="req">*</span></label>
            <input class="input" id="fProduct" maxlength="50" required
                   value="${UI.escapeHtml(application?.productCode || "")}"
                   placeholder="LIFE-01" />
            <p class="field-error hidden" data-error="productCode"></p>
          </div>
          <div class="field span-2">
            <label class="label" for="fCustomer">Customer Name <span class="req">*</span></label>
            <input class="input" id="fCustomer" maxlength="200" required
                   value="${UI.escapeHtml(application?.customerName || "")}"
                   placeholder="Budi Santoso" />
            <p class="field-error hidden" data-error="customerName"></p>
          </div>
          <div class="field">
            <label class="label" for="fPremium">Premium <span class="req">*</span></label>
            <input class="input" id="fPremium" type="number" step="0.01" min="0.01" required
                   value="${application ? Number(application.premium).toFixed(2) : ""}"
                   placeholder="1500.00" />
            <p class="hint">Must be greater than 0, at most 2 decimal places.</p>
            <p class="field-error hidden" data-error="premium"></p>
          </div>
          ${statusField}
        </div>
      </form>`;
  }

  function collectForm(root) {
    const premiumRaw = root.querySelector("#fPremium").value.trim();
    const statusNode = root.querySelector("#fStatus");
    return {
      applicationNumber: root.querySelector("#fNumber").value.trim(),
      customerName: root.querySelector("#fCustomer").value.trim(),
      productCode: root.querySelector("#fProduct").value.trim(),
      premium: premiumRaw === "" ? null : Number(premiumRaw),
      status: statusNode ? statusNode.value : null,
    };
  }

  function validateLocally(payload) {
    const errors = {};
    if (!payload.applicationNumber) errors.applicationNumber = "Application number is required.";
    if (!payload.customerName) errors.customerName = "Customer name is required.";
    if (!payload.productCode) errors.productCode = "Product code is required.";
    if (payload.premium === null || Number.isNaN(payload.premium)) {
      errors.premium = "Premium is required.";
    } else if (payload.premium <= 0) {
      errors.premium = "Premium must be greater than 0.";
    } else if (Math.round(payload.premium * 100) !== Number((payload.premium * 100).toFixed(4))) {
      errors.premium = "Premium may have at most 2 decimal places.";
    }
    return errors;
  }

  function paintErrors(root, errors) {
    root.querySelectorAll("[data-error]").forEach((node) => {
      node.classList.add("hidden");
      node.textContent = "";
    });
    root.querySelectorAll('[aria-invalid="true"]').forEach((node) => node.removeAttribute("aria-invalid"));

    Object.entries(errors || {}).forEach(([field, messages]) => {
      const node = root.querySelector(`[data-error="${field}"]`);
      const text = Array.isArray(messages) ? messages.join(" ") : String(messages);
      if (node) {
        node.textContent = text;
        node.classList.remove("hidden");
        const input = node.parentElement.querySelector("input, select");
        if (input) input.setAttribute("aria-invalid", "true");
      }
    });
  }

  function openForm(application) {
    const isEdit = Boolean(application);

    UI.modal({
      title: isEdit ? `Edit ${application.applicationNumber}` : "New application",
      body: formBody(application),
      confirmLabel: isEdit ? "Save changes" : "Create application",
      onConfirm: async (backdrop) => {
        const form = backdrop.querySelector("#appForm");
        const errorBox = backdrop.querySelector("#formError");
        const payload = collectForm(form);

        const localErrors = validateLocally(payload);
        if (Object.keys(localErrors).length) {
          paintErrors(form, localErrors);
          return false;
        }

        errorBox.classList.add("hidden");

        try {
          if (isEdit) {
            const body = {
              applicationNumber: payload.applicationNumber,
              customerName: payload.customerName,
              productCode: payload.productCode,
              premium: payload.premium,
            };
            if (payload.status && payload.status !== application.status) body.status = payload.status;
            await Api.applications.update(application.id, body);
            UI.toast("Application updated.", "success");
          } else {
            await Api.applications.create({
              applicationNumber: payload.applicationNumber,
              customerName: payload.customerName,
              productCode: payload.productCode,
              premium: payload.premium,
            });
            UI.toast("Application created.", "success");
          }
          await loadTable();
          return true;
        } catch (error) {
          if (error.errors) {
            paintErrors(form, error.errors);
            return false;
          }
          errorBox.textContent =
            error.status === 409
              ? "That application number already exists."
              : error.message;
          errorBox.classList.remove("hidden");
          return false;
        }
      },
    });
  }

  async function deleteApplication(id, applicationNumber) {
    const ok = await UI.confirmDialog({
      title: "Delete application",
      message: `Delete ${applicationNumber}? This also removes its uploaded images and cannot be undone.`,
      confirmLabel: "Delete",
    });
    if (!ok) return;

    try {
      await Api.applications.remove(id);
      UI.toast(`${applicationNumber} deleted.`, "success");
      if (els.rows.children.length === 1 && state.page > 1) state.page -= 1;
      await loadTable();
    } catch (error) {
      UI.toast(error.message, "error");
    }
  }

  /* ----------------------------------------------------------- behaviour */

  function syncUrl() {
    UI.setQueryParams({
      page: state.page > 1 ? state.page : "",
      pageSize: state.pageSize !== 10 ? state.pageSize : "",
      status: state.status,
      search: state.search,
      sort: state.sort === "createdAt asc" ? "createdAt asc" : "",
    });
  }

  function applySortIndicator() {
    const ascending = state.sort === "createdAt asc";
    els.sortArrow.textContent = ascending ? "↑" : "↓";
  }

  els.rows.addEventListener("click", async (event) => {
    const button = event.target.closest("[data-action]");
    if (!button) return;
    const { action, id, number } = button.dataset;

    if (action === "delete") {
      await deleteApplication(id, number);
      return;
    }

    if (action === "edit") {
      button.disabled = true;
      try {
        const application = await Api.applications.get(id);
        openForm(application);
      } catch (error) {
        UI.toast(error.message, "error");
      } finally {
        button.disabled = false;
      }
    }
  });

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

  els.search.addEventListener(
    "input",
    UI.debounce(() => {
      state.search = els.search.value.trim();
      state.page = 1;
      syncUrl();
      loadTable();
    }, 350)
  );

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
  });

  els.newBtn.addEventListener("click", () => openForm());

  /* ---------------------------------------------------------------- init */

  els.statusFilter.value = state.status;
  els.pageSize.value = String(state.pageSize);
  els.search.value = state.search;
  applySortIndicator();
  loadTable();
})();
