/* ==========================================================================
   auth.js - sign in / create account. Surfaces the API's RFC 7807 errors
   (validation, 401, 409, 429) in a readable way.
   ========================================================================== */

(function () {
  "use strict";

  const { Api, UI } = window;

  const els = {
    tabLogin: document.getElementById("tabLogin"),
    tabRegister: document.getElementById("tabRegister"),
    loginForm: document.getElementById("loginForm"),
    registerForm: document.getElementById("registerForm"),
    formTitle: document.getElementById("formTitle"),
    formSubtitle: document.getElementById("formSubtitle"),
    alert: document.getElementById("formAlert"),
    loginSubmit: document.getElementById("loginSubmit"),
    registerSubmit: document.getElementById("registerSubmit"),
    registerUsernameError: document.getElementById("registerUsernameError"),
    registerPasswordError: document.getElementById("registerPasswordError"),
    fillDemo: document.getElementById("fillDemo"),
  };

  const params = UI.queryParams();
  const redirectTo = params.get("redirect") || "/applications.html";

  /* Already signed in? Go straight to the app. */
  if (Api.Session.isAuthenticated() && !Api.Session.isExpired()) {
    location.replace(redirectTo);
    return;
  }

  /* ------------------------------------------------------------ helpers */

  function showAlert(html) {
    els.alert.innerHTML = html;
    els.alert.classList.remove("hidden");
  }

  function clearAlert() {
    els.alert.classList.add("hidden");
    els.alert.innerHTML = "";
    clearFieldErrors();
  }

  function clearFieldErrors() {
    [els.registerUsernameError, els.registerPasswordError].forEach((node) => {
      node.classList.add("hidden");
      node.textContent = "";
    });
    document.querySelectorAll('[aria-invalid="true"]').forEach((node) =>
      node.removeAttribute("aria-invalid")
    );
  }

  function setBusy(button, busy, label) {
    button.disabled = busy;
    if (busy) {
      button.dataset.label = button.textContent;
      button.innerHTML = `<span class="spinner"></span> ${label}`;
    } else if (button.dataset.label) {
      button.textContent = button.dataset.label;
    }
  }

  /** Maps an ApiError to a human message, including field-level details. */
  function describeError(error) {
    if (error.status === 429) {
      return "Too many attempts. Please wait a minute and try again.";
    }
    if (error.status === 401) {
      return "Invalid username or password.";
    }
    if (error.status === 409) {
      return "That username is already taken. Please choose another one.";
    }
    if (error.status === 0) {
      return "Cannot reach the API. Make sure the server is running.";
    }

    const details = error.errorList;
    if (details.length) {
      const items = details
        .map((d) => `<li>${UI.escapeHtml(d.message)}</li>`)
        .join("");
      return `${UI.escapeHtml(error.title)}<ul>${items}</ul>`;
    }
    return UI.escapeHtml(error.message);
  }

  function applyFieldErrors(error) {
    if (!error.errors) return;
    const map = {
      username: els.registerUsernameError,
      password: els.registerPasswordError,
    };
    Object.entries(error.errors).forEach(([field, messages]) => {
      const node = map[field.toLowerCase()];
      if (!node) return;
      node.textContent = Array.isArray(messages) ? messages.join(" ") : String(messages);
      node.classList.remove("hidden");
      const input = node.parentElement.querySelector("input");
      if (input) input.setAttribute("aria-invalid", "true");
    });
  }

  /* --------------------------------------------------------------- tabs */

  function selectMode(mode) {
    const isRegister = mode === "register";
    els.tabLogin.classList.toggle("is-active", !isRegister);
    els.tabRegister.classList.toggle("is-active", isRegister);
    els.tabLogin.setAttribute("aria-selected", String(!isRegister));
    els.tabRegister.setAttribute("aria-selected", String(isRegister));
    els.loginForm.classList.toggle("hidden", isRegister);
    els.registerForm.classList.toggle("hidden", !isRegister);
    els.formTitle.textContent = isRegister ? "Create your account" : "Welcome back";
    els.formSubtitle.textContent = isRegister
      ? "Register with a username and password to manage applications."
      : "Sign in to manage applications and upload documents.";
    clearAlert();
    (isRegister ? document.getElementById("registerUsername") : document.getElementById("loginUsername")).focus();
  }

  els.tabLogin.addEventListener("click", () => selectMode("login"));
  els.tabRegister.addEventListener("click", () => selectMode("register"));

  /* -------------------------------------------------------------- login */

  els.loginForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    clearAlert();

    const username = document.getElementById("loginUsername").value.trim();
    const password = document.getElementById("loginPassword").value;

    if (!username || !password) {
      showAlert("Please enter both your username and password.");
      return;
    }

    setBusy(els.loginSubmit, true, "Signing in…");
    try {
      await Api.auth.login(username, password);
      UI.toast("Signed in successfully.", "success", 2000);
      location.replace(redirectTo);
    } catch (error) {
      showAlert(describeError(error));
      setBusy(els.loginSubmit, false);
    }
  });

  /* ----------------------------------------------------------- register */

  els.registerForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    clearAlert();

    const username = document.getElementById("registerUsername").value.trim();
    const password = document.getElementById("registerPassword").value;

    if (!username || !password) {
      showAlert("Please choose a username and a password.");
      return;
    }

    setBusy(els.registerSubmit, true, "Creating account…");
    try {
      await Api.auth.register(username, password);
      UI.toast("Account created. Signing you in…", "success", 2500);
      // Registration intentionally returns no tokens, so sign in explicitly.
      await Api.auth.login(username, password);
      location.replace(redirectTo);
    } catch (error) {
      showAlert(describeError(error));
      applyFieldErrors(error);
      setBusy(els.registerSubmit, false);
    }
  });

  /* --------------------------------------------------------------- demo */

  els.fillDemo.addEventListener("click", () => {
    selectMode("login");
    document.getElementById("loginUsername").value = "admin";
    document.getElementById("loginPassword").value = "Admin123!";
    document.getElementById("loginPassword").focus();
  });

  /* --------------------------------------------------------------- init */

  selectMode(params.get("mode") === "register" ? "register" : "login");
})();
