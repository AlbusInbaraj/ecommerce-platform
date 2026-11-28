# Microservices Design

| | |
|---|---|
| **Status** | Draft v0.2 (laptop-scale edition), awaiting review |
| **Date** | 2026-11-17 |
| **Related** | [SYSTEM_ARCHITECTURE.md](SYSTEM_ARCHITECTURE.md), [DATABASE_DESIGN.md](DATABASE_DESIGN.md), [API_DESIGN.md](API_DESIGN.md) |

---

## 1. Decomposition approach

Services are cut along **bounded contexts**, then **consolidated to fit the laptop**: contexts that are closely related, or that would add little learning value as separate processes, become **modules inside one service**.

Criteria used to decide what stays a separate service:

1. **Different consistency boundary or external integration** (Payment: provider boundary).
2. **Needed to keep a real distributed-systems lesson** (the saga across Ordering, Catalog and Payment; event replicas in Customer; pure event consumer in Notification).
3. **Different actor or data sensitivity** (Customer holds personal data).
4. **Low runtime cost** is no longer free: every extra .NET process costs ~150–220 MB RAM and CPU at start-up.

### 1.1 From 10 contexts to 5 services

| v0.1 service | v0.2 home | Why |
|---|---|---|
| Catalog | **Catalog** › Products module | n/a |
| Inventory | **Catalog** › Inventory module | Stock belongs to "what we sell". Still a **separate saga participant** (Ordering → Catalog commands), so the lesson is kept |
| Review | **Catalog** › Reviews module | Ratings are shown with products; the rating replica becomes an in-process event |
| Customer | **Customer** › Profiles module | n/a |
| Basket | **Customer** › Basket module | Cart and wishlist are per-customer data; it keeps the **event-replica lesson** (product snapshots from Catalog events) |
| Ordering | **Ordering** › Orders module | n/a |
| Promotion | **Ordering** › Promotions module | Coupons are used only at checkout; reserving them in the order transaction is simpler **and** more correct |
| Shipping | **Ordering** › Shipping module | Shipments follow orders 1:1; the cancel-vs-dispatch race disappears (one transaction) |
| Payment | **Payment** | External provider boundary; saga participant |
| Notification | **Notification** | Pure consumer (choreography); SignalR hub |

### 1.2 Context map (v0.2)

```mermaid
flowchart LR
    KC["Keycloak<br/>identity"]
    CUS["Customer<br/>Profiles | Basket"]
    CAT["Catalog<br/>Products | Inventory | Reviews"]
    ORD["Ordering<br/>Orders | Promotions | Shipping"]
    PAY["Payment"]
    NTF["Notification"]
    MOCK["Mock payment provider"]
    KC -->|"identity claims"| CUS
    CAT -->|"product events"| CUS
    CAT -->|"pricing quote (sync)"| ORD
    ORD <-->|"stock commands / replies"| CAT
    ORD <-->|"payment commands / replies"| PAY
    ORD -->|"order confirmed"| CUS
    ORD -->|"order delivered"| CAT
    PAY -->|"anti-corruption layer"| MOCK
    CUS & ORD & PAY & CAT -->|"events"| NTF
```

## 2. Standard service anatomy

### 2.1 Projects per service (4) and dependency rule

```mermaid
flowchart TB
    api["X.Api<br/>endpoints, auth policies, Program.cs"]
    inf["X.Infrastructure<br/>DbContext, migrations, repositories,<br/>Wolverine, cache, storage, HTTP clients"]
    app["X.Application<br/>use cases per module, DTOs, validators,<br/>ports, module facades"]
    dom["X.Domain<br/>aggregates, value objects, domain events,<br/>one folder per module"]
    con["ECommerce.Contracts<br/>shared integration events and commands"]
    api --> app
    api --> inf
    inf --> app
    app --> dom
    app --> con
    inf --> con
```

| Rule | Enforced by |
|---|---|
| Domain references only `BuildingBlocks.Core` | Architecture tests |
| Application never references EF Core, Wolverine or ASP.NET Core | Architecture tests |
| A service never references another service's projects (only `ECommerce.Contracts`) | Architecture tests |
| **Module A never uses module B's types except B's facade interface and public DTOs** | Architecture tests (namespace rules) |
| Contracts contain only records and enums | Architecture tests |

### 2.2 Inside a service (example: Catalog)

