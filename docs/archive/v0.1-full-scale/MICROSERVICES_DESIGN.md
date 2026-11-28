# Microservices Design

| | |
|---|---|
| **Status** | Draft v0.1, awaiting review |
| **Date** | 2026-11-10 |
| **Related** | [SYSTEM_ARCHITECTURE.md](SYSTEM_ARCHITECTURE.md) (communication rules, saga, messaging), [DATABASE_DESIGN.md](DATABASE_DESIGN.md), [API_DESIGN.md](API_DESIGN.md) |

---

## 1. Decomposition approach

Services are cut along **bounded contexts** (Domain-Driven Design). The criteria, in order:

1. **Business capability:** does it answer a distinct business question ("what do we sell?", "what do we have?", "what was ordered?")?
2. **Data ownership:** does it own data that no other context should write?
3. **Consistency boundary:** must its invariants hold transactionally (e.g. stock never negative)?
4. **Rate of change and actors:** different people change it for different reasons (marketing vs warehouse vs finance).
5. **Scaling and failure profile:** read-heavy vs write-heavy; can it fail without stopping sales?

### 1.1 Context map

```mermaid
flowchart LR
    KC["Keycloak<br/>Identity (generic)"]
    CUS["Customer"]
    CAT["Catalog"]
    INV["Inventory"]
    BSK["Basket"]
    ORD["Ordering<br/>(core domain)"]
    PAY["Payment"]
    SHP["Shipping"]
    PRM["Promotion"]
    REV["Review"]
    NTF["Notification<br/>(generic)"]
    MOCKP["Payment provider<br/>(external, mocked)"]
    KC -->|"identity, conformist"| CUS
    CAT -->|"product events"| BSK
    CAT -->|"product events"| INV
    INV -->|"availability"| CAT
    REV -->|"ratings"| CAT
    CAT -->|"pricing quote, customer-supplier"| ORD
    PRM -->|"coupon evaluation"| ORD
    SHP -->|"shipping quote"| ORD
    ORD <-->|"saga commands / replies"| INV
    ORD <-->|"saga commands / replies"| PRM
    ORD <-->|"saga commands / replies"| PAY
    ORD -->|"order events"| SHP
    SHP -->|"shipment events"| ORD
    ORD -->|"order delivered"| REV
    PAY -->|"anti-corruption layer"| MOCKP
    ORD & SHP & PAY & CUS & INV -->|"events"| NTF
```

**Core domain:** Ordering (checkout and order lifecycle). **Supporting:** Catalog, Inventory, Basket, Payment, Shipping, Promotion, Review, Customer. **Generic:** Identity (bought in as Keycloak), Notification.

### 1.2 Final service list

| # | Service | Bounded context | Why it is a separate service |
|---|---|---|---|
| 1 | Catalog | What we sell | Read-heavy (≈80% of traffic), cached and scaled independently. Changed by merchandisers |
| 2 | Inventory | What we have | High-contention writes with strict invariants (no negative stock). Changed by warehouse staff |
| 3 | Basket | What the customer intends to buy | Per-customer, high-write, short-lived data. Must stay available when Ordering is down |
| 4 | Ordering | What was bought | Core transactional workflow and saga orchestrator. Strong consistency and audit |
| 5 | Payment | Money movement | External provider integration, sensitive data boundary, idempotency and reconciliation needs |
| 6 | Shipping | Fulfilment | Different actors (warehouse), carrier integration, lifecycle after payment |
| 7 | Promotion | Marketing rules | Rules change frequently. Usage limits need their own consistency boundary |
| 8 | Review | User-generated content | Moderation, spam exposure, different scaling. Must never block a sale |
| 9 | Customer | Commerce profile | Personal data (addresses, phone) with its own privacy lifecycle |
| 10 | Notification | Communication | Many consumers, retries, provider integration (SMTP), real-time hub |

### 1.3 Alternatives considered and rejected

| Alternative | Decision | Reason |
|---|---|---|
| Custom **Identity service** | Rejected → **Keycloak** | Auth is hard to get right. Keycloak gives OIDC, MFA, password policies, brute-force protection and an admin UI for free |
| Separate **Cart** and **Wishlist** services | Merged into **Basket** | Same actor, same product-snapshot replica, "move to cart" is a local operation. Two services would double the infrastructure for little value |
| Separate **Search service** (OpenSearch) | Deferred | PostgreSQL FTS meets v1 needs. Upgrade path documented (SYSTEM_ARCHITECTURE.md §11) |
| Separate **Pricing service** | Rejected | Prices live on variants in Catalog. No complex pricing rules in v1; discounts live in Promotion |
| **Admin service / admin BFF** | Rejected | "Admin" is a role, not a domain. Each service exposes `/admin` endpoints for its own data. The dashboard composes them client-side |
| **Reporting service** | Deferred | Ordering's SQL aggregates are enough for v1 KPIs. A reporting read model (fed by events) is possible later |
| Shipping merged into **Ordering** | Rejected | Different actors, lifecycle and external integration. Merging would make Ordering a god-service |
| Reviews merged into **Catalog** | Rejected (close call) | UGC moderation, spam and different scaling. Keeping it separate also stops review outages from affecting browsing. Merging is acceptable if you want fewer services |
| Promotion merged into **Ordering** | Rejected | Rules are managed by marketing, used before checkout, and usage limits need their own atomic counter |

