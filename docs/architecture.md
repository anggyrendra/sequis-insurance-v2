# Architecture

This document explains how the solution is put together and, more importantly, *why* it is put
together that way. The goal was not to demonstrate the largest possible number of patterns, but to
keep the business rules in one obvious place, make the security properties explicit, and leave a
codebase a reviewer can navigate in a few minutes.

---

## 1. Layered structure

The solution follows Clean Architecture. Dependencies point inwards only, and the domain layer has no
framework references at all.

```mermaid
graph TD
    subgraph Presentation
        API["Sequis.Insurance.Api<br/>Controllers · Middleware · Filters · Swagger<br/>wwwroot (dashboard UI)"]
    end

    subgraph Infrastructure
        INFRA["Sequis.Insurance.Infrastructure<br/>EF Core DbContext · Repositories<br/>JWT · BCrypt · Migrations"]
    end

    subgraph Application
        APP["Sequis.Insurance.Application<br/>DTOs · Service interfaces · Services<br/>FluentValidation validators"]
    end

    subgraph Domain
        DOM["Sequis.Insurance.Domain<br/>Entities · Enums · Status rules<br/>Domain exceptions"]
    end

    DB[("PostgreSQL")]
    CLIENT["Browser / API client"]

    CLIENT -->|HTTP + JWT| API
    API --> APP
    API --> INFRA
    INFRA --> APP
    APP --> DOM
    INFRA -->|Npgsql / EF Core| DB
```

| Layer | Depends on | Contains | Must not contain |
| --- | --- | --- | --- |
| **Domain** | nothing | Entities, enums, the status machine, domain exceptions | EF Core, ASP.NET Core, JSON attributes |
| **Application** | Domain | DTOs, service interfaces, use-case services, validators | EF Core, HTTP types |
| **Infrastructure** | Application, Domain | `DbContext`, repositories, JWT issuance, password hashing, migrations | Business rules |
| **Api** | Application, Infrastructure | Controllers, middleware, filters, auth wiring, static UI | Business rules, SQL |

The practical benefit shows up in the tests: the 268 unit tests exercise the domain and application
layers with hand-written fakes and no database, web host or mocking framework, so they run in a
couple of hundred milliseconds.

---

## 2. Request pipeline

Order matters here, and each step exists for a specific reason.

```mermaid
sequenceDiagram
    participant C as Client
    participant M as ExceptionHandlingMiddleware
    participant R as RateLimiter
    participant A as Authentication / Authorization
    participant V as ValidationFilter
    participant S as Service
    participant D as PostgreSQL

    C->>M: HTTP request
    M->>R: try
    R->>R: fixed window per IP (auth endpoints only)
    R-->>C: 429 + Retry-After when exceeded
    R->>A: allowed
    A->>A: validate signature, issuer, audience, lifetime, token_type
    A-->>C: 401 / 403 as ProblemDetails
    A->>V: authenticated
    V->>V: FluentValidation on action arguments
    V-->>C: 400 + errors object
    V->>S: valid payload
    S->>D: EF Core query
    D-->>S: rows
    S-->>C: 200/201/204
    M-->>C: ProblemDetails on any exception
```

The middleware sits outermost so that *every* failure — including ones thrown deep inside EF Core —
leaves the API in the same documented shape. Rate limiting runs before authentication so that a flood
of bad credentials is cheap to reject.

### Why the ProblemDetails media type needed explicit handling

`ProblemDetails` is only useful if clients can rely on its shape *and* its media type. Two framework
behaviours quietly break the media type:

1. `Response.WriteAsJsonAsync(problem)` overwrites `Response.ContentType` with the formatter's
   `application/json`, so setting the header beforehand has no effect.
2. `[Produces("application/json")]` on a controller is itself a result filter that repopulates
   `ObjectResult.ContentTypes`, undoing any correction made by a global filter — regardless of the
   global filter's `Order`.

The solution is `ProblemJsonResult`, a small `IActionResult` that writes the document itself with the
runtime type (so `ValidationProblemDetails.Errors` is not lost) and sets
`application/problem+json` explicitly. The exception middleware passes the content type to
`WriteAsJsonAsync` directly. Both paths now produce byte-identical media types, which the integration
tests assert.

---

## 3. Data model

```mermaid
erDiagram
    USERS ||--o{ REFRESH_TOKENS : "owns"
    INSURANCE_APPLICATIONS ||--o{ APPLICATION_IMAGES : "has"

    USERS {
        uuid id PK
        varchar username UK
        varchar username_normalized UK
        varchar password_hash
        varchar role
        timestamptz created_at
        timestamptz updated_at
    }

    REFRESH_TOKENS {
        uuid id PK
        uuid user_id FK
        varchar token_hash UK
        timestamptz expires_at
        timestamptz created_at
        timestamptz revoked_at
        varchar revoked_reason
        varchar replaced_by_token_hash
    }

    INSURANCE_APPLICATIONS {
        uuid id PK
        varchar application_number UK
        varchar customer_name
        varchar product_code
        numeric premium
        int status
        timestamptz created_at
        timestamptz updated_at
    }

    APPLICATION_IMAGES {
        uuid id PK
        uuid application_id FK
        varchar file_name
        varchar content_type
        bigint file_size
        bytea image_data
        timestamptz created_at
    }
```