```text
Catalog.Domain/
  Products/     Product.cs (aggregate), ProductVariant.cs, Category.cs, Brand.cs, Events/
  Inventory/    StockItem.cs (aggregate), StockReservation.cs (aggregate), Events/
  Reviews/      Review.cs (aggregate), ProductRatingSummary.cs, Events/
  Common/       Money.cs, Sku.cs, Slug.cs
Catalog.Application/
  Products/     CreateProduct/, PublishProduct/, SearchProducts/, GetProductBySlug/, PricingQuote/
  Inventory/    ReserveStock/, CommitStock/, ReleaseStock/, AdjustStock/, IInventoryModule.cs (facade)
  Reviews/      SubmitReview/, ModerateReview/, GetProductReviews/, IReviewsModule.cs (facade)
  Abstractions/ repositories, IImageStorage, IIntegrationEventPublisher
Catalog.Infrastructure/
  Persistence/  CatalogDbContext.cs (schemas: catalog, inventory, reviews), Configurations/{Products,Inventory,Reviews}/, Migrations/
  Messaging/    Wolverine setup, topology
  Storage/      FileSystemImageStorage.cs
Catalog.Api/
  Endpoints/    Products/, Inventory/, Reviews/ (public + admin groups)
  Program.cs
```

One `DbContext` per service, so a cross-module change within a service is **one local transaction** (e.g. a review approval updates the product rating in the same commit).

### 2.3 Patterns inside a service

| Concern | Pattern |
|---|---|
| Write side | Aggregates enforce invariants; repositories per aggregate; `SaveChanges` = unit of work |
| Read side (CQRS-lite) | Read-only query ports; `AsNoTracking()` projections / SQL for search |
| Dispatch | No mediator library; endpoints call handlers via `ICommandHandler<,>` / `IQueryHandler<,>`; validation via endpoint filters |
| Errors | `Result<T>` / `Error`; exceptions only for bugs and infrastructure |
| Module interaction | Facade interfaces + in-process domain events (same transaction) |
| Integration | Domain events → integration events via the outbox |
| Concurrency | `xmin` optimistic concurrency |

### 2.4 Template checklist

- [ ] `AddServiceDefaults()`: OpenTelemetry, health, ProblemDetails, JWT auth, versioning, OpenAPI, JSON, **Workstation GC settings**
- [ ] `/health/live`, `/health/ready`
- [ ] Every endpoint explicitly `RequireAuthorization(...)` or `AllowAnonymous()` (test enforced)
- [ ] One DbContext, one schema per module, snake_case, Wolverine outbox, migration bundle target
- [ ] `tests/X.Tests` with `Unit/` and `Integration/` folders (traits `Category=Unit|Integration`)
- [ ] Dockerfile, Helm values, CI caller workflow, solution filter `filters/X.slnf`
- [ ] README: modules, endpoints, events

## 3. Service specifications

Paths are public gateway paths (`/api/v1/...`) unless marked internal. **Auth:** `Anon`, `Cust` (customer), `CatMgr` (admin/catalog-manager), `OrdMgr` (admin/order-manager), `Staff` (any staff role), `Mod` (admin/support), `Admin`, `Svc` (internal-service).

---

### 3.1 Catalog service: Products, Inventory, Reviews

**Responsibility:** what we sell, how many we have, and what customers think of it.

#### Products module (schema `catalog`)