## 2. Standard service anatomy

Every service follows the same template. Learn it once, reuse it ten times.

### 2.1 Layers and dependency rule

```mermaid
flowchart TB
    api["Catalog.Api<br/>Minimal API endpoints, auth policies,<br/>OpenAPI, Program.cs composition root"]
    inf["Catalog.Infrastructure<br/>EF Core DbContext, migrations, repositories,<br/>Wolverine config, HTTP clients, cache, S3"]
    app["Catalog.Application<br/>use cases: commands, queries, handlers,<br/>DTOs, validators, ports (interfaces)"]
    dom["Catalog.Domain<br/>aggregates, entities, value objects,<br/>domain events, domain services"]
    con["Catalog.Contracts<br/>integration events / commands (public)"]
    api --> app
    api --> inf
    inf --> app
    app --> dom
    app --> con
    inf --> con
```

| Rule | Enforced by |
|---|---|
| Domain references **nothing** except `BuildingBlocks.Domain` | Architecture tests (NetArchTest) |
| Application references Domain and Contracts; **never** EF Core, Wolverine or ASP.NET Core | Architecture tests |
| Infrastructure implements Application ports | Code review + tests |
| A service may reference **only another service's `*.Contracts`** project | Architecture tests |
| Contracts contain only records and enums; no logic or dependencies | Architecture tests |

### 2.2 Inside each project

```text
Catalog.Domain/
  Products/            Product.cs (aggregate root), ProductVariant.cs, ProductStatus.cs, Sku.cs (VO), Events/
  Categories/          Category.cs, CategoryPath.cs
  Common/              Money.cs (VO), Slug.cs (VO)
Catalog.Application/
  Products/
    CreateProduct/     CreateProductCommand.cs, CreateProductHandler.cs, CreateProductValidator.cs
    PublishProduct/    ...
    GetProductBySlug/  GetProductBySlugQuery.cs, GetProductBySlugHandler.cs, ProductDetailsDto.cs
    SearchProducts/    ...
  Abstractions/        IProductRepository.cs, IProductQueries.cs, IImageStorage.cs, IIntegrationEventPublisher.cs
  IntegrationEvents/   Handlers for consumed events (StockAvailabilityChangedHandler.cs, ...)
Catalog.Infrastructure/
  Persistence/         CatalogDbContext.cs, Configurations/, Migrations/, Repositories/, Queries/ (read-side SQL)
  Messaging/           WolverineSetup.cs, routing + topology
  Storage/             S3ImageStorage.cs
  Caching/             ProductCacheKeys.cs
Catalog.Api/
  Endpoints/           Products/PublicProductEndpoints.cs, Products/AdminProductEndpoints.cs, ...
  Program.cs           AddServiceDefaults(); AddApplication(); AddInfrastructure(); MapEndpoints();
```

Use cases are organised as **vertical slices inside the Application layer** (one folder per use case). This keeps Clean Architecture's dependency rule and makes features easy to find.

### 2.3 Patterns used inside a service

| Concern | Pattern |
|---|---|
| Write side | Aggregates with invariants enforced in methods (`product.ChangePrice(variantId, newPrice)`). Repositories per aggregate. `SaveChanges` is the unit of work |
| Read side (CQRS-lite) | Query handlers use a read-only query port implemented with EF Core `AsNoTracking()` projections straight to DTOs (or raw SQL for search). No repositories on the read side |
| Use-case dispatch | **No mediator library.** Endpoints call handlers through small interfaces (`ICommandHandler<TCommand, TResult>`, `IQueryHandler<TQuery, TResult>`) resolved from DI. Validation, logging and transactions run as **endpoint filters / decorators** |
| Errors | `Result<T>` / `Error` for expected business failures (no exceptions as flow control). Exceptions only for bugs or infrastructure failures |
| Domain events | Raised by aggregates, dispatched in-process when saved; translated to integration events in the outbox in the same transaction |
| Mapping | Hand-written `ToDto()` extension methods (Mapperly is allowed if mapping grows) |
| Concurrency | Optimistic concurrency with PostgreSQL `xmin` on aggregates edited by humans or concurrent handlers |

### 2.4 Template checklist (every service must have)

- [ ] `AddServiceDefaults()` from `BuildingBlocks.Web`: OpenTelemetry, health checks, ProblemDetails, JWT auth, API versioning, OpenAPI, JSON options
- [ ] `/health/live` and `/health/ready`
- [ ] Authorization policies; every endpoint is explicitly `RequireAuthorization(...)` or `AllowAnonymous()` (a test fails if neither is set)
- [ ] EF Core DbContext with snake_case naming, migrations, Wolverine outbox tables, a migration bundle target
- [ ] `*.Contracts` project (even if empty initially)
- [ ] Unit tests, integration tests (Testcontainers), a place in the architecture-test suite
- [ ] Dockerfile (multi-stage, non-root), Helm values, CI caller workflow
- [ ] README: purpose, endpoints, events published and consumed, how to run

