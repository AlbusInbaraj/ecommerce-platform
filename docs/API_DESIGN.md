# API Design

| | |
|---|---|
| **Status** | Draft v0.2 (laptop-scale edition), awaiting review |
| **Date** | 2026-11-17 |
| **Related** | [MICROSERVICES_DESIGN.md](MICROSERVICES_DESIGN.md) (endpoint lists per service), [SECURITY_DESIGN.md](SECURITY_DESIGN.md) |

> **v0.2 note:** API conventions are unchanged by the laptop-scale reduction. Public paths stay resource-oriented, so the consolidation from 10 to 5 services is invisible to clients (only the gateway route table changed). The only internal endpoints are Catalog's `/internal/v1/pricing/quote` and `/internal/v1/products/snapshot`.

---

## 1. Principles

1. **Resource-oriented REST** for queries and simple CRUD. **Task-based endpoints** (`POST /orders/{id}/cancel`, `POST /products/{id}/publish`) for domain operations, instead of letting clients PATCH a `status` field.
2. **The public API hides the topology.** Clients see `/api/v1/products` and `/api/v1/orders`, not service names. The gateway maps prefixes to services.
3. **Contracts are explicit DTOs.** Entities are never serialised directly.
4. **Consistent everywhere.** The same pagination, errors, naming and headers in every service, provided by `BuildingBlocks.Web`.
5. **The server is the source of truth for money.** Clients display totals; they never compute authoritative ones.

## 2. URL and naming conventions

| Rule | Example |
|---|---|
| Base path `/api/v{major}` | `/api/v1/products` |
| Plural nouns for collections, kebab-case segments | `/api/v1/shipping-methods` |
| Resource by ID or slug | `/api/v1/products/{idOrSlug}` |
| Sub-resources for ownership | `/api/v1/customers/me/addresses/{id}` |
| `me` alias for the current user | `/api/v1/customers/me` |
| Actions as verbs under a resource (POST) | `/api/v1/orders/{id}/cancel` |
| Admin surface separated by prefix | `/api/v1/admin/orders` |
| Internal (service-to-service, not routed by the gateway) | `/internal/v1/pricing/quote` |
| Query parameters camelCase | `?pageSize=24&minPrice=10` |
| JSON properties camelCase | `{ "orderNumber": "ORD-2026-000123" }` |

## 3. HTTP methods and status codes

| Method | Use | Idempotent | Typical success |
|---|---|---|---|
| GET | Read | Yes | 200 (304 with `If-None-Match`) |
| POST | Create, or execute an action | **No** (use `Idempotency-Key` where it matters) | 201 + `Location`, 200, or 202 |
| PUT | Full replacement of a client-editable resource | Yes | 200 (or 204) |
| PATCH | Partial update. Used sparingly (cart line quantity) with a simple JSON body | No (treated as such) | 200 |
| DELETE | Remove | Yes | 204 |

