# Sequis Insurance — Application Management API

A production-shaped REST API for managing insurance applications, built with **ASP.NET Core 8**,
**PostgreSQL** and **Entity Framework Core**. It ships with JWT authentication with rotating refresh
tokens, image uploads stored as `BYTEA`, a public dashboard, Swagger/OpenAPI documentation, a
browser dashboard UI, and a test suite of **394 automated tests** (268 unit + 126 integration).

---

## Table of contents

- [Quick start](#quick-start)
  - [Option A — Docker Compose (recommended)](#option-a--docker-compose-recommended)
  - [Option B — run locally with the .NET SDK](#option-b--run-locally-with-the-net-sdk)
- [Reviewer credentials](#reviewer-credentials)
- [Configuration](#configuration)
- [API reference](#api-reference)
- [Error format](#error-format)
- [Pagination, filtering and sorting](#pagination-filtering-and-sorting)
- [Status transition rules](#status-transition-rules)
- [Image upload rules](#image-upload-rules)
- [Dashboard UI](#dashboard-ui)
- [API examples](docs/api-examples.md)
- [Running the tests](#running-the-tests)
- [Project structure](#project-structure)
- [Design decisions](#design-decisions)
- [Troubleshooting](#troubleshooting)

---

## Quick start

### Option A — Docker Compose (recommended)

The only prerequisite is Docker. This starts PostgreSQL and the API together, applies the database
migrations, and seeds the reviewer account.

```bash
cp .env.example .env          # then edit JWT_SIGNING_KEY (min. 32 characters)
docker compose up --build
```

| What | Where |
| --- | --- |
| Dashboard UI | http://localhost:8080/ |
| Swagger UI | http://localhost:8080/swagger |
| Health check | http://localhost:8080/health |

To stop everything and keep the database volume: `docker compose down`.
To also delete the data: `docker compose down -v`.

> `JWT_SIGNING_KEY` has no default on purpose. The API **refuses to start** when the key is missing
> or shorter than 32 characters, because a weak signing key silently undermines every token.

### Option B — run locally with the .NET SDK

Requires the **.NET 8 SDK** and a reachable PostgreSQL instance.

```bash
# 1. Start PostgreSQL (any instance works; these are the defaults)
#    Host=localhost Port=5432 Database=sequis_insurance Username=postgres Password=postgres

# 2. Configure the signing key (development defaults already work)
export Jwt__SigningKey="dev-only-signing-key-change-me-please-32chars"

# 3. Restore, build and run
dotnet restore
dotnet run --project src/Sequis.Insurance.Api
```

The API listens on the URL printed in the console (usually `http://localhost:5000` or
`https://localhost:5001`). Migrations and seed data are applied automatically on startup — see
[Configuration](#configuration) to change that behaviour.

---

## Reviewer credentials

When seeding is enabled (the default), the following account is created:

| Username | Password | Role |
| --- | --- | --- |
| `admin` | `Admin123!` | Admin |

The dashboard is **public** and needs no login. The `admin` account exists so a reviewer can exercise
the protected endpoints and the applications management page. Change the password through
`Seeding__AdminPassword` (Docker) or `Seeding:AdminPassword` (appsettings) before any real deployment.

---

## Configuration

Configuration follows the standard ASP.NET Core precedence: `appsettings.json` →
`appsettings.{Environment}.json` → environment variables → command-line arguments. In containers,
double underscores replace the section separator, so `Jwt:SigningKey` becomes `Jwt__SigningKey`.

| Key | Default | Purpose |
| --- | --- | --- |
| `ConnectionStrings:Default` | local PostgreSQL | Npgsql connection string |
| `Jwt:SigningKey` | *(empty)* | HMAC-SHA256 key, **minimum 32 characters** |
| `Jwt:Issuer` | `sequis-insurance-api` | Validated on every request |
| `Jwt:Audience` | `sequis-insurance-client` | Validated on every request |
| `Jwt:AccessTokenMinutes` | `15` | Access-token lifetime |
| `Jwt:RefreshTokenDays` | `7` | Refresh-token lifetime |
| `ImageStorage:MaxFileSizeBytes` | `5242880` | 5 MB per image |
| `Database:MigrateOnStartup` | `true` | Apply EF Core migrations at boot |
| `Seeding:Enabled` | `true` | Create the admin user and demo data |
| `RateLimiting:Register:PermitLimit` | `5` per 60 s | Brute-force protection |
| `RateLimiting:Login:PermitLimit` | `10` per 60 s | Brute-force protection |
| `Swagger:Enabled` | `true` | Serve Swagger UI and the OpenAPI document |

---

## API reference

All request and response bodies are JSON. Identifiers are UUIDs and timestamps are ISO-8601 UTC
(for example `2026-12-16T05:50:07.123Z`). Every endpoint except the auth endpoints and the dashboard
requires `Authorization: Bearer <accessToken>`.

### Authentication

| # | Method | Path | Auth | Success | Notes |
| --- | --- | --- | --- | --- | --- |
| 1 | `POST` | `/api/auth/register` | — | `201` | No tokens returned; `409` if the username exists |
| 2 | `POST` | `/api/auth/login` | — | `200` | Returns access + refresh token |
| 3 | `POST` | `/api/auth/refresh` | — | `200` | Rotates the refresh token |
| 4 | `POST` | `/api/auth/logout` | — | `204` | Idempotent |

### Applications

| # | Method | Path | Auth | Success | Notes |
| --- | --- | --- | --- | --- | --- |
| 5 | `POST` | `/api/applications` | Bearer | `201` | Status is always `Submitted` |
| 6 | `GET` | `/api/applications` | Bearer | `200` | Paged, filterable, sortable |
| 7 | `GET` | `/api/applications/{id}` | Bearer | `200` | `404` when unknown |
| 8 | `PUT` | `/api/applications/{id}` | Bearer | `200` | Optional `status` must be a legal transition |
| 9 | `DELETE` | `/api/applications/{id}` | Bearer | `204` | Cascades to images |

### Images

| # | Method | Path | Auth | Success | Notes |
| --- | --- | --- | --- | --- | --- |
| 10 | `POST` | `/api/applications/{id}/images` | Bearer | `201` | Multipart field `file`, JPG/PNG, max 5 MB |
| 11 | `GET` | `/api/applications/{id}/images` | Bearer | `200` | Metadata only, wrapped in `data` |
| 12 | `GET` | `/api/images/{imageId}` | Bearer | `200` | Raw binary with the stored content type |
| 13 | `DELETE` | `/api/images/{imageId}` | Bearer | `204` | `404` when unknown |

### Dashboard (public)

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/dashboard/summary` | Public | Counters per status |
| `GET` | `/api/dashboard/applications` | Public | Paged table data |
| `GET` | `/api/dashboard` | Public | Summary and first page in one call |

### Example session

```bash
BASE=http://localhost:8080

# Register (no tokens are returned by design)
curl -i -X POST $BASE/api/auth/register \
  -H 'Content-Type: application/json' \
  -d '{"username":"reviewer","password":"Secret123"}'

# Log in and capture the tokens
TOKENS=$(curl -s -X POST $BASE/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"username":"reviewer","password":"Secret123"}')

ACCESS=$(echo "$TOKENS" | jq -r .accessToken)
REFRESH=$(echo "$TOKENS" | jq -r .refreshToken)

# Create an application
curl -i -X POST $BASE/api/applications \
  -H "Authorization: Bearer $ACCESS" \
  -H 'Content-Type: application/json' \
  -d '{"applicationNumber":"APP-2026-0001","customerName":"Budi Santoso","productCode":"LIFE-01","premium":1250.55}'

# List with pagination, filter and sort
curl -s "$BASE/api/applications?page=1&pageSize=10&status=Submitted&sort=createdAt%20desc" \
  -H "Authorization: Bearer $ACCESS" | jq

# Upload an image
curl -i -X POST $BASE/api/applications/<applicationId>/images \
  -H "Authorization: Bearer $ACCESS" \
  -F "file=@./ktp.png;type=image/png"

# Rotate the refresh token
curl -s -X POST $BASE/api/auth/refresh \
  -H 'Content-Type: application/json' \
  -d "{\"refreshToken\":\"$REFRESH\"}" | jq
```

---

## Error format

Every error is an RFC 7807 `ProblemDetails` document served as `application/problem+json`, including
validation failures, which add an `errors` object keyed by the camelCase field name.

```json
{
  "type": "https://httpstatuses.io/400",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "detail": "The request payload failed validation.",
  "instance": "/api/applications",
  "errors": {
    "premium": ["Premium must be greater than 0."]
  },
  "traceId": "0HN7Q2K9VJ1LU:00000003"
}
```

Status codes used by the API: `400` validation or business rule, `401` unauthenticated, `403`
authenticated but not permitted, `404` unknown resource, `409` conflict, `413` payload too large,
`429` rate limited, `500` unexpected.

Two security details are worth calling out. Failed logins return a **byte-identical** `401` for a
wrong password and for an unknown username, so the endpoint cannot be used to enumerate accounts;
the correlation id travels in the `X-Trace-Id` header for those responses instead of the body.
And presenting a refresh token as an access token is rejected, because access tokens carry a
`token_type=access` claim that the JWT validation pipeline checks.

---

## Pagination, filtering and sorting

List endpoints accept `page` (default `1`, minimum `1`), `pageSize` (default `10`, range `1`–`100`),
`status` (`Submitted`, `Underwriting`, `Approved`, `Rejected`), `sort` (`createdAt asc` or
`createdAt desc`, default descending) and an optional `search` term. Results are wrapped in a `data`
array together with the paging metadata, and an empty result set is still a `200` with `"data": []`.

```json
{
  "data": [
    {
      "id": "3f2b1c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d",
      "applicationNumber": "APP-2026-0001",
      "customerName": "Budi Santoso",
      "productCode": "LIFE-01",
      "premium": 1250.55,
      "status": "Submitted",
      "createdAt": "2026-12-16T05:50:07.123Z",
      "updatedAt": null
    }
  ],
  "page": 1,
  "pageSize": 10,
  "totalItems": 1,
  "totalPages": 1,
  "hasPreviousPage": false,
  "hasNextPage": false
}
```

---

## Status transition rules

A newly created application is always `Submitted`; the status cannot be chosen at creation time.
Afterwards only these transitions are legal, and anything else is a `400`:

```
Submitted ──▶ Underwriting ──▶ Approved
    │              │
    └──────────────┴────────▶ Rejected
```

`Approved` and `Rejected` are terminal, so a rejected application cannot be revived. Omitting
`status` in a `PUT` leaves the current status untouched.

---

## Image upload rules

The uploaded file is validated by its **magic bytes**, not by its extension or declared content type,
so renaming a PDF to `.png` is rejected. Only JPEG (`FF D8 FF`) and PNG (`89 50 4E 47 0D 0A 1A 0A`)
are accepted, the limit is 5 MB (`413` beyond that), and the bytes are stored in PostgreSQL as
`BYTEA` so the database is the single source of truth. Deleting an application cascades to its images.

---

## Dashboard UI

The dashboard is served from `wwwroot` by the same host, so there is no separate front-end build
step and no CORS configuration to worry about. It is public, contains no hardcoded data, and shows
summary cards plus a seven-column table with a status filter, sort order, page-size selector and
pagination, along with loading, error and empty states. The applications management page and the
application detail page (image upload and preview) require signing in through the login page.

---

## Running the tests

```bash
dotnet test                                  # everything: 394 tests
dotnet test tests/Sequis.Insurance.UnitTests         # 268 fast unit tests
dotnet test tests/Sequis.Insurance.IntegrationTests  # 126 end-to-end tests
```

The unit tests cover the domain invariants, validators, services and the magic-byte validator. The
integration tests boot the real application through `WebApplicationFactory` against a throw-away
PostgreSQL database per test class, and assert the actual HTTP contract: status codes, headers,
media types, ProblemDetails shape, token rotation, reuse detection, rate limiting and the status
machine. They require a reachable PostgreSQL server (defaults to `localhost:5432`,
`postgres`/`postgres`).

---

## Project structure

```
sequis-insurance/
├── src/
│   ├── Sequis.Insurance.Domain/          entities, enums, status rules, domain exceptions
│   ├── Sequis.Insurance.Application/     DTOs, service interfaces, services, validators
│   ├── Sequis.Insurance.Infrastructure/  EF Core, repositories, JWT, BCrypt, migrations
│   └── Sequis.Insurance.Api/             controllers, middleware, filters, wwwroot (UI)
├── tests/
│   ├── Sequis.Insurance.UnitTests/
│   └── Sequis.Insurance.IntegrationTests/
├── docs/architecture.md
├── Dockerfile
├── docker-compose.yml
└── .env.example
```

Dependencies point inwards only: `Api → Infrastructure → Application → Domain`. The domain layer has
no framework references, which is what keeps the business rules testable without a database or a web
host. See [docs/architecture.md](docs/architecture.md) for the full diagram and the reasoning behind
each decision, and [docs/api-examples.md](docs/api-examples.md) for request/response pairs covering
every endpoint.

---

## Design decisions

**Clean Architecture with an inward-only dependency graph.** Business rules live in the domain and
know nothing about EF Core or ASP.NET Core, so they can be tested in isolation and the persistence or
transport technology can be replaced without touching them.

**Opaque refresh tokens with rotation and reuse detection.** Refresh tokens are 64 random bytes stored
only as a SHA-256 hash. Every refresh rotates the token; replaying an already-used token is treated as
theft and revokes every token belonging to that user, which is why a stolen token has a single use.

**BCrypt with a work factor of 12.** Passwords are salted per user and hashed with a deliberately slow
algorithm. Login also hashes against a dummy value when the username is unknown, so response timing
does not reveal whether an account exists.

**Validation at the edge, invariants in the domain.** FluentValidation rejects malformed payloads
before they reach a service, while the entity itself enforces the rules that must never be bypassed,
such as the status machine. Both paths produce the same ProblemDetails shape.

**Rate limiting on the auth endpoints.** Fixed windows partitioned by client IP (5 registrations and
10 logins per minute) return `429` with a `Retry-After` header, which blunts credential-stuffing
attempts without affecting the dashboard.

---

## Troubleshooting

**The API exits immediately with an error about the signing key.** That is intentional: `Jwt:SigningKey`
must be present and at least 32 characters. Set `Jwt__SigningKey` and start again.

**`docker compose up` complains that `JWT_SIGNING_KEY` is required.** Copy `.env.example` to `.env`
and set a value, for example the output of `openssl rand -base64 48`.

**Integration tests fail to connect to PostgreSQL.** They expect a server on `localhost:5432` with
`postgres`/`postgres`. Start one, or adjust the connection string in `ApiFactory.cs`.

**`401` on every protected call.** Access tokens expire after 15 minutes. Call `/api/auth/refresh`
with the refresh token, or log in again.