## 3. Service specifications

Endpoint paths below are the **public paths at the gateway** (`/api/v1/...`). Internal endpoints (`/internal/v1/...`) are reachable only inside the cluster with a service token. **Auth** column: `Anon` = anonymous, `Cust` = role `customer`, `CatMgr` = `admin` or `catalog-manager`, `OrdMgr` = `admin` or `order-manager`, `Staff` = any staff role, `Admin` = `admin`, `Svc` = `internal-service`.

---

### 3.1 Catalog service

**Responsibility:** the authoritative source of *what is sold*: products, variants (SKUs) and their prices, categories, brands, images, plus the storefront browse and search experience.

**Core features:** product CRUD with variants; lifecycle Draft → Active → Archived; image upload to S3; category tree; brands; full-text search, filters, sorting, autocomplete; pricing quotes for checkout; replicas of stock status and rating.

**Domain model**

| Type | Element | Key invariants |
|---|---|---|
| Aggregate root | `Product` (`ProductVariant` entities, `ProductImage` entities) | ≥ 1 active variant to publish; SKU unique; price > 0; compare-at price > price when present; slug unique |
| Aggregate root | `Category` | Max depth 3; slug unique; cannot delete while products reference it (deactivate instead) |
| Aggregate root | `Brand` | Name and slug unique |
| Value objects | `Money`, `Sku`, `Slug`, `VariantOptions` | |

**API endpoints**

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/products` | Anon | Search and list: `q`, `categoryId`/`categorySlug`, `brandId[]`, `minPrice`, `maxPrice`, `minRating`, `inStock`, `options[size]=42`, `sort`, `page`, `pageSize` |
| GET | `/products/suggest?q=` | Anon | Autocomplete (top 8) |
| GET | `/products/{idOrSlug}` | Anon | Product detail with variants, images, rating summary, stock status |
| GET | `/categories` | Anon | Category tree (active only) |
| GET | `/categories/{slug}` | Anon | Category detail + breadcrumb |
| GET | `/brands` | Anon | Brand list |
| GET | `/admin/products` | CatMgr | Admin list including Draft and Archived |
| POST | `/admin/products` | CatMgr | Create product (Draft) with variants |
| GET / PUT | `/admin/products/{id}` | CatMgr | Get / update (requires `If-Match`) |
| POST | `/admin/products/{id}/publish` · `/archive` | CatMgr | Lifecycle transitions |
| POST | `/admin/products/{id}/variants` | CatMgr | Add variant |
| PUT | `/admin/products/{id}/variants/{variantId}` | CatMgr | Update variant (price, options, active) |
| POST | `/admin/products/{id}/images` | CatMgr | Upload image (multipart) |
| PUT / DELETE | `/admin/products/{id}/images/{imageId}` | CatMgr | Update metadata or order / delete |
| POST/PUT/DELETE | `/admin/categories[/{id}]` | CatMgr | Category management |
| POST/PUT | `/admin/brands[/{id}]` | CatMgr | Brand management |
| POST | `/internal/v1/pricing/quote` | Svc | Authoritative price, active flag, product/category IDs for a list of variant IDs |
| GET | `/internal/v1/products/snapshot?page=` | Svc | Paged current state for replica rebuilds |

**Database:** `catalog_db` (DATABASE_DESIGN.md §5.1).

**Events published**

| Message | When | Main consumers |
|---|---|---|
| `catalog.product.published.v1` | Product becomes Active | Basket, Inventory |
| `catalog.product.updated.v1` | Name, images, variants or options change on an Active product (full snapshot + `version`) | Basket, Inventory |
| `catalog.product.price-changed.v1` | Variant price changes | Basket |
| `catalog.product.archived.v1` | Product archived | Basket, Inventory |

**Events consumed:** `inventory.stock.availability-changed.v1` → update `stock_status` and `in_stock`. `review.product-rating.changed.v1` → update `average_rating` and `review_count`.

**Communication:** inbound sync from the gateway and from Ordering (pricing quote). No outbound sync calls.

**Scaling:** 2–6 replicas (HPA), HybridCache, Redis. Highest-traffic service.

---

### 3.2 Inventory service

**Responsibility:** the authoritative source of *how many units are available* per SKU, and the guarantee that we **never oversell**.

**Core features:** stock items per SKU per warehouse; reservations with TTL; commit and release; receipts and adjustments with an audit ledger; low-stock detection; availability for the storefront.

**Domain model**

| Type | Element | Key invariants |
|---|---|---|
| Aggregate root | `StockItem` (warehouse + SKU) | `on_hand ≥ 0`, `reserved ≥ 0`, `reserved ≤ on_hand`; every change writes a `StockMovement` |
| Aggregate root | `StockReservation` (lines) | One per order; all lines reserved or none (all-or-nothing); expires after 15 min unless committed |
| Entity | `Warehouse` | One default warehouse in v1 |
| Value objects | `Sku`, `Quantity` | |

**API endpoints**

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/inventory/availability?variantId=…` | Anon | Availability status and quantity hint ("only 3 left") for up to 50 variants |
| GET | `/admin/inventory` | CatMgr | List stock items: `lowStock`, `q` (SKU), paging |
| GET | `/admin/inventory/{sku}` | CatMgr | Stock detail + active reservations |
| GET | `/admin/inventory/{sku}/movements` | CatMgr | Movement ledger (paged) |
| POST | `/admin/inventory/{sku}/receipts` | CatMgr | Receive stock (+qty, reference) |
| POST | `/admin/inventory/{sku}/adjustments` | CatMgr | Adjust ± with mandatory reason |
| PUT | `/admin/inventory/{sku}/threshold` | CatMgr | Set low-stock threshold |

