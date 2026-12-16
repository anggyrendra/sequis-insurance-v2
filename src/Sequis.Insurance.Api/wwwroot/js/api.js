/* ==========================================================================
   api.js - thin fetch wrapper around the Sequis Insurance REST API.
   Handles bearer tokens, transparent refresh-token rotation and RFC 7807
   error normalisation so every page can render errors the same way.
   ========================================================================== */

(function (global) {
  "use strict";

  const STORAGE_KEY = "sequis.session";

  /* ------------------------------------------------------------ session */

  const Session = {
    read() {
      try {
        const raw = global.localStorage.getItem(STORAGE_KEY);
        return raw ? JSON.parse(raw) : null;
      } catch {
        return null;
      }
    },
    write(session) {
      global.localStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    },
    clear() {
      global.localStorage.removeItem(STORAGE_KEY);
    },
    get accessToken() {
      return this.read()?.accessToken || null;
    },
    get refreshToken() {
      return this.read()?.refreshToken || null;
    },
    get user() {
      return this.read()?.user || null;
    },
    isAuthenticated() {
      const s = this.read();
      return Boolean(s && s.accessToken);
    },
    /**
     * Decodes the JWT payload (no signature verification - the server is the
     * authority; this is only used to render the signed-in user's name).
     */
    userFromToken(token) {
      try {
        const payload = token.split(".")[1];
        const json = decodeURIComponent(
          atob(payload.replace(/-/g, "+").replace(/_/g, "/"))
            .split("")
            .map((c) => "%" + ("00" + c.charCodeAt(0).toString(16)).slice(-2))
            .join("")
        );
        const claims = JSON.parse(json);
        return {
          id: claims.sub,
          username: claims.unique_name || claims.name || "user",
          role: claims.role || "User",
          expiresAt: claims.exp ? claims.exp * 1000 : null,
        };
      } catch {
        return null;
      }
    },
    isExpired(skewMs = 5000) {
      const user = this.userFromToken(this.accessToken || "");
      return !user || !user.expiresAt || user.expiresAt - skewMs <= Date.now();
    },
  };

  /* -------------------------------------------------------------- errors */

  class ApiError extends Error {
    constructor(status, problem) {
      const detail =
        problem?.detail ||
        problem?.title ||
        `Request failed with status ${status}.`;
      super(detail);
      this.name = "ApiError";
      this.status = status;
      this.problem = problem || {};
      this.errors = problem?.errors || null;
      this.title = problem?.title || "Request failed";
    }

    /** Flattens the RFC 7807 `errors` object into a single readable string. */
    get errorList() {
      if (!this.errors) return [];
      return Object.entries(this.errors).flatMap(([field, messages]) =>
        (Array.isArray(messages) ? messages : [messages]).map((m) => ({
          field,
          message: m,
        }))
      );
    }

    get isNetwork() {
      return this.status === 0;
    }
  }

  /* ---------------------------------------------------------------- http */

  let refreshInFlight = null;

  async function parseBody(response) {
    const contentType = response.headers.get("content-type") || "";
    if (response.status === 204) return null;
    if (contentType.includes("application/json") || contentType.includes("problem+json")) {
      try {
        return await response.json();
      } catch {
        return null;
      }
    }
    return await response.text();
  }

  async function refreshSession() {
    const current = Session.read();
    if (!current?.refreshToken) throw new ApiError(401, { detail: "Session expired." });

    if (!refreshInFlight) {
      refreshInFlight = (async () => {
        const response = await fetch("/api/auth/refresh", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ refreshToken: current.refreshToken }),
        });

        const body = await parseBody(response);
        if (!response.ok) {
          Session.clear();
          throw new ApiError(response.status, body);
        }

        const user = Session.userFromToken(body.accessToken);
        Session.write({
          accessToken: body.accessToken,
          refreshToken: body.refreshToken,
          user,
        });
        return body;
      })().finally(() => {
        refreshInFlight = null;
      });
    }

    return refreshInFlight;
  }

  /**
   * Core request helper.
   * @param {string} path  e.g. "/api/applications?page=1"
   * @param {object} [options] { method, body, formData, auth, retry }
   */
  async function request(path, options = {}) {
    const { method = "GET", body, formData, auth = true, retry = true } = options;

    const headers = { Accept: "application/json" };
    let payload;

    if (formData) {
      payload = formData;
    } else if (body !== undefined) {
      headers["Content-Type"] = "application/json";
      payload = JSON.stringify(body);
    }

    const token = Session.accessToken;
    if (auth && token) headers.Authorization = `Bearer ${token}`;

    let response;
    try {
      response = await fetch(path, { method, headers, body: payload });
    } catch (cause) {
      throw new ApiError(0, {
        title: "Network error",
        detail: "Cannot reach the API. Check that the server is running.",
      });
    }

    // Access token expired -> rotate the refresh token once and replay.
    if (response.status === 401 && auth && retry && Session.refreshToken) {
      try {
        await refreshSession();
        return await request(path, { ...options, retry: false });
      } catch (error) {
        if (error instanceof ApiError) throw error;
        throw new ApiError(401, { detail: "Session expired. Please sign in again." });
      }
    }

    const parsed = await parseBody(response);

    if (!response.ok) {
      if (response.status === 401 && auth) Session.clear();
      throw new ApiError(response.status, parsed);
    }

    return parsed;
  }

  /* ---------------------------------------------------------------- api */

  const api = {
    Session,
    ApiError,
    request,

    auth: {
      async login(username, password) {
        const tokens = await request("/api/auth/login", {
          method: "POST",
          auth: false,
          body: { username, password },
        });
        Session.write({
          accessToken: tokens.accessToken,
          refreshToken: tokens.refreshToken,
          user: Session.userFromToken(tokens.accessToken),
        });
        return tokens;
      },

      register(username, password) {
        return request("/api/auth/register", {
          method: "POST",
          auth: false,
          body: { username, password },
        });
      },

      async logout() {
        const refreshToken = Session.refreshToken;
        try {
          if (refreshToken) {
            await request("/api/auth/logout", {
              method: "POST",
              body: { refreshToken },
            });
          }
        } catch {
          /* logout is idempotent - ignore transport errors */
        } finally {
          Session.clear();
        }
      },
    },

    applications: {
      list({ page = 1, pageSize = 10, status, sort, search } = {}) {
        const params = new URLSearchParams();
        params.set("page", String(page));
        params.set("pageSize", String(pageSize));
        if (status) params.set("status", status);
        if (sort) params.set("sort", sort);
        if (search) params.set("search", search);
        return request(`/api/applications?${params.toString()}`);
      },
      get(id) {
        return request(`/api/applications/${id}`);
      },
      create(payload) {
        return request("/api/applications", { method: "POST", body: payload });
      },
      update(id, payload) {
        return request(`/api/applications/${id}`, { method: "PUT", body: payload });
      },
      remove(id) {
        return request(`/api/applications/${id}`, { method: "DELETE" });
      },
    },

    images: {
      list(applicationId) {
        return request(`/api/applications/${applicationId}/images`);
      },
      upload(applicationId, file) {
        const formData = new FormData();
        formData.append("file", file);
        return request(`/api/applications/${applicationId}/images`, {
          method: "POST",
          formData,
        });
      },
      remove(imageId) {
        return request(`/api/images/${imageId}`, { method: "DELETE" });
      },
      /** Returns an object URL for the raw image bytes (auth header required). */
      async objectUrl(imageId) {
        const token = Session.accessToken;
        const response = await fetch(`/api/images/${imageId}`, {
          headers: token ? { Authorization: `Bearer ${token}` } : {},
        });
        if (!response.ok) throw new ApiError(response.status, { detail: "Image not found." });
        const blob = await response.blob();
        return URL.createObjectURL(blob);
      },
    },

    dashboard: {
      summary() {
        return request("/api/dashboard/summary", { auth: false });
      },
      list({ page = 1, pageSize = 10, status, sort } = {}) {
        const params = new URLSearchParams();
        params.set("page", String(page));
        params.set("pageSize", String(pageSize));
        if (status) params.set("status", status);
        if (sort) params.set("sort", sort);
        return request(`/api/dashboard/applications?${params.toString()}`, { auth: false });
      },
    },
  };

  global.Api = api;
})(window);
