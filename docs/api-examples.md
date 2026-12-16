# API examples

Concrete request/response pairs for every endpoint. All examples assume the API is running at
`http://localhost:8080` and that `jq` is available for readability.

```bash
BASE=http://localhost:8080
```

---

## 1. Register — `POST /api/auth/register`

```bash
curl -i -X POST $BASE/api/auth/register \
  -H 'Content-Type: application/json' \
  -d '{"username":"reviewer","password":"Secret123"}'
```

`201 Created` — note that **no tokens are returned** by design:

```json
{
  "id": "9c1f7a3e-2b4d-4e6f-8a90-1b2c3d4e5f60",
  "username": "reviewer",
  "createdAt": "2026-12-16T05:50:07.123Z"
}
```

| Case | Status | Body |
| --- | --- | --- |
| Duplicate username (case-insensitive) | `409` | ProblemDetails, `title: "Conflict."` |
| Username shorter than 3 characters | `400` | `errors.username` |
| Password without a digit | `400` | `errors.password` |
| More than 5 attempts per minute | `429` | `Retry-After` header |

---

## 2. Login — `POST /api/auth/login`

```bash
curl -s -X POST $BASE/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"username":"reviewer","password":"Secret123"}' | jq
```

```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "refreshToken": "3vJ8kQ2mR7xN...",
  "tokenType": "Bearer",
  "expiresAt": "2026-12-16T06:05:07.123Z",
  "expiresIn": 900,
  "refreshTokenExpiresAt": "2026-12-23T05:50:07.123Z"
}
```

A wrong password and an unknown username both return **the same bytes**:

```http
HTTP/1.1 401 Unauthorized
Content-Type: application/problem+json
X-Trace-Id: 0HN7Q2K9VJ1LU:00000002

{"type":"https://httpstatuses.io/401","title":"Unauthorized.","status":401,
 "detail":"Invalid username or password.","instance":"/api/auth/login"}
```

---

## 3. Refresh — `POST /api/auth/refresh`

```bash
curl -s -X POST $BASE/api/auth/refresh \
  -H 'Content-Type: application/json' \
  -d "{\"refreshToken\":\"$REFRESH\"}" | jq
```

Returns a new token pair. The old refresh token is now **dead**; replaying it returns `401` and
revokes every token of that user.

---

## 4. Logout — `POST /api/auth/logout`

```bash
curl -i -X POST $BASE/api/auth/logout \
  -H 'Content-Type: application/json' \
  -d "{\"refreshToken\":\"$REFRESH\"}"
```

`204 No Content`. Calling it twice is still `204`, and an unknown token is also `204` — logout is
idempotent and never leaks whether a token existed.

---

## 5. Create application — `POST /api/applications`

```bash
curl -i -X POST $BASE/api/applications \
  -H "Authorization: Bearer $ACCESS" \
  -H 'Content-Type: application/json' \
  -d '{
        "applicationNumber": "APP-2026-0001",
        "customerName": "Budi Santoso",
        "productCode": "LIFE-01",
        "premium": 1250.55
      }'
```

`201 Created` with `Location: /api/applications/{id}`:

```json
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
```

The status is always `Submitted` — it cannot be supplied here. Validation failures:

```json
{
  "type": "https://httpstatuses.io/400",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "detail": "The request payload failed validation.",
  "instance": "/api/applications",
  "errors": {
    "premium": ["Premium must have at most 2 decimal places."]
  },
  "traceId": "0HN7Q2K9VJ1LU:00000003"
}
```

---

## 6. List applications — `GET /api/applications`

```bash
curl -s "$BASE/api/applications?page=2&pageSize=5&status=Submitted&sort=createdAt%20desc" \
  -H "Authorization: Bearer $ACCESS" | jq
```

```json
{
  "data": [ { "id": "...", "applicationNumber": "APP-2026-0002", "status": "Submitted" } ],
  "page": 2,
  "pageSize": 5,
  "totalItems": 12,
  "totalPages": 3,
  "hasPreviousPage": true,
  "hasNextPage": true
}
```

An empty result is still `200` with `"data": []`. Invalid query parameters return `400` naming the
offending field:

```bash
curl -s "$BASE/api/applications?pageSize=101" -H "Authorization: Bearer $ACCESS" | jq .errors
# { "pageSize": ["pageSize must be between 1 and 100."] }
```

---

## 7. Get one — `GET /api/applications/{id}`

```bash
curl -s $BASE/api/applications/3f2b1c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d \
  -H "Authorization: Bearer $ACCESS" | jq
```

Unknown id → `404` with `title: "Resource not found."`.

---