**Database:** `inventory_db`.

**Commands handled**

| Command | Behaviour | Replies |
|---|---|---|
| `inventory.reserve-stock.v1` `{orderId, lines[{variantId, sku, quantity}]}` | All-or-nothing conditional updates in one transaction, rows locked in SKU order; idempotent per `orderId` | `StockReserved` / `StockReservationFailed{unavailable[]}` |
| `inventory.commit-stock.v1` `{orderId}` | `on_hand -= qty`, `reserved -= qty`, reservation → Committed | (none) |
| `inventory.release-stock.v1` `{orderId, reason}` | Active → Released (`reserved -= qty`). Committed → restock (`on_hand += qty`, movement `CancellationRestock`). Unknown → no-op | (none) |

**Events published:** `inventory.stock.reserved.v1`, `inventory.stock.reservation-failed.v1`, `inventory.stock.availability-changed.v1` (only when status crosses InStock / LowStock / OutOfStock, or when available quantity changes while LowStock, to avoid flooding).

**Events consumed:** `catalog.product.published.v1` / `updated.v1` → create a `StockItem` (on_hand 0) for each new SKU. `catalog.product.archived.v1` → mark items inactive.

**Background jobs:** reservation expiry sweeper (every minute: Active and `expires_at < now()` → Released). Nightly reconciliation check (`reserved` equals the sum of active reservations).

---

### 3.3 Basket service (cart + wishlist)

**Responsibility:** what the customer *intends* to buy: the cart, and products saved for later (wishlist).

**Core features:** cart lines per variant; quantity rules; price-change and availability flags; wishlist; move to cart; cart cleanup after purchase.

**Domain model**

| Type | Element | Key invariants |
|---|---|---|
| Aggregate root | `Cart` (`CartLine` entities) | One cart per customer; ≤ 50 lines; 1–10 units per line; one line per variant |
| Aggregate root | `Wishlist` (`WishlistItem`) | One per customer; one item per product |
| Read model | `ProductSnapshot` (replica) | Updated only if `incoming.version > stored.version` |

