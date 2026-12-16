/* ==========================================================================
   application.js - detail view: workflow transitions and image management.
   ========================================================================== */

(function () {
  "use strict";

  const { Api, UI } = window;

  const shell = UI.mountShell({ active: "applications", requireAuth: true });
  if (!shell) return;

  const els = {
    title: document.getElementById("title"),
    subtitle: document.getElementById("subtitle"),
    headActions: document.getElementById("headActions"),
    pageState: document.getElementById("pageState"),
    content: document.getElementById("content"),
    statusBadge: document.getElementById("statusBadge"),
    details: document.getElementById("details"),
    timeline: document.getElementById("timeline"),
    transitionActions: document.getElementById("transitionActions"),
    deleteBtn: document.getElementById("deleteBtn"),
    imagesMeta: document.getElementById("imagesMeta"),
    imagesState: document.getElementById("imagesState"),
    imageGrid: document.getElementById("imageGrid"),
    dropzone: document.getElementById("dropzone"),
    fileInput: document.getElementById("fileInput"),
    uploadProgress: document.getElementById("uploadProgress"),
    refreshImages: document.getElementById("refreshImages"),
  };

  const ALLOWED_TRANSITIONS = {
    Submitted: ["Underwriting", "Rejected"],
    Underwriting: ["Approved", "Rejected"],
    Approved: [],
    Rejected: [],
  };

  const MAX_FILE_BYTES = 5 * 1024 * 1024;
  const id = UI.queryParams().get("id");

  let application = null;
  const objectUrls = [];
  const blobUrls = new Map();

  /* -------------------------------------------------------------- render */

  function renderApplication() {
    els.content.classList.remove("hidden");
    els.pageState.innerHTML = "";

    els.title.textContent = application.applicationNumber;
    els.subtitle.textContent = `${application.customerName} · ${application.productCode}`;
    els.statusBadge.innerHTML = UI.statusBadge(application.status);

    els.details.innerHTML = `
      <dt>Application number</dt>
      <dd><span class="app-no">${UI.escapeHtml(application.applicationNumber)}</span></dd>
      <dt>Customer name</dt>
      <dd>${UI.escapeHtml(application.customerName)}</dd>
      <dt>Product code</dt>
      <dd><span class="product">${UI.escapeHtml(application.productCode)}</span></dd>
      <dt>Premium</dt>
      <dd>${UI.formatCurrency(application.premium)}</dd>
      <dt>Status</dt>
      <dd>${UI.statusBadge(application.status)}</dd>
      <dt>Created</dt>
      <dd>${UI.formatDateTime(application.createdAt)}</dd>
      <dt>Last updated</dt>
      <dd>${application.updatedAt ? UI.formatDateTime(application.updatedAt) : "—"}</dd>
      <dt>Identifier</dt>
      <dd><code>${UI.escapeHtml(application.id)}</code></dd>`;

    renderTimeline();
    renderTransitions();
  }

  function renderTimeline() {
    const steps = [
      { label: "Submitted", at: application.createdAt },
      {
        label: "Underwriting",
        at: ["Underwriting", "Approved", "Rejected"].includes(application.status)
          ? application.updatedAt || application.createdAt
          : null,
      },
      {
        label: application.status === "Rejected" ? "Rejected" : "Approved",
        at: ["Approved", "Rejected"].includes(application.status)
          ? application.updatedAt || application.createdAt
          : null,
      },
    ];

    els.timeline.innerHTML = steps
      .map(
        (step) => `
        <li>
          <span class="t-label">${UI.escapeHtml(step.label)}</span>
          <span class="t-meta">${step.at ? UI.formatDateTime(step.at) : "Not reached"}</span>
        </li>`
      )
      .join("");
  }

  function renderTransitions() {
    const next = ALLOWED_TRANSITIONS[application.status] || [];

    if (!next.length) {
      els.transitionActions.innerHTML = `
        <div class="alert alert-info">
          <span>This application is in a terminal status and can no longer change.</span>
        </div>`;
      return;
    }

    els.transitionActions.innerHTML = `
      <p class="label">Move to next status</p>
      <div class="row mt-8" style="flex-wrap:wrap">
        ${next
          .map(
            (status) => `
          <button type="button" class="btn ${status === "Rejected" ? "btn-danger" : "btn-primary"} btn-sm"
                  data-transition="${status}">→ ${status}</button>`
          )
          .join("")}
      </div>`;
  }

  /* ------------------------------------------------------------- loading */

  async function loadApplication() {
    try {
      application = await Api.applications.get(id);
      renderApplication();
      await loadImages();
    } catch (error) {
      els.content.classList.add("hidden");
      els.headActions.innerHTML = "";
      const notFound = error.status === 404;
      els.pageState.innerHTML = UI.stateBlock({
        kind: notFound ? "empty" : "error",
        icon: notFound ? "◍" : "⚠",
        title: notFound ? "Application not found" : "Unable to load application",
        text: notFound
          ? "The application may have been deleted, or the link is incorrect."
          : error.message,
        actionLabel: "Back to applications",
        actionId: "backBtn",
      });
      document.getElementById("backBtn").addEventListener("click", () => {
        location.href = "/applications.html";
      });
    }
  }

  /* -------------------------------------------------------------- images */

  function clearObjectUrls() {
    while (objectUrls.length) URL.revokeObjectURL(objectUrls.pop());
  }

  async function loadImages() {
    els.imagesMeta.textContent = "Loading images…";
    els.imagesState.classList.add("hidden");
    els.imageGrid.innerHTML = "";

    try {
      const response = await Api.images.list(id);
      const images = response.data || [];

      if (!images.length) {
        els.imagesMeta.textContent = "No images uploaded";
        els.imagesState.classList.remove("hidden");
        els.imagesState.innerHTML = UI.stateBlock({
          kind: "empty",
          icon: "🖼",
          title: "No supporting images",
          text: "Upload a scanned form or supporting document (JPG or PNG, up to 5 MB).",
        });
        return;
      }

      els.imagesMeta.textContent = `${images.length} image${images.length === 1 ? "" : "s"} · ${UI.formatBytes(
        images.reduce((sum, image) => sum + image.fileSize, 0)
      )} total`;

      clearObjectUrls();
      blobUrls.clear();

      els.imageGrid.innerHTML = images
        .map(
          (image) => `
          <figure class="image-card" data-image-id="${image.id}">
            <img class="thumb" alt="${UI.escapeHtml(image.fileName)}" data-thumb="${image.id}" />
            <div class="meta">
              <strong title="${UI.escapeHtml(image.fileName)}">${UI.escapeHtml(image.fileName)}</strong>
              ${UI.formatBytes(image.fileSize)} · ${UI.escapeHtml(image.contentType)}
            </div>
            <div class="actions">
              <button type="button" class="btn btn-ghost btn-sm" data-open-image="${image.id}">Open</button>
              <button type="button" class="btn btn-danger btn-sm" data-delete-image="${image.id}"
                      data-file="${UI.escapeHtml(image.fileName)}">Delete</button>
            </div>
          </figure>`
        )
        .join("");

      // Thumbnails need the bearer token, so fetch each as a blob URL.
      images.forEach(async (image) => {
        try {
          const url = await Api.images.objectUrl(image.id);
          objectUrls.push(url);
          blobUrls.set(image.id, url);
          const img = els.imageGrid.querySelector(`[data-thumb="${image.id}"]`);
          if (img) img.src = url;
        } catch {
          const img = els.imageGrid.querySelector(`[data-thumb="${image.id}"]`);
          if (img) img.alt = "Preview unavailable";
        }
      });
    } catch (error) {
      els.imagesMeta.textContent = "Failed to load images";
      els.imagesState.classList.remove("hidden");
      els.imagesState.innerHTML = UI.stateBlock({
        kind: "error",
        icon: "⚠",
        title: "Unable to load images",
        text: error.message,
        actionLabel: "Try again",
        actionId: "retryImages",
      });
      document.getElementById("retryImages").addEventListener("click", loadImages);
    }
  }

  function validateFile(file) {
    if (!file) return "Please choose a file.";
    const type = (file.type || "").toLowerCase();
    if (!["image/jpeg", "image/png"].includes(type)) {
      return "Only JPG, JPEG and PNG files are allowed.";
    }
    if (file.size > MAX_FILE_BYTES) {
      return `File is ${UI.formatBytes(file.size)} — the maximum is 5 MB.`;
    }
    if (file.size === 0) return "The selected file is empty.";
    return null;
  }

  async function uploadFile(file) {
    const problem = validateFile(file);
    if (problem) {
      UI.toast(problem, "error");
      return;
    }

    els.uploadProgress.classList.remove("hidden");
    els.uploadProgress.firstElementChild.style.width = "35%";

    try {
      await Api.images.upload(id, file);
      els.uploadProgress.firstElementChild.style.width = "100%";
      UI.toast(`${file.name} uploaded.`, "success");
      await loadImages();
    } catch (error) {
      const map = {
        400: "The file was rejected. Only genuine JPG/PNG images up to 5 MB are accepted.",
        413: "The file is larger than the 5 MB limit.",
        404: "This application no longer exists.",
      };
      UI.toast(map[error.status] || error.message, "error");
    } finally {
      setTimeout(() => {
        els.uploadProgress.classList.add("hidden");
        els.uploadProgress.firstElementChild.style.width = "0";
      }, 400);
    }
  }

  /* ----------------------------------------------------------- behaviour */

  els.dropzone.addEventListener("click", () => els.fileInput.click());

  els.dropzone.addEventListener("keydown", (event) => {
    if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      els.fileInput.click();
    }
  });

  els.fileInput.addEventListener("change", () => {
    const file = els.fileInput.files?.[0];
    els.fileInput.value = "";
    if (file) uploadFile(file);
  });

  ["dragenter", "dragover"].forEach((type) =>
    els.dropzone.addEventListener(type, (event) => {
      event.preventDefault();
      els.dropzone.classList.add("is-drag");
    })
  );

  ["dragleave", "drop"].forEach((type) =>
    els.dropzone.addEventListener(type, (event) => {
      event.preventDefault();
      els.dropzone.classList.remove("is-drag");
    })
  );

  els.dropzone.addEventListener("drop", (event) => {
    const file = event.dataTransfer?.files?.[0];
    if (file) uploadFile(file);
  });

  els.imageGrid.addEventListener("click", async (event) => {
    const openButton = event.target.closest("[data-open-image]");
    if (openButton) {
      const url = blobUrls.get(openButton.dataset.openImage);
      if (url) window.open(url, "_blank", "noopener");
      else UI.toast("Preview is not ready yet.", "error");
      return;
    }

    const button = event.target.closest("[data-delete-image]");
    if (!button) return;

    const ok = await UI.confirmDialog({
      title: "Delete image",
      message: `Delete “${button.dataset.file}”? This cannot be undone.`,
      confirmLabel: "Delete",
    });
    if (!ok) return;

    try {
      await Api.images.remove(button.dataset.deleteImage);
      UI.toast("Image deleted.", "success");
      await loadImages();
    } catch (error) {
      UI.toast(error.message, "error");
    }
  });

  els.transitionActions.addEventListener("click", async (event) => {
    const button = event.target.closest("[data-transition]");
    if (!button) return;

    const target = button.dataset.transition;
    const ok = await UI.confirmDialog({
      title: "Change status",
      message: `Move ${application.applicationNumber} from ${application.status} to ${target}?`,
      confirmLabel: `Move to ${target}`,
      danger: target === "Rejected",
    });
    if (!ok) return;

    button.disabled = true;
    try {
      application = await Api.applications.update(application.id, {
        applicationNumber: application.applicationNumber,
        customerName: application.customerName,
        productCode: application.productCode,
        premium: application.premium,
        status: target,
      });
      UI.toast(`Status changed to ${target}.`, "success");
      renderApplication();
    } catch (error) {
      UI.toast(error.message, "error");
      button.disabled = false;
    }
  });

  els.deleteBtn.addEventListener("click", async () => {
    const ok = await UI.confirmDialog({
      title: "Delete application",
      message: `Delete ${application.applicationNumber} and all of its images? This cannot be undone.`,
      confirmLabel: "Delete permanently",
    });
    if (!ok) return;

    try {
      await Api.applications.remove(application.id);
      UI.toast("Application deleted.", "success");
      location.href = "/applications.html";
    } catch (error) {
      UI.toast(error.message, "error");
    }
  });

  els.refreshImages.addEventListener("click", loadImages);

  /* ---------------------------------------------------------------- init */

  if (!id) {
    els.content.classList.add("hidden");
    els.pageState.innerHTML = UI.stateBlock({
      kind: "error",
      icon: "⚠",
      title: "Missing application id",
      text: "Open this page from the applications list.",
      actionLabel: "Back to applications",
      actionId: "backBtn",
    });
    document.getElementById("backBtn").addEventListener("click", () => {
      location.href = "/applications.html";
    });
    return;
  }

  loadApplication();
})();