| Status | Meaning in this API |
|---|---|
| 200 OK | Success with body |
| 201 Created | Resource created; `Location` header points to it |
| 202 Accepted | Async processing started (order placement); body includes a status URL |
| 204 No Content | Success without body |
| 304 Not Modified | Conditional GET matched the ETag |
| 400 Bad Request | Malformed request or **validation errors** (field-level `errors`) |
| 401 Unauthorized | Missing, invalid or expired token |
| 403 Forbidden | Authenticated but not allowed (role, ownership, or not eligible, e.g. reviewing an unpurchased product) |
| 404 Not Found | Not found **or not visible to this caller** (never reveal existence of others' resources) |
| 409 Conflict | State conflict: invalid transition (cancel a shipped order), duplicate (second review), price changed at checkout, idempotency key reused with a different body |
| 412 Precondition Failed | `If-Match` ETag mismatch (concurrent edit) |
| 415 Unsupported Media Type | Wrong content type on upload |
| 422 Unprocessable Content | Well-formed and valid, but violates a business rule (coupon expired, product unavailable, exceeds max quantity) |
| 428 Precondition Required | `If-Match` or `Idempotency-Key` missing where required |
| 429 Too Many Requests | Rate limited; `Retry-After` header set |
| 500 Internal Server Error | Unexpected bug. Generic message plus `traceId` |
| 503 Service Unavailable | Dependency unavailable (circuit open). `Retry-After` header set |

## 4. Request and response structure

### 4.1 General JSON rules

- `System.Text.Json`, camelCase, **enums as strings** (`"status": "Confirmed"`).
- Timestamps are ISO 8601 UTC with `Z`: `"placedAt": "2026-11-10T14:03:27Z"`.
- IDs are UUID strings (v7). Human-friendly identifiers (`orderNumber`, `slug`, `sku`) are provided alongside.
- **Money** is always an object: `{ "amount": 89.99, "currency": "USD" }`. `amount` is a JSON number with at most 2 decimals, read into C# `decimal`.
- `null` fields are serialised explicitly (predictable TypeScript types). Empty collections are `[]`, never `null`.
- Max JSON request body: 1 MB (uploads: 5 MB per image).

### 4.2 Single resource

```json
{
  "id": "01933b7e-8f2a-7c4d-9b1e-3f5a2c8d9e10",
  "slug": "trail-running-shoe-x2",
  "name": "Trail Running Shoe X2",
  "description": "…",
  "brand": { "id": "01933b7e-…", "name": "Northpeak", "slug": "northpeak" },
  "category": { "id": "…", "name": "Running", "slug": "running", "path": ["footwear", "running"] },
  "images": [ { "url": "/media/products/01933b7e-…/a1b2c3.webp", "altText": "Side view", "isPrimary": true } ],
  "variants": [
    {
      "id": "01933b7e-9a01-7b2c-8d3e-4f5a6b7c8d9e",
      "sku": "SHOE-X2-42-BLK",
      "name": "42 / Black",
      "options": { "size": "42", "color": "Black" },
      "price": { "amount": 89.99, "currency": "USD" },
      "compareAtPrice": { "amount": 119.99, "currency": "USD" },
      "stockStatus": "InStock"
    }
  ],
  "rating": { "average": 4.6, "count": 128 }
}
```

Response headers: `ETag: "<version>"`, `Cache-Control: public, max-age=60` (public catalog only).

### 4.3 Collections (offset pagination)

```http
GET /api/v1/products?categorySlug=running&brandId=…&brandId=…&minPrice=50&maxPrice=150&inStock=true&sort=-rating&page=2&pageSize=24
```

```json
{
  "items": [ { "id": "…", "slug": "…", "name": "…", "primaryImageUrl": "…", "price": { "amount": 89.99, "currency": "USD" }, "rating": { "average": 4.6, "count": 128 }, "stockStatus": "InStock" } ],
  "page": 2,
  "pageSize": 24,
  "totalCount": 312,
  "totalPages": 13
}
```

- `page` starts at 1. `pageSize` defaults to 20, max 100 (400 if exceeded).
- Collection items use a **summary DTO** (`ProductSummaryResponse`), lighter than the detail DTO.

### 4.4 Collections (keyset/cursor pagination)

Used for large or append-heavy lists (admin orders, notifications, stock movements):

```json
{
  "items": [ … ],
  "nextCursor": "eyJwbGFjZWRBdCI6IjIwMjYtMTEtMTBUMTQ6MDM6MjdaIiwiaWQiOiIwMTkzLi4uIn0",
  "hasMore": true
}
```

The cursor is an opaque base64url string encoding the last sort key and id. The client passes `?cursor=…` back unchanged.

### 4.5 Filtering and sorting

| Rule | Detail |
|---|---|
| Explicit, typed filter parameters per endpoint | `status=Confirmed`, `from=2026-11-01`, `minPrice=10`. **No generic filter language** (prevents expensive or unsafe queries and keeps every filter backed by an index) |
| Multi-value | Repeat the parameter: `brandId=a&brandId=b` (OR within a field, AND across fields) |
| Ranges | `min*/max*` or `from/to` (inclusive from, exclusive to for dates) |
| Free text | `q=` (search endpoints only) |
| Sorting | `sort=field` ascending, `sort=-field` descending, comma-separated for secondary keys. **Whitelisted per endpoint** (e.g. products: `relevance`, `price`, `newest`, `rating`). Unknown field → 400 |
| Defaults | Documented per endpoint (products: `relevance` when `q` is present, otherwise `newest`) |

## 5. DTO conventions

| Kind | Naming | Location | Notes |
|---|---|---|---|
| HTTP request | `CreateProductRequest`, `UpdateVariantRequest`, `PlaceOrderRequest` | `*.Api` | `record` types; mapped to Application commands |
| Query parameters | `ProductSearchParameters` | `*.Api` | Bound with `[AsParameters]` |
| Command / query | `CreateProductCommand`, `SearchProductsQuery` | `*.Application` | Transport-independent |
| Response | `ProductResponse`, `ProductSummaryResponse`, `OrderDetailResponse` | `*.Application` (query results) | Immutable records; no entities, no EF types |
| Shared shapes | `MoneyDto`, `PagedResponse<T>`, `CursorPagedResponse<T>`, `AddressDto` | `BuildingBlocks.Application` | |

Rules: DTOs carry **no behaviour**; nullable reference types reflect optionality; response DTOs never expose internal fields (`xmin`, `created_by`, internal status codes); admin and public responses are **different DTOs** when their content differs.

## 6. Validation

| Layer | What is validated | Tool | Failure → |
|---|---|---|---|
| Model binding | JSON shape, types, required route parameters | ASP.NET Core | 400 |
| Request validation | Field rules: lengths, ranges, formats, required fields, collection sizes | **FluentValidation** validators, run by an endpoint filter before the handler | 400 with `errors` dictionary |
| Application rules | Rules needing data: product exists and is active, coupon valid, cart limit | Handler → `Result.Failure(Error)` | 422 / 404 / 409 |
| Domain invariants | Aggregate consistency (price > 0, valid transition) | Domain methods return `Result`, or throw `DomainException` for programming errors | 422 / 409 |
| Database | Constraints as the final guard | PostgreSQL | Mapped: unique violation → 409; check violation → 422 (logged as a bug signal) |

Validation messages are in English. Each error also has a stable **error code**, so the frontend can localise later.

## 7. Error handling: Problem Details (RFC 9457)

Every non-2xx response has `Content-Type: application/problem+json`:

```json
{
  "type": "https://docs.example.com/errors/validation",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "detail": "The request contains invalid fields.",
  "instance": "/api/v1/admin/products",
  "code": "common.validation_failed",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
  "errors": {
    "name": ["'Name' must not be empty."],
    "variants[0].price.amount": ["'Price' must be greater than 0."]
  }
}
```

Business error example (price changed at checkout):

```json
{
  "type": "https://docs.example.com/errors/ordering/price-changed",
  "title": "Prices have changed since you reviewed your order.",
  "status": 409,
  "code": "ordering.price_changed",
  "traceId": "…",
  "currentTotals": { "subtotal": { "amount": 99.99, "currency": "USD" }, "grandTotal": { "amount": 104.99, "currency": "USD" } }
}
```

| Rule | Detail |
|---|---|
| `code` | Stable, machine-readable, `{service}.{error}` (e.g. `inventory.insufficient_stock`, `promotion.coupon_expired`). Catalogued in `docs/` |
| `traceId` | Always present. Users can quote it to support; it links to the trace in Grafana |
| Unexpected exceptions | Global `IExceptionHandler` → 500 with a generic title. **No stack traces or exception messages** outside Development |
| Mapping | `Error` types (`NotFound`, `Validation`, `Conflict`, `BusinessRule`, `Forbidden`) map to status codes in one place (`BuildingBlocks.Web`) |
| Logging | 4xx logged at Information (no body); 5xx at Error with exception |

## 8. Concurrency control (ETags)

- GET of an editable resource returns `ETag: "<xmin>"`.
- Admin `PUT` and state-changing `POST` actions on editable resources **require** `If-Match`. Missing → 428; mismatch → 412 with the current representation link.
- This prevents lost updates when two staff members edit the same product or promotion.

## 9. Idempotency

| Endpoint | Requirement |
|---|---|
| `POST /api/v1/orders` | `Idempotency-Key` header **required** (UUID generated by the client per checkout attempt) |
| `POST /api/v1/admin/payments/{id}/refunds` | Required |
| Other POSTs | Optional; natural idempotency where possible (adding an existing wishlist item is a no-op) |

Behaviour (follows the IETF *Idempotency-Key* HTTP header draft):

1. Key scoped to `(customerId, key)`, stored with a SHA-256 hash of the request body, retained 24 h.
2. Same key and same body while the first request is **in progress** → 409 `common.request_in_progress`.
3. Same key and same body **after completion** → the **stored response** is replayed (same status and body), with header `Idempotent-Replayed: true`.
4. Same key with a **different body** → 422 `common.idempotency_key_reused`.

## 10. Asynchronous operations

Order placement is asynchronous because the saga may take seconds:

```http
POST /api/v1/orders
Idempotency-Key: 6f1c2b9e-1d1a-4a8e-9c3e-2b7f0a5d4e11
Authorization: Bearer eyJ…
Content-Type: application/json

{
  "lines": [ { "variantId": "01933b7e-9a01-7b2c-8d3e-4f5a6b7c8d9e", "quantity": 1 } ],
  "shippingAddress": { "recipientName": "Jane Doe", "line1": "1 Main St", "line2": null, "city": "Springfield", "region": "IL", "postalCode": "62701", "countryCode": "US", "phone": "+1 217 555 0100" },
  "shippingMethodCode": "STANDARD",
  "couponCode": "WELCOME10",
  "paymentMethodToken": "pm_mock_success",
  "expectedGrandTotal": { "amount": 80.99, "currency": "USD" }
}
```

```http
HTTP/1.1 202 Accepted
Location: /api/v1/orders/01933c10-…

{ "orderId": "01933c10-…", "orderNumber": "ORD-2026-000123", "status": "Pending" }
```

The client then polls `GET /api/v1/orders/{id}` (1 s interval, backoff to 5 s, stop after 60 s) or listens to the SignalR hub (`OrderStatusChanged`). Final states: `Confirmed` or `Cancelled` with `cancellationReason`.

## 11. Standard headers

| Header | Direction | Purpose |
|---|---|---|
| `Authorization: Bearer <JWT>` | Request | Access token |
| `Idempotency-Key` | Request | §9 |
| `If-Match` / `If-None-Match` | Request | §8 / conditional GET |
| `X-Correlation-Id` | Both | Business correlation (generated by the gateway if absent; echoed back) |
| `traceparent` / `tracestate` | Both | W3C trace context (OpenTelemetry) |
| `ETag`, `Location`, `Cache-Control` | Response | Standard semantics |
| `RateLimit-Limit`, `RateLimit-Remaining`, `RateLimit-Reset`, `Retry-After` | Response | Rate limiting (§14) |
| `Deprecation`, `Sunset`, `Link: <…>; rel="successor-version"` | Response | Version lifecycle (§12) |

## 12. API versioning

| Aspect | Decision |
|---|---|
| Scheme | **URL path, major version only** (`/api/v1`). Visible, cache-friendly, easy to route at the gateway |
| Library | `Asp.Versioning.Http` (API version sets on Minimal API route groups) |
| What is a breaking change | Removing or renaming a field or endpoint, changing a type or meaning, adding a required request field, changing status codes or error codes for existing cases |
| Non-breaking (no new version) | New endpoints, new optional request fields, new response fields, new enum values (**clients must tolerate unknown enum values**, documented) |
| Lifecycle | New major (`v2`) only for breaking changes, per resource group. `v1` stays at least 6 months after `v2` ships, announced with `Deprecation` and `Sunset` headers |
| Internal APIs | Versioned the same way (`/internal/v1`), but may change faster because all callers are in the monorepo (contract tests guard them) |

## 13. OpenAPI and API documentation

- Each service generates an **OpenAPI 3.1** document with the built-in `Microsoft.AspNetCore.OpenApi` generator at `/openapi/v1.json`.
- Interactive UI: **Scalar** (MIT) at `/scalar`, in Development and the local k3d environment only. It is configured with the Keycloak `api-docs` public client (Authorization Code + PKCE) so calls can be tried with a real token. Swagger UI can be used instead if preferred; both read the same document.
- Endpoints declare: summary, description, tags (by resource), request and response types, **all** possible ProblemDetails status codes, auth requirements, and examples for key operations.
- **CI checks:**
  1. The OpenAPI document is generated at build time (`Microsoft.Extensions.ApiDescription.Server`) and committed to `docs/api/<service>.openapi.json`.
  2. **oasdiff** (Apache 2.0) compares the PR's document with `main` and **fails on breaking changes** unless the PR is labelled `breaking-change-approved`.
  3. The frontend generates TypeScript **types** from these documents with `openapi-typescript` (P7), so frontend and backend cannot drift silently.

## 14. Rate limiting and request limits

| Scope | Limit | Where |
|---|---|---|
| Per IP, anonymous | 60 req/min, burst 20 | Gateway (also a coarse 300/min per IP at Traefik) |
| Per user (`sub`) | 300 req/min | Gateway |
| `POST /api/v1/orders` | 5/min per user | Gateway |
| `POST /api/v1/reviews` | 10/hour per user | Gateway |
| Auth endpoints | Keycloak brute-force detection | Keycloak |
| Body size | 1 MB JSON, 5 MB image | Kestrel and endpoint metadata |

Limits are configurable. 429 responses include `Retry-After`.

## 15. Caching

| Response | Header |
|---|---|
| Public catalog GETs (products, categories, brands, reviews) | `Cache-Control: public, max-age=60, stale-while-revalidate=120` + `ETag` |
| Authenticated responses | `Cache-Control: private, no-store` |
| Images (`/media/**`, served by Catalog) | `Cache-Control: public, max-age=31536000, immutable` (content-addressed file names) |

## 16. Endpoint definition example (Minimal API style)

Illustrative only. It shows the conventions every endpoint follows; it is not implementation code.

```csharp
var products = app.MapGroup("/api/v{version:apiVersion}/admin/products")
    .WithApiVersionSet(versionSet).HasApiVersion(1)
    .WithTags("Products (admin)")
    .RequireAuthorization(Policies.CatalogManagement);

products.MapPost("/", CreateProduct)
    .AddEndpointFilter<ValidationFilter<CreateProductRequest>>()
    .Produces<ProductResponse>(StatusCodes.Status201Created)
    .ProducesValidationProblem()
    .ProducesProblem(StatusCodes.Status409Conflict)
    .WithSummary("Create a product in Draft status");
```

## 17. API checklist for every new endpoint

- [ ] Correct method, path, and status codes from this document
- [ ] Explicit authorization policy **and** ownership check where a resource belongs to a user
- [ ] Request validator; documented error codes
- [ ] Pagination, filters and sort whitelisted (for collections)
- [ ] `ETag` / `If-Match` (editable resources) or `Idempotency-Key` (money-moving POSTs)
- [ ] OpenAPI metadata complete; oasdiff passes
- [ ] Integration test for success, validation failure, unauthorised (401), forbidden (403), and not-found or ownership (404)