**API endpoints**

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/cart` | Cust | Cart with current prices from the snapshot, `priceChanged` / `unavailable` flags, subtotal |
| POST | `/cart/items` | Cust | Add `{variantId, quantity}` (merges with an existing line) |
| PATCH | `/cart/items/{lineId}` | Cust | Change quantity |
| DELETE | `/cart/items/{lineId}` | Cust | Remove line |
| DELETE | `/cart` | Cust | Clear cart |
| GET | `/wishlist` | Cust | Wishlist with current price and availability |
| POST | `/wishlist/items` | Cust | Add `{productId}` |
| DELETE | `/wishlist/items/{productId}` | Cust | Remove |
| POST | `/wishlist/items/{productId}/move-to-cart` | Cust | `{variantId, quantity}`: add to cart and remove from wishlist |

**Database:** `basket_db`.

**Events consumed:** all `catalog.product.*` events → maintain `product_snapshots`. `ordering.order.confirmed.v1` → subtract purchased quantities from the customer's cart. `customer.customer.deleted.v1` → delete cart and wishlist.

**Events published:** none in v1. (P11: `basket.wishlist.price-dropped.v1` for wishlist alerts.)

**Communication:** no outbound sync calls. If a product snapshot is missing, add-to-cart returns `422 product_unavailable` (rare; covered by the replica rebuild runbook).

---

### 3.4 Ordering service

**Responsibility:** the **core domain**: turning a purchase intent into a binding order, orchestrating the checkout saga, and owning the order lifecycle and its audit trail.

**Core features:** checkout preview (totals); idempotent order placement; checkout saga; order history; cancellation; admin order management; KPI aggregates for the dashboard.

**Domain model**

| Type | Element | Key invariants |
|---|---|---|
| Aggregate root | `Order` (`OrderLine` entities, `ShippingAddress` VO, `OrderTotals` VO, status history) | Immutable lines and prices after placement; `grandTotal = subtotal − discount + shipping + tax`; valid status transitions only (state diagram in SYSTEM_ARCHITECTURE.md §7.3) |
| Saga | `CheckoutSaga` (id = orderId) | One active saga per order; states AwaitingStock → AwaitingCoupon → AwaitingPayment → Completed / Failed |
| Entity | `IdempotencyRecord` | One per (customerId, Idempotency-Key) |
| Value objects | `Money`, `OrderNumber`, `Address` | |

**API endpoints**

| Method | Path | Auth | Description |
|---|---|---|---|
| POST | `/checkout/preview` | Cust | `{lines, shippingAddress, shippingMethodCode, couponCode?}` → full totals breakdown and coupon result |
| POST | `/orders` | Cust | Place order (**`Idempotency-Key` required**) → `202 Accepted` |
| GET | `/orders` | Cust | My orders (paged, `status` filter) |
| GET | `/orders/{id}` | Cust (owner) | Order detail + status history |
| POST | `/orders/{id}/cancel` | Cust (owner) | Cancel if Confirmed and not dispatched |
| GET | `/admin/orders` | OrdMgr, Support (read) | Filter by `status`, `from`, `to`, `orderNumber`, `customerId`, paging, sort |
| GET | `/admin/orders/{id}` | OrdMgr, Support | Detail incl. saga state and history |
| POST | `/admin/orders/{id}/cancel` | OrdMgr | Cancel with mandatory reason |
| GET | `/admin/orders/stats?from=&to=&groupBy=day` | Staff | Revenue, count by status, average order value, time series |

**Database:** `ordering_db`.

**Sync calls (outbound):** Catalog `pricing/quote`, Promotion `promotions/evaluate`, Shipping `shipping/quotes`, with timeouts, retries and circuit breakers. Service token via client credentials.

**Commands sent:** `ReserveStock`, `CommitStock`, `ReleaseStock` (Inventory); `ReserveCoupon`, `ConfirmCoupon`, `ReleaseCoupon` (Promotion); `ProcessPayment`, `RefundPayment` (Payment).

**Events published:** `ordering.order.confirmed.v1`, `ordering.order.cancelled.v1` (`reason`: OutOfStock, CouponInvalid, PaymentFailed, Timeout, CustomerRequest, AdminRequest), `ordering.order.shipped.v1`, `ordering.order.delivered.v1`.

**Events consumed:** saga replies (`StockReserved/Failed`, `CouponReserved/Failed`, `PaymentSucceeded/Failed`), `payment.payment.refunded.v1` (payment status → Refunded), `shipping.shipment.dispatched.v1` → Shipped, `shipping.shipment.delivered.v1` → Delivered, `customer.customer.deleted.v1` → pseudonymise addresses.

**Scaling:** 2–4 replicas. Saga instances are stored in the DB, so any replica can process any message.

---

### 3.5 Payment service

**Responsibility:** moving money safely: charging, refunding and recording every provider interaction. It is an **anti-corruption layer** around the external (mock) provider.

**Core features:** process payment for an order; refunds; provider abstraction `IPaymentProvider` (`MockPaymentProvider` in v1); simulated asynchronous webhook with HMAC signature; transaction history; admin view and partial refunds.

**Domain model**

| Type | Element | Key invariants |
|---|---|---|
| Aggregate root | `Payment` (`PaymentTransaction` entities) | One per order; status Pending → Succeeded / Failed; Succeeded → PartiallyRefunded / Refunded; total refunds ≤ captured amount |
| Entity | `ProviderWebhookEvent` | Unique provider event id (idempotent webhook handling) |

**Mock provider behaviour:** chosen by token (`pm_mock_success`, `pm_mock_declined`, `pm_mock_insufficient_funds`, `pm_mock_timeout`, `pm_mock_error`). It adds configurable latency (default 300–800 ms) to make async behaviour visible. Each provider call carries an idempotency key (`{paymentId}-{attempt}`), the same practice real providers require.

**API endpoints**

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/payments?orderId=` | Cust (owner) | Payment status for my order |
| GET | `/admin/payments` | OrdMgr | Filter by status and date |
| GET | `/admin/payments/{id}` | OrdMgr | Detail with transactions |
| POST | `/admin/payments/{id}/refunds` | OrdMgr | Partial or full refund (`Idempotency-Key` required) |
| POST | `/payments/webhooks/mock` | Anon + **HMAC signature** | Simulated provider callback (P5) |

**Database:** `payment_db`.

**Commands handled:** `payment.process-payment.v1` `{orderId, customerId, amount, currency, paymentMethodToken}`; `payment.refund-payment.v1` `{orderId, amount?, reason}`.

**Events published:** `payment.payment.succeeded.v1`, `payment.payment.failed.v1` `{failureCode, retryable}`, `payment.payment.refunded.v1`.

**Events consumed:** none besides commands.

---

### 3.6 Shipping service

**Responsibility:** getting confirmed orders to customers: shipping methods and rates, shipments, carrier integration (mock) and tracking.

**Core features:** shipping methods and quotes; automatic shipment creation; pack, dispatch and deliver workflow; tracking events; mock carrier simulator (background job advancing Dispatched → InTransit → Delivered on a configurable schedule).

**Domain model**