Notes on the schema:

- **`premium` is `numeric`**, not a floating-point type, because money must not accumulate binary
  rounding error. The API additionally rejects more than two decimal places.
- **`application_number` is unique**, which lets the database enforce the duplicate rule even if two
  requests race past the application-level check. The repository compares case-insensitively, so
  `app-001` and `APP-001` collide as users expect.
- **`status` is stored as an `int`** with a stable mapping (`Submitted=0 … Rejected=3`), while the API
  speaks names. This keeps the wire format readable and the storage compact.
- **Image bytes live in `bytea`**, as the specification requires, so a backup of the database is a
  complete backup of the system.
- **Refresh tokens are stored only as a SHA-256 hash.** A database leak therefore does not hand an
  attacker usable tokens.

---

## 4. Authentication and token lifecycle

```mermaid
stateDiagram-v2
    [*] --> Issued: login
    Issued --> Rotated: refresh (new token issued)
    Rotated --> [*]: old token marked replaced
    Issued --> Revoked: logout
    Rotated --> Revoked: logout
    Issued --> Reused: replay of a rotated token
    Reused --> AllRevoked: every token of that user revoked
    Issued --> Expired: lifetime elapsed
    AllRevoked --> [*]
    Revoked --> [*]
    Expired --> [*]
```

- **Access tokens** are JWTs (HMAC-SHA256) carrying `sub`, `unique_name`, `role` and
  `token_type=access`. They are short-lived (15 minutes) and stateless.
- **Refresh tokens** are opaque: 64 cryptographically random bytes, base64url-encoded, stored as a
  SHA-256 hash. They are long-lived (7 days) and stateful, which is what makes revocation possible.
- **Rotation** issues a new refresh token on every use and marks the old one as replaced.
- **Reuse detection**: presenting an already-rotated token is treated as theft and revokes *every*
  token belonging to that user, forcing a fresh login.
- **`token_type` is checked during validation**, so a refresh token cannot be replayed as an access
  token — a subtle mistake that many JWT implementations miss.

The API refuses to start when `Jwt:SigningKey` is missing or shorter than 32 characters. Failing at
startup is far better than silently signing tokens with a guessable key.

---

## 5. Status machine

The transition rules live in the domain (`ApplicationStatusRules`), not in the controller, so no
transport-level change can bypass them.

```mermaid
stateDiagram-v2
    [*] --> Submitted: create (always)
    Submitted --> Underwriting
    Submitted --> Rejected
    Underwriting --> Approved
    Underwriting --> Rejected
    Approved --> [*]: terminal
    Rejected --> [*]: terminal
```

`Approved` and `Rejected` are terminal. An illegal transition returns `400` with a message naming the
allowed next statuses, and the record is left untouched. Status names are parsed case-insensitively,
but numeric strings such as `"2"` are rejected so the API never silently accepts a raw enum value.

---

## 6. Error handling strategy

| Source | Example | Produces |
| --- | --- | --- |
| FluentValidation (`ValidationFilter`) | premium ≤ 0 | `400` + `errors` |
| Model binding (`[ApiController]`) | malformed JSON | `400` + `errors` |
| Domain (`BusinessRuleException`) | illegal status transition | `400` |
| Domain (`NotFoundException`) | unknown id | `404` |
| Domain (`ConflictException`) | duplicate application number | `409` |
| Postgres unique violation | race on insert | `409` (mapped) |
| JWT handler | bad/expired token | `401` |
| Authorization policy | non-admin on dashboard with token | `403` |
| Image validator | 6 MB upload | `413` |
| Rate limiter | 11th login in a minute | `429` |
| Anything else | unexpected bug | `500` (no internals leaked) |

The `401` body deliberately omits `traceId` so that "wrong password" and "unknown user" are
byte-identical; the correlation id is exposed in the `X-Trace-Id` header instead. This is asserted by
an integration test that compares the raw response bodies.

---

## 7. Testing strategy

| Suite | Count | What it proves |
| --- | --- | --- |
| Unit — domain | ~90 | Status machine, entity invariants, token lifecycle |
| Unit — application | ~90 | Services against fakes, paging maths |
| Unit — validators | ~60 | Every documented validation rule |
| Unit — infrastructure | ~28 | Magic-byte detection, JPEG/PNG boundaries |
| Integration | 126 | The real HTTP contract end to end |

The integration tests use `WebApplicationFactory<Program>` and give each test class its own throw-away
PostgreSQL database, dropping it on dispose. They cover the things unit tests cannot: byte-identical
`401` bodies, `application/problem+json` media types, `Location` headers, real token rotation against
real storage, rate-limit windows, and cascade deletes.

Test parallelisation is disabled at assembly level because building several web hosts simultaneously
deadlocks the test host infrastructure; each class still gets an isolated database, so independence is
preserved.

---

## 8. Frontend

The dashboard is plain HTML, CSS and JavaScript served from `wwwroot` — no framework and no build
step, which keeps the reviewer's setup to a single `docker compose up`. It uses a small `fetch`
wrapper that transparently rotates the refresh token on a `401` and retries once, and it renders
authenticated images through blob URLs because an `<img src>` cannot carry an `Authorization` header.
The dashboard itself is public and reads everything from the API, so there is no hardcoded data.