| Element | Key invariants |
|---|---|
| `Product` aggregate (variants, images) | ≥ 1 active variant to publish; SKU unique; price > 0; compare-at > price; slug unique; lifecycle Draft → Active → Archived |
| `Category` aggregate | Depth ≤ 3; slug unique |
| `Brand` aggregate | Name and slug unique |

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/products` | Anon | Search and list: `q`, `categorySlug`, `brandId[]`, `minPrice`, `maxPrice`, `minRating`, `inStock`, `options[size]`, `sort`, `page`, `pageSize` |
| GET | `/products/suggest?q=` | Anon | Autocomplete |
| GET | `/products/{idOrSlug}` | Anon | Detail: variants, images, rating summary, stock status |
| GET | `/categories`, `/categories/{slug}`, `/brands` | Anon | Navigation data |
| GET | `/media/**` | Anon | Product images (static files, immutable caching) |
| GET/POST | `/admin/products` | CatMgr | Admin list / create (Draft) |
| GET/PUT | `/admin/products/{id}` | CatMgr | Get / update (`If-Match`) |
| POST | `/admin/products/{id}/publish` · `/archive` | CatMgr | Lifecycle |
| POST/PUT | `/admin/products/{id}/variants[/{variantId}]` | CatMgr | Variants |
| POST/PUT/DELETE | `/admin/products/{id}/images[/{imageId}]` | CatMgr | Images (multipart upload) |
| POST/PUT/DELETE | `/admin/categories[/{id}]`, `/admin/brands[/{id}]` | CatMgr | Taxonomy |
| POST | `/internal/v1/pricing/quote` | Svc | Prices, active flags, product and category ids for variant ids (used by Ordering) |
| GET | `/internal/v1/products/snapshot?page=` | Svc | Paged state for replica rebuilds (used by Customer) |

#### Inventory module (schema `inventory`)

| Element | Key invariants |
|---|---|
| `StockItem` aggregate | `on_hand ≥ 0`, `reserved ≥ 0`, `reserved ≤ on_hand`; every change writes a `StockMovement` |
| `StockReservation` aggregate | One per order; all-or-nothing; expires after 15 min unless committed |

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/inventory/availability?variantId=…` | Anon | Status and quantity hint |
| GET | `/admin/inventory` | CatMgr | List with `lowStock`, `q`, paging |
| GET | `/admin/inventory/{sku}`, `/admin/inventory/{sku}/movements` | CatMgr | Detail, ledger |
| POST | `/admin/inventory/{sku}/receipts` · `/adjustments` | CatMgr | Receive or adjust with a reason |
| PUT | `/admin/inventory/{sku}/threshold` | CatMgr | Low-stock threshold |

Stock items are created **in-process** when a product is published (Products → Inventory facade). Stock status changes flow back to Products as an in-process event (updates `stock_status` / `in_stock`).

Background jobs: reservation expiry sweeper (every minute); nightly reservation reconciliation (report only).

#### Reviews module (schema `reviews`)

| Element | Key invariants |
|---|---|
| `Review` aggregate | Rating 1–5; one per (product, customer); only Approved reviews count |
| `ReviewEligibility` | Created from `ordering.order.delivered.v1` |
| `ProductRatingSummary` | Recomputed on moderation, edit or delete → in-process event → Products updates `average_rating`, `review_count` |

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/reviews?productId=&sort=&page=` · `/reviews/summary?productId=` | Anon | Approved reviews, distribution |
| GET | `/reviews/me` | Cust | My reviews + products I can review |
| POST | `/reviews` | Cust | Submit (403 if not eligible, 409 if duplicate) |
| PUT/DELETE | `/reviews/{id}` | Cust (owner) | Edit (back to Pending) / delete |
| GET | `/admin/reviews?status=Pending` | Mod | Moderation queue |
| POST | `/admin/reviews/{id}/approve` · `/reject` | Mod | Moderate |

#### Catalog messaging

| Direction | Message | Counterpart |
|---|---|---|
| Publishes | `catalog.product.published.v1`, `catalog.product.updated.v1`, `catalog.product.price-changed.v1`, `catalog.product.archived.v1` | Customer (Basket) |
| Handles (commands) | `catalog.reserve-stock.v1`, `catalog.commit-stock.v1`, `catalog.release-stock.v1` | from Ordering |
| Publishes (replies) | `catalog.stock.reserved.v1`, `catalog.stock.reservation-failed.v1` | Ordering |
| Publishes | `catalog.stock.low-detected.v1` | Notification (staff alert) |
| Consumes | `ordering.order.delivered.v1` → review eligibility; `customer.customer.deleted.v1` → anonymise reviews | |

**Database:** `catalog_db`. **Scaling:** 1 replica (HPA 1 → 2 in the k3d lab). Uses Redis (HybridCache).

---

### 3.2 Customer service: Profiles, Basket

**Responsibility:** everything that belongs to a shopper's account.

#### Profiles module (schema `customer`)

Keycloak owns credentials, email, name, verification and MFA. Customer owns the commerce profile and mirrors email and name from token claims. **Just-in-time provisioning:** the SPA calls `GET /customers/me` after login; Customer upserts the row from token claims and publishes `CustomerRegistered` the first time.

| Method | Path | Auth | Description |
|---|---|---|---|
| GET / PUT | `/customers/me` | Cust | Profile (JIT) / update phone etc. |
| GET / POST | `/customers/me/addresses` | Cust | Address book |
| PUT / DELETE | `/customers/me/addresses/{id}` | Cust (owner) | Update / delete |
| POST | `/customers/me/addresses/{id}/default` | Cust (owner) | Default shipping or billing |
| DELETE | `/customers/me` | Cust | Account deletion (disables the Keycloak user via the Admin API, publishes `CustomerDeleted`) |
| GET | `/admin/customers?q=`, `/admin/customers/{id}` | Staff | Customer lookup |

#### Basket module (schema `basket`)

| Element | Key invariants |
|---|---|
| `Cart` aggregate | One per customer; ≤ 50 lines; 1–10 units per line; one line per variant |
| `Wishlist` aggregate | One per customer; one item per product |
| `ProductSnapshot` (replica) | Updated only if `incoming.version > stored.version` |

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/cart` | Cust | Cart with current prices, `priceChanged` / `unavailable` flags |
| POST | `/cart/items` | Cust | Add `{variantId, quantity}` |
| PATCH / DELETE | `/cart/items/{lineId}` | Cust | Change quantity / remove |
| DELETE | `/cart` | Cust | Clear |
| GET / POST | `/wishlist`, `/wishlist/items` | Cust | View / add `{productId}` |
| DELETE | `/wishlist/items/{productId}` | Cust | Remove |
| POST | `/wishlist/items/{productId}/move-to-cart` | Cust | Move |

#### Customer messaging

| Direction | Message |
|---|---|
| Publishes | `customer.customer.registered.v1`, `customer.customer.updated.v1`, `customer.customer.deleted.v1` |
| Consumes | `catalog.product.*` → snapshots (Basket); `ordering.order.confirmed.v1` → remove purchased lines (Basket) |

**Database:** `customer_db`. **Outbound sync:** Keycloak Admin API (deletion only) as service account `svc-customer` with `manage-users`.

---

### 3.3 Ordering service: Orders, Promotions, Shipping

**Responsibility:** turning intent into a binding order, applying discounts, orchestrating the checkout saga, and fulfilling the order.

#### Orders module (schema `ordering`)

| Element | Key invariants |
|---|---|
| `Order` aggregate (lines, address, totals, status history) | Lines and prices immutable after placement; `grandTotal = subtotal − discount + shipping + tax`; valid transitions only |
| `CheckoutSaga` (id = orderId) | States AwaitingStock → AwaitingPayment → Completed / Failed |
| `IdempotencyRecord` | One per (customerId, Idempotency-Key) |

| Method | Path | Auth | Description |
|---|---|---|---|
| POST | `/checkout/preview` | Cust | Totals breakdown incl. coupon result and shipping |
| POST | `/orders` | Cust | Place order (**`Idempotency-Key` required**) → 202 |
| GET | `/orders`, `/orders/{id}` | Cust (owner) | My orders, detail + history + shipment tracking |
| POST | `/orders/{id}/cancel` | Cust (owner) | Cancel if Confirmed and not dispatched |
| GET | `/admin/orders`, `/admin/orders/{id}` | OrdMgr, Staff (read) | Filters, keyset paging, saga state |
| POST | `/admin/orders/{id}/cancel` | OrdMgr | Cancel with reason |
| GET | `/admin/orders/stats?from=&to=&groupBy=day` | Staff | Dashboard KPIs |

#### Promotions module (schema `promotion`)

| Element | Key invariants |
|---|---|
| `Promotion` aggregate (targets) | Percentage 0–100; fixed > 0; validity window; scope Order/Category/Product |
| `Coupon` aggregate (redemptions) | Code unique (case-insensitive); `times_redeemed ≤ usage_limit`; per-customer limit; one redemption per order |

Coupon usage is reserved **in the order-placement transaction** (`UPDATE … SET times_redeemed = times_redeemed + 1 WHERE … AND times_redeemed < usage_limit`), confirmed when payment succeeds, and released on failure or cancellation.

| Method | Path | Auth | Description |
|---|---|---|---|
| GET/POST | `/admin/promotions` | CatMgr | List / create |
| GET/PUT | `/admin/promotions/{id}` | CatMgr | Detail / update (`If-Match`) |
| POST | `/admin/promotions/{id}/activate` · `/deactivate` | CatMgr | Toggle |
| POST | `/admin/promotions/{id}/coupons` | CatMgr | Create or bulk-generate codes |
| GET | `/admin/coupons/{code}/redemptions` | CatMgr | History |

#### Shipping module (schema `shipping`)

| Element | Key invariants |
|---|---|
| `ShippingMethod` | Code unique; rates ≥ 0 |
| `Shipment` aggregate (lines, tracking events) | One per order; Pending → Packed → Dispatched → InTransit → Delivered, or Pending/Packed → Cancelled; dispatch needs carrier + tracking number |

A shipment is created **in-process when the order is confirmed** (same transaction). Dispatch and delivery update the order status in the same transaction and publish `OrderShipped` / `OrderDelivered`. A **mock carrier** background job advances Dispatched → InTransit → Delivered on a schedule.

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/shipping/methods` | Anon | Active methods, rates, estimates |
| GET | `/admin/shipments?status=` | OrdMgr | Work queue |
| POST | `/admin/shipments/{id}/pack` · `/dispatch` · `/deliver` | OrdMgr | Fulfilment actions |
| GET/POST/PUT | `/admin/shipping-methods[/{id}]` | Admin | Manage methods |

#### Ordering messaging

| Direction | Message | Counterpart |
|---|---|---|
| Sync call | `POST /internal/v1/pricing/quote` | Catalog |
| Sends commands | `catalog.reserve-stock.v1`, `catalog.commit-stock.v1`, `catalog.release-stock.v1` | Catalog |
| Sends commands | `payment.process-payment.v1`, `payment.refund-payment.v1` | Payment |
| Consumes replies | `catalog.stock.reserved.v1` / `reservation-failed.v1`, `payment.payment.succeeded.v1` / `failed.v1` / `refunded.v1` | |
| Publishes | `ordering.order.confirmed.v1`, `ordering.order.cancelled.v1`, `ordering.order.shipped.v1`, `ordering.order.delivered.v1` | Customer, Notification, Catalog |
| Consumes | `customer.customer.deleted.v1` → pseudonymise addresses | |

**Database:** `ordering_db`. Promotions and shipping methods are cached in memory.

---

### 3.4 Payment service

**Responsibility:** moving money through a provider port; an **anti-corruption layer** around the (mock) provider.

| Element | Key invariants |
|---|---|
| `Payment` aggregate (transactions) | One per order; Pending → Succeeded / Failed; refunds ≤ captured |
| `ProviderWebhookEvent` | Unique provider event id |

Mock provider tokens: `pm_mock_success`, `pm_mock_declined`, `pm_mock_insufficient_funds`, `pm_mock_timeout`, `pm_mock_error`; configurable latency (300–800 ms); provider idempotency keys.

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/payments?orderId=` | Cust (owner) | Payment status |
| GET | `/admin/payments`, `/admin/payments/{id}` | OrdMgr | List / detail |
| POST | `/admin/payments/{id}/refunds` | OrdMgr | Partial or full refund (`Idempotency-Key`) |
| POST | `/payments/webhooks/mock` | Anon + **HMAC** | Simulated provider callback |

**Messaging:** handles `payment.process-payment.v1`, `payment.refund-payment.v1`; publishes `payment.payment.succeeded.v1`, `payment.payment.failed.v1`, `payment.payment.refunded.v1`.
**Database:** `payment_db`.

---

### 3.5 Notification service

**Responsibility:** telling people what happened: email (Mailpit in all local environments), in-app notifications, real-time push.

| Element | Key invariants |
|---|---|
| `Notification` aggregate | Unique per (source message id, channel, recipient) |
| `Recipient` (replica) | From Customer events |
| `NotificationPreferences` | Transactional emails cannot be disabled |

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/notifications?unreadOnly=&page=` | Cust / Staff | In-app list |
| POST | `/notifications/{id}/read` · `/notifications/read-all` | Cust / Staff | Mark read |
| GET / PUT | `/notifications/preferences` | Cust | Preferences |
| WS | `/hubs/notifications` | Cust / Staff | SignalR (per-user group; staff groups by role) |
| GET | `/admin/notifications?status=Failed` | Admin | Delivery log |
| POST | `/admin/notifications/{id}/resend` | Admin | Retry |

| Consumed event | Recipient | Channels |
|---|---|---|
| `customer.customer.registered.v1` | Customer | Welcome email; upsert recipient |
| `customer.customer.updated.v1` / `deleted.v1` | n/a | Update / delete recipient |
| `ordering.order.confirmed.v1` | Customer; order-manager staff | Email + in-app + push; staff in-app "new order" |
| `ordering.order.cancelled.v1` | Customer | Email + in-app + push |
| `ordering.order.shipped.v1` | Customer | Email (tracking) + in-app + push |
| `ordering.order.delivered.v1` | Customer | Email ("leave a review") + in-app |
| `payment.payment.refunded.v1` | Customer | Email + in-app |
| `catalog.stock.low-detected.v1` | Catalog-manager staff | In-app + push |

**Database:** `notification_db`. One replica (a Redis backplane is enabled only if scaled out).

---

### 3.6 API Gateway (YARP)

| Function | Implementation |
|---|---|
| Routing | Path prefix → cluster (table below) |
| Early auth | JWT validation; anonymous routes listed; `/api/v1/admin/**` requires a staff role; services re-authorise |
| Rate limiting | Per IP (anonymous 60/min), per user (300/min), `POST /orders` 5/min |
| Header hygiene | Strip spoofable headers; add `X-Correlation-Id` |
| Blocking | `/internal/**`, `/health/**`; `/openapi/**` outside Development |
| WebSockets | SignalR hub proxy |

| Public prefix | Cluster |
|---|---|
| `/api/v1/products`, `/categories`, `/brands`, `/inventory`, `/reviews`, `/api/v1/admin/{products,categories,brands,inventory,reviews}`, `/media` | catalog |
| `/api/v1/customers`, `/cart`, `/wishlist`, `/api/v1/admin/customers` | customer |
| `/api/v1/checkout`, `/orders`, `/shipping`, `/api/v1/admin/{orders,shipments,shipping-methods,promotions,coupons}` | ordering |
| `/api/v1/payments`, `/api/v1/admin/payments` | payment |
| `/api/v1/notifications`, `/api/v1/admin/notifications`, `/hubs/notifications` | notification |

## 4. Message catalog

| Message | Kind | Producer | Consumers |
|---|---|---|---|
| `catalog.product.published.v1` / `updated.v1` / `price-changed.v1` / `archived.v1` | Event | Catalog | Customer |
| `catalog.reserve-stock.v1` / `commit-stock.v1` / `release-stock.v1` | Command | Ordering | Catalog |
| `catalog.stock.reserved.v1` / `reservation-failed.v1` | Reply | Catalog | Ordering |
| `catalog.stock.low-detected.v1` | Event | Catalog | Notification |
| `customer.customer.registered.v1` / `updated.v1` | Event | Customer | Notification |
| `customer.customer.deleted.v1` | Event | Customer | Catalog, Ordering, Notification |
| `ordering.order.confirmed.v1` | Event | Ordering | Customer, Notification |
| `ordering.order.cancelled.v1` / `shipped.v1` | Event | Ordering | Notification |
| `ordering.order.delivered.v1` | Event | Ordering | Catalog, Notification |
| `payment.process-payment.v1` / `refund-payment.v1` | Command | Ordering | Payment |
| `payment.payment.succeeded.v1` / `failed.v1` | Reply | Payment | Ordering |
| `payment.payment.refunded.v1` | Event | Payment | Ordering, Notification |

Each message gets a page in `docs/events/`.

## 5. Ownership summary

| Data | Owner (service › module) | Copies elsewhere |
|---|---|---|
| Product, variant, price, category | Catalog › Products | Customer › Basket (snapshot), Ordering (frozen order lines) |
| Stock | Catalog › Inventory | Catalog › Products (`stock_status`, in-process) |
| Ratings | Catalog › Reviews | Catalog › Products (in-process) |
| Customer email and name | Keycloak → Customer › Profiles | Notification (recipient replica), Ordering (snapshot per order) |
| Addresses | Customer › Profiles | Ordering (frozen per order and shipment) |
| Order, coupon redemption, shipment | Ordering | Catalog › Reviews (eligibility) |
| Payment | Payment | Ordering (`payment_status`) |

## 6. Split path (back to v0.1)

When more hardware is available, split in this order (most learning value first): **Inventory** (from Catalog), **Shipping** (from Ordering), **Basket** (from Customer), **Promotion** (from Ordering; coupon reservation becomes a saga step again), **Review** (from Catalog). For each: move module folders to a new service, replace the facade with messages or HTTP, move the schema to a new database with `pg_dump --schema`, and update gateway routes. The archived v0.1 MICROSERVICES_DESIGN.md describes the end state.