| Type | Element | Key invariants |
|---|---|---|
| Aggregate root | `ShippingMethod` | Code unique; rates ≥ 0 |
| Aggregate root | `Shipment` (`ShipmentLine`, `TrackingEvent`) | One per order; transitions Pending → Packed → Dispatched → InTransit → Delivered, or Pending/Packed → Cancelled; dispatch requires carrier and tracking number |

**API endpoints**

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/shipping/methods` | Anon | Active methods with rates and delivery estimates |
| GET | `/shipments?orderId=` | Cust (owner) | Shipment + tracking events for my order |
| GET | `/admin/shipments` | OrdMgr | Work queue by status |
| POST | `/admin/shipments/{id}/pack` | OrdMgr | Mark packed |
| POST | `/admin/shipments/{id}/dispatch` | OrdMgr | `{carrier, trackingNumber}` |
| POST | `/admin/shipments/{id}/deliver` | OrdMgr | Manual delivery confirmation |
| GET/POST/PUT | `/admin/shipping-methods[/{id}]` | Admin | Manage methods |
| POST | `/internal/v1/shipping/quotes` | Svc | `{methodCode, subtotal, countryCode, totalWeightGrams}` → cost and estimate |

**Database:** `shipping_db`.

**Events consumed:** `ordering.order.confirmed.v1` → create shipment (idempotent per orderId). `ordering.order.cancelled.v1` → cancel shipment if Pending or Packed; otherwise raise an admin alert.

**Events published:** `shipping.shipment.created.v1`, `shipping.shipment.dispatched.v1` `{orderId, carrier, trackingNumber}`, `shipping.shipment.delivered.v1`.

---

### 3.7 Promotion service

**Responsibility:** discounts and coupons: defining promotions, evaluating them against a basket, and **enforcing usage limits atomically**.

**Core features:** promotions (percentage, fixed, free shipping) with scope (order, category, product), validity window, minimum order, max discount; coupons with global and per-customer limits; bulk code generation; reservation-based redemption for the saga.

**Domain model**

| Type | Element | Key invariants |
|---|---|---|
| Aggregate root | `Promotion` (targets) | `ends_at > starts_at`; percentage 0–100; fixed > 0 |
| Aggregate root | `Coupon` (redemptions) | Code unique (case-insensitive); `times_redeemed ≤ usage_limit`; per-customer count ≤ `per_customer_limit`; one redemption per order |

**API endpoints**

| Method | Path | Auth | Description |
|---|---|---|---|
| GET/POST | `/admin/promotions` | CatMgr | List / create |
| GET/PUT | `/admin/promotions/{id}` | CatMgr | Detail / update (`If-Match`) |
| POST | `/admin/promotions/{id}/activate` · `/deactivate` | CatMgr | Toggle |
| POST | `/admin/promotions/{id}/coupons` | CatMgr | Create a coupon or bulk-generate `{count, prefix}` |
| GET | `/admin/coupons/{code}/redemptions` | CatMgr | Redemption history |
| POST | `/internal/v1/promotions/evaluate` | Svc | `{customerId, couponCode, lines[{productId, categoryId, variantId, unitPrice, quantity}], subtotal, shippingCost}` → `{valid, reason?, discountTotal, lineDiscounts[], freeShipping}` |

**Database:** `promotion_db`.

**Commands handled:** `promotion.reserve-coupon.v1` (atomic: `UPDATE coupons SET times_redeemed = times_redeemed + 1 WHERE id = @id AND times_redeemed < usage_limit` + per-customer check + insert redemption Reserved), `promotion.confirm-coupon.v1`, `promotion.release-coupon.v1`.

**Events published:** `promotion.coupon.reserved.v1`, `promotion.coupon.reservation-failed.v1` `{reason: Exhausted | PerCustomerLimit | Expired | Inactive}`.

---

### 3.8 Review service

**Responsibility:** customer reviews and ratings, verified-purchase eligibility, moderation, and the aggregated rating per product.

**Core features:** submit, edit and delete reviews; eligibility from delivered orders; moderation queue; rating summary with distribution; publishing rating changes to Catalog.

**Domain model**

| Type | Element | Key invariants |
|---|---|---|
| Aggregate root | `Review` | Rating 1–5; one per (product, customer); only Approved reviews count |
| Read model | `ReviewEligibility` | Created from `OrderDelivered` per (customer, product) |
| Aggregate | `ProductRatingSummary` | Recomputed on approve, reject, edit or delete; carries a `version` |

**API endpoints**

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/reviews?productId=&sort=&page=` | Anon | Approved reviews for a product |
| GET | `/reviews/summary?productId=` | Anon | Average, count, distribution |
| GET | `/reviews/me` | Cust | My reviews and products I can review |
| POST | `/reviews` | Cust | `{productId, rating, title, body}`; 403 if not eligible, 409 if already reviewed |
| PUT / DELETE | `/reviews/{id}` | Cust (owner) | Edit (back to Pending) / delete |
| GET | `/admin/reviews?status=Pending` | Staff | Moderation queue |
| POST | `/admin/reviews/{id}/approve` · `/reject` | Staff | Moderate with a note |