## 8. Update — `PUT /api/applications/{id}`

```bash
curl -i -X PUT $BASE/api/applications/3f2b1c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d \
  -H "Authorization: Bearer $ACCESS" \
  -H 'Content-Type: application/json' \
  -d '{
        "applicationNumber": "APP-2026-0001",
        "customerName": "Budi Santoso",
        "productCode": "LIFE-01",
        "premium": 1300.00,
        "status": "Underwriting"
      }'
```

`200 OK`. Omitting `status` leaves it unchanged. An illegal transition is a `400` and the record is
left untouched:

```json
{
  "status": 400,
  "title": "Business rule violation.",
  "detail": "Invalid status transition from 'Submitted' to 'Approved'. Allowed next status(es): Underwriting, Rejected."
}
```

---

## 9. Delete — `DELETE /api/applications/{id}`

```bash
curl -i -X DELETE $BASE/api/applications/3f2b1c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d \
  -H "Authorization: Bearer $ACCESS"
```

`204 No Content`, and any images belonging to it are deleted too. A second call returns `404`.

---

## 10. Upload image — `POST /api/applications/{id}/images`

```bash
curl -i -X POST $BASE/api/applications/3f2b1c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d/images \
  -H "Authorization: Bearer $ACCESS" \
  -F "file=@./ktp.png;type=image/png"
```

`201 Created`:

```json
{
  "id": "7a8b9c0d-1e2f-4a3b-9c8d-7e6f5a4b3c2d",
  "applicationId": "3f2b1c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d",
  "fileName": "ktp.png",
  "contentType": "image/png",
  "fileSize": 48213,
  "createdAt": "2026-12-16T05:52:11.456Z",
  "url": "/api/images/7a8b9c0d-1e2f-4a3b-9c8d-7e6f5a4b3c2d"
}
```

| Case | Status |
| --- | --- |
| File is actually a PDF renamed to `.png` | `400` — magic bytes do not match |
| Larger than 5 MB | `413` — `title: "Payload too large."` |
| No `file` part in the form | `400` — `errors.file` |
| Unknown application id | `404` |

---

## 11. List images — `GET /api/applications/{id}/images`

```bash
curl -s $BASE/api/applications/3f2b1c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d/images \
  -H "Authorization: Bearer $ACCESS" | jq
```

```json
{
  "data": [
    { "id": "7a8b9c0d-...", "fileName": "ktp.png", "contentType": "image/png", "fileSize": 48213 }
  ]
}
```

Metadata only — the binary payload is never inlined.

---

## 12. Get image content — `GET /api/images/{imageId}`

```bash
curl -s $BASE/api/images/7a8b9c0d-1e2f-4a3b-9c8d-7e6f5a4b3c2d \
  -H "Authorization: Bearer $ACCESS" --output ktp.png
```

Returns the raw bytes with the stored content type. Because an `<img src>` cannot send an
`Authorization` header, the dashboard fetches this endpoint and renders a blob URL instead.

---

## 13. Delete image — `DELETE /api/images/{imageId}`

```bash
curl -i -X DELETE $BASE/api/images/7a8b9c0d-1e2f-4a3b-9c8d-7e6f5a4b3c2d \
  -H "Authorization: Bearer $ACCESS"
```

`204 No Content`; unknown id → `404`.

---

## Dashboard (public, no token)

```bash
# Counters
curl -s $BASE/api/dashboard/summary | jq
```

```json
{
  "totalApplications": 25,
  "submitted": 8,
  "underwriting": 6,
  "approved": 7,
  "rejected": 4
}
```

```bash
# Paged table
curl -s "$BASE/api/dashboard/applications?page=1&pageSize=10&status=Approved&sort=createdAt%20desc" | jq

# Summary + first page in one call
curl -s $BASE/api/dashboard | jq '{summary, firstPage: .applications.page}'
```

Sending a valid **admin** token also works; a valid token belonging to a non-admin user returns `403`.

---

## Security checks worth trying

```bash
# 1. No token -> 401
curl -i $BASE/api/applications

# 2. Tampered signature -> 401
curl -i $BASE/api/applications -H "Authorization: Bearer ${ACCESS}x"

# 3. Refresh token used as an access token -> 401 (token_type claim is checked)
curl -i $BASE/api/applications -H "Authorization: Bearer $REFRESH"

# 4. Brute force -> 429 with Retry-After
for i in $(seq 1 12); do
  curl -s -o /dev/null -w "%{http_code} " -X POST $BASE/api/auth/login \
    -H 'Content-Type: application/json' \
    -d '{"username":"nobody","password":"Wrong123"}'
done; echo
```