**Database:** `review_db`.

**Events consumed:** `ordering.order.delivered.v1` → eligibility rows. `customer.customer.deleted.v1` → anonymise the author name and keep the rating (configurable).

**Events published:** `review.product-rating.changed.v1` `{productId, averageRating, reviewCount, version}`.

---

### 3.9 Customer service

**Responsibility:** the **commerce profile** of a person whose **identity** lives in Keycloak: phone, addresses, account lifecycle (including deletion), and the customer list for staff.

**Identity split:** Keycloak owns credentials, email, first and last name, email verification and MFA (changed via the Keycloak account console). Customer owns everything commerce-specific and **mirrors** email and name from token claims on each sign-in.

**Provisioning:** *just-in-time*. The SPA calls `GET /customers/me` after login. If no row exists for the token's `sub`, Customer creates one from the claims (idempotent upsert) and publishes `CustomerRegistered`. No Keycloak extension (Java SPI) is needed.

**API endpoints**

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/customers/me` | Cust | Profile (JIT-provisioned; mirrored claims refreshed) |
| PUT | `/customers/me` | Cust | Update phone and commerce fields |
| GET/POST | `/customers/me/addresses` | Cust | List / add |
| PUT/DELETE | `/customers/me/addresses/{id}` | Cust | Update / delete |
| POST | `/customers/me/addresses/{id}/default` | Cust | `{type: Shipping or Billing}` |
| DELETE | `/customers/me` | Cust | Request account deletion (P6): disables the Keycloak user via the Admin API, publishes `CustomerDeleted` |
| GET | `/admin/customers?q=&page=` | Staff | Search customers |
| GET | `/admin/customers/{id}` | Staff | Customer detail |

**Database:** `customer_db`.

**Events published:** `customer.customer.registered.v1`, `customer.customer.updated.v1` (email or name changed), `customer.customer.deleted.v1`.

**Outbound sync:** Keycloak Admin REST API (deletion only), through the service account `svc-customer` with the minimal realm-management role `manage-users`.

---

### 3.10 Notification service

**Responsibility:** telling people what happened: transactional email, the in-app notification centre, real-time push, preferences, and a delivery log.

**Core features:** event-driven notification rules; Liquid templates (Fluid) rendered to HTML and text; SMTP sending with retries (MailKit); in-app notifications; SignalR hub for live updates (order status, notification badge); staff alerts; preferences; delivery log and resend.

**Domain model**

| Type | Element | Key invariants |
|---|---|---|
| Aggregate root | `Notification` | Unique per (source message id, channel, recipient), so duplicates are impossible |
| Read model | `Recipient` | Replica of email and display name from Customer events |
| Aggregate root | `NotificationPreferences` | Transactional emails cannot be disabled |

**API endpoints**

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/notifications?unreadOnly=&page=` | Cust / Staff | My in-app notifications |
| POST | `/notifications/{id}/read` · `/notifications/read-all` | Cust / Staff | Mark read |
| GET / PUT | `/notifications/preferences` | Cust | Preferences |
| WS | `/hubs/notifications` | Cust / Staff | SignalR hub (user group = `sub`; staff group per role) |
| GET | `/admin/notifications?status=Failed` | Admin | Delivery log |
| POST | `/admin/notifications/{id}/resend` | Admin | Retry a failed email |

**Database:** `notification_db`.

**Events consumed → notification**

| Event | Recipient | Channels |
|---|---|---|
| `customer.customer.registered.v1` | Customer | Email (welcome); also upserts the recipient replica |
| `customer.customer.updated.v1` / `deleted.v1` | (none) | Update or delete the replica |
| `ordering.order.confirmed.v1` | Customer | Email + in-app + push |
| `ordering.order.cancelled.v1` | Customer | Email (with reason) + in-app + push |
| `shipping.shipment.dispatched.v1` | Customer | Email (tracking) + in-app + push |
| `ordering.order.delivered.v1` | Customer | Email ("leave a review") + in-app |
| `payment.payment.refunded.v1` | Customer | Email + in-app |
| `inventory.stock.availability-changed.v1` (LowStock / OutOfStock) | Staff (catalog-manager) | In-app + push |
| `ordering.order.confirmed.v1` | Staff (order-manager) | In-app ("new order to dispatch") |

**Scaling:** 2 replicas with the Redis backplane for SignalR.

---

### 3.11 API Gateway (YARP)

**Responsibility:** the single public entry point for `/api/*` and `/hubs/*`. It **routes, protects and normalises**; it contains **no business logic**.

| Function | Implementation |
|---|---|
| Routing | Path-prefix routes → cluster per service (table below). Kubernetes service DNS as destinations |
| Early auth | JWT validation (same Keycloak settings as services); anonymous routes explicitly listed; `/api/v1/admin/**` requires any staff role. **Services re-validate and authorise** (defence in depth) |
| Rate limiting | ASP.NET Core rate limiter: per IP for anonymous traffic (60/min), per `sub` for authenticated traffic (300/min), stricter on `POST /orders` (5/min) |
| Header hygiene | Strips incoming `X-Forwarded-*` (re-added by Traefik), any `X-User-*` / `X-Internal-*`; adds `X-Correlation-Id` if missing |
| Blocking | `/internal/**`, `/health/**`, `/openapi/**` (production) return 404 |
| WebSockets | Proxies the SignalR hub |
| Observability | OpenTelemetry traces and metrics per route |

**Route table**

| Public prefix | Cluster |
|---|---|
| `/api/v1/products`, `/api/v1/categories`, `/api/v1/brands`, `/api/v1/admin/products`, `/api/v1/admin/categories`, `/api/v1/admin/brands` | catalog |
| `/api/v1/inventory`, `/api/v1/admin/inventory` | inventory |
| `/api/v1/cart`, `/api/v1/wishlist` | basket |
| `/api/v1/checkout`, `/api/v1/orders`, `/api/v1/admin/orders` | ordering |
| `/api/v1/payments`, `/api/v1/admin/payments` | payment |
| `/api/v1/shipping`, `/api/v1/shipments`, `/api/v1/admin/shipments`, `/api/v1/admin/shipping-methods` | shipping |
| `/api/v1/admin/promotions`, `/api/v1/admin/coupons` | promotion |
| `/api/v1/reviews`, `/api/v1/admin/reviews` | review |
| `/api/v1/customers`, `/api/v1/admin/customers` | customer |
| `/api/v1/notifications`, `/api/v1/admin/notifications`, `/hubs/notifications` | notification |

**Why YARP in addition to Traefik:** Traefik handles TLS and hosts at the cluster edge. YARP gives identical routing in Docker Compose and Kubernetes, user-aware rate limiting (it understands JWT claims), .NET-native extensibility, and a ready place to add a BFF later (SECURITY_DESIGN.md §12). Admin dashboard data is composed **client-side** in v1; gateway aggregation endpoints are added only if performance requires them.

## 4. Message catalog (summary matrix)

| Message | Kind | Producer | Consumers |
|---|---|---|---|
| `catalog.product.published.v1` | Event | Catalog | Basket, Inventory |
| `catalog.product.updated.v1` | Event | Catalog | Basket, Inventory |
| `catalog.product.price-changed.v1` | Event | Catalog | Basket |
| `catalog.product.archived.v1` | Event | Catalog | Basket, Inventory |
| `inventory.reserve-stock.v1` | Command | Ordering | Inventory |
| `inventory.commit-stock.v1` | Command | Ordering | Inventory |
| `inventory.release-stock.v1` | Command | Ordering | Inventory |
| `inventory.stock.reserved.v1` | Event (reply) | Inventory | Ordering |
| `inventory.stock.reservation-failed.v1` | Event (reply) | Inventory | Ordering |
| `inventory.stock.availability-changed.v1` | Event | Inventory | Catalog, Notification |
| `promotion.reserve-coupon.v1` / `confirm-coupon.v1` / `release-coupon.v1` | Command | Ordering | Promotion |
| `promotion.coupon.reserved.v1` / `reservation-failed.v1` | Event (reply) | Promotion | Ordering |
| `payment.process-payment.v1` / `refund-payment.v1` | Command | Ordering | Payment |
| `payment.payment.succeeded.v1` / `failed.v1` | Event (reply) | Payment | Ordering |
| `payment.payment.refunded.v1` | Event | Payment | Ordering, Notification |
| `ordering.order.confirmed.v1` | Event | Ordering | Shipping, Basket, Notification |
| `ordering.order.cancelled.v1` | Event | Ordering | Shipping, Notification |
| `ordering.order.shipped.v1` | Event | Ordering | (reserved for future consumers) |
| `ordering.order.delivered.v1` | Event | Ordering | Review, Notification |
| `shipping.shipment.created.v1` | Event | Shipping | (none in v1) |
| `shipping.shipment.dispatched.v1` | Event | Shipping | Ordering, Notification |
| `shipping.shipment.delivered.v1` | Event | Shipping | Ordering |
| `review.product-rating.changed.v1` | Event | Review | Catalog |
| `customer.customer.registered.v1` | Event | Customer | Notification |
| `customer.customer.updated.v1` | Event | Customer | Notification |
| `customer.customer.deleted.v1` | Event | Customer | Basket, Ordering, Review, Notification |

Each message gets a page in `docs/events/` (schema, example, producer, consumers, idempotency key, version history).

## 5. Ownership summary

| Data | Owner (single writer) | Copies elsewhere |
|---|---|---|
| Product, variant, price, category | Catalog | Basket (snapshot), Ordering (order lines, frozen), Inventory (SKU list) |
| Stock levels | Inventory | Catalog (`stock_status` replica) |
| Rating aggregate | Review | Catalog (replica) |
| Customer email and name | Keycloak → Customer | Notification (recipient replica), Ordering (snapshot on order) |
| Addresses | Customer | Ordering and Shipping (frozen snapshot per order) |
| Order | Ordering | Shipping (shipment lines), Review (eligibility) |
| Payment | Payment | Ordering (`payment_status` only) |
