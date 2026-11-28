# Business Requirements

| | |
|---|---|
| **Status** | Draft v0.2 (laptop-scale edition), awaiting review |
| **Date** | 2026-11-17 |
| **Related** | [PROJECT_OVERVIEW.md](PROJECT_OVERVIEW.md), [MICROSERVICES_DESIGN.md](MICROSERVICES_DESIGN.md), [DEVELOPMENT_ROADMAP.md](DEVELOPMENT_ROADMAP.md) |

> **v0.2 note:** functional requirements and business rules are **unchanged** from v0.1. Only the non-functional targets (§6) and assumptions (§7) are recalibrated to the development laptop (2 cores / 4 threads, 15 GB RAM). Which service owns each capability is listed in PROJECT_OVERVIEW.md §4.

---

## 1. Product vision

A single-brand **B2C online store** with a customer-facing storefront and an admin back office. The storefront covers browsing, search, cart, wishlist, checkout, order tracking and reviews. The back office covers catalog, inventory, orders, shipments, promotions, review moderation and KPIs. It should feel like a real store: correct prices, no overselling, no lost orders, clear notifications.

## 2. Actors and roles

| Actor | Description | Keycloak role |
|---|---|---|
| **Guest** | Anonymous visitor: browses, searches, reads reviews | (none) |
| **Customer** | Registered shopper: cart, wishlist, checkout, orders, reviews, profile | `customer` (assigned automatically on registration) |
| **Store Administrator** | Full access to the back office and store settings | `admin` |
| **Catalog Manager** | Products, categories, brands, inventory, promotions | `catalog-manager` |
| **Order Manager** | Orders, shipments, cancellations, refunds | `order-manager` |
| **Support Agent** | Read-only orders and customers; review moderation | `support` |
| **Internal service** | Machine identity used for service-to-service calls | `internal-service` (service accounts only) |
| **Simulated externals** | Mock payment provider and mock carrier | (none, simulated inside the Payment service and the Ordering service's Shipping module) |

All staff roles require **MFA (TOTP)**.

## 3. Functional requirements

**Priority** uses MoSCoW: **M**ust, **S**hould, **C**ould. **Phase** refers to [DEVELOPMENT_ROADMAP.md](DEVELOPMENT_ROADMAP.md).

### 3.1 Identity and customer profile

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-IAM-01 | Customers register with email and password. Email verification is required before checkout | M | P1 |
| FR-IAM-02 | Login and logout via OpenID Connect, with single sign-on across storefront and admin for staff | M | P1 |
| FR-IAM-03 | Self-service password reset by email | M | P1 |
| FR-IAM-04 | Staff accounts must enrol in TOTP MFA | S | P1 |
| FR-IAM-05 | Social login (Google, GitHub) via Keycloak identity brokering | C | P11 |
| FR-CUS-01 | View and edit commerce profile (phone, preferences). Name and email changes go through the Keycloak account console | M | P1 |
| FR-CUS-02 | Address book: add, edit and delete addresses; mark default shipping and billing address | M | P1 |
| FR-CUS-03 | Delete account: personal data is erased or anonymised across services; orders are retained in pseudonymised form for accounting | S | P6 |
| FR-CUS-04 | Admin: search and view customers (read-only), with their orders | S | P6 |

### 3.2 Product catalog and categories

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-CAT-01 | Admin creates and edits products. Each product has 1..n **variants** (SKU, price, compare-at price, options such as size or color, weight) | M | P2 |
| FR-CAT-02 | Product lifecycle: **Draft → Active → Archived**. Only Active products are visible and purchasable | M | P2 |
| FR-CAT-03 | Product images: upload (JPEG/PNG/WebP, ≤ 5 MB), reorder, set primary, alt text | M | P2 |
| FR-CAT-04 | Hierarchical categories (max depth 3): create, edit, reorder, deactivate | M | P2 |
| FR-CAT-05 | Brands: create, edit | S | P2 |
| FR-CAT-06 | Category pages list products, including products in subcategories, with pagination | M | P2 |
| FR-CAT-07 | Product detail page: variants and option selection, gallery, price and compare-at price, availability, rating summary, reviews | M | P2 (reviews P6) |
| FR-CAT-08 | SEO-friendly URLs with slugs (`/p/trail-running-shoe-x2`, `/c/footwear/running`) | M | P2 |

### 3.3 Search and filtering

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-SRCH-01 | Keyword search over product name, description, brand and SKU, with stemming and relevance ranking | M | P2 |
| FR-SRCH-02 | Filters: category (incl. subcategories), brand (multi-select), price range, minimum rating, in-stock only | M | P2 |
| FR-SRCH-03 | Filter by variant options (size, color) | S | P2 |
| FR-SRCH-04 | Sorting: relevance, price ascending and descending, newest, best rated | M | P2 |
| FR-SRCH-05 | Autocomplete suggestions while typing (typo-tolerant) | S | P2 |
| FR-SRCH-06 | Facet counts (for example "Brand X (12)") | C | P6 |

### 3.4 Shopping cart

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-CART-01 | Add a variant to cart, change quantity, remove a line, clear cart | M | P3 |
| FR-CART-02 | The cart is persistent and shared across devices for a logged-in customer | M | P3 |
| FR-CART-03 | The cart shows current prices and flags lines whose price changed or that became unavailable since they were added | S | P3 |
| FR-CART-04 | Limits: max 10 units per line, max 50 lines | M | P3 |
| FR-CART-05 | Guest cart stored against an anonymous id and merged on login | C | P11 |

### 3.5 Wishlist

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-WISH-01 | Add or remove a product to the wishlist; view the wishlist with current price and availability | M | P3 |
| FR-WISH-02 | Move a wishlist item to the cart (choosing a variant) | S | P3 |
| FR-WISH-03 | Notify on price drop or back in stock for wishlisted products | C | P11 |

### 3.6 Checkout and order management

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-ORD-01 | Checkout: choose a shipping address (from address book or new), choose a shipping method, enter a coupon, review totals, choose a payment method, place the order | M | P4 (coupon P6) |
| FR-ORD-02 | The server computes **authoritative** prices, discounts, shipping and tax. If the total differs from what the customer reviewed, the order is rejected and the customer re-confirms | M | P4 |
| FR-ORD-03 | Order placement is **idempotent**: a double click or network retry never creates two orders | M | P4 |
| FR-ORD-04 | Order confirmation page shows live status (Pending → Confirmed / Cancelled with reason) | M | P4 (live push P5) |
| FR-ORD-05 | Order history with filters, and order detail with status timeline, items, totals, shipment and payment status | M | P4 |
| FR-ORD-06 | The customer can cancel a Confirmed order before dispatch; a refund is issued automatically | S | P5 |
| FR-ORD-07 | Admin: order list (filter by status, date range, order number, customer), order detail, cancel | M | P4 |
| FR-ORD-08 | Every status change is recorded in an audit trail (who, when, why) | S | P4 |
| FR-ORD-09 | Human-readable order number, for example `ORD-2026-000123` | M | P4 |

### 3.7 Payment (mock provider)

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-PAY-01 | A mock provider with deterministic outcomes chosen by test payment tokens: `pm_mock_success`, `pm_mock_declined`, `pm_mock_insufficient_funds`, `pm_mock_timeout` (slow response), `pm_mock_error` (provider 5xx) | M | P4 |
| FR-PAY-02 | One payment record per order, with a history of transactions (charge, refund) | M | P4 |
| FR-PAY-03 | Full refund automatically on cancellation of a paid order | M | P5 |
| FR-PAY-04 | Admin partial refund with reason | C | P6 |
| FR-PAY-05 | Provider abstraction (port and adapter) so a real provider sandbox can be added later. Asynchronous **webhook** callbacks are simulated with HMAC signatures | S | P4 / P5 |
| FR-PAY-06 | No card data is ever entered into, sent to, or stored by our services. Only provider tokens are used | M | P4 |

### 3.8 Inventory

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-INV-01 | Stock per SKU. v1 has a single warehouse, but the model supports several | M | P4 |
| FR-INV-02 | Stock is **reserved** when an order is placed, **committed** when payment succeeds, and **released** on failure, cancellation or timeout | M | P4 |
| FR-INV-03 | No overselling under concurrent checkouts of the same SKU | M | P4 |
| FR-INV-04 | Admin: receive stock, adjust stock with a mandatory reason, view the movement ledger per SKU | M | P4 |
| FR-INV-05 | Low-stock threshold per SKU, with an admin alert when crossed | S | P5 |
| FR-INV-06 | The storefront shows availability: In stock / Only N left / Out of stock | M | P4 |

### 3.9 Shipping and delivery

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-SHP-01 | Shipping methods with rate rules (flat rate, free above threshold), estimated delivery days, active flag | M | P4 |
| FR-SHP-02 | A shipment is created automatically for every confirmed order | M | P5 |
| FR-SHP-03 | Admin fulfilment flow: **Pending → Packed → Dispatched** (carrier and tracking number) **→ Delivered** | M | P5 |
| FR-SHP-04 | A mock carrier simulator can advance dispatched shipments to In transit and Delivered automatically | S | P5 |
| FR-SHP-05 | The customer sees shipment status and tracking events on the order detail page | M | P5 |

### 3.10 Discounts and coupons

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-PRM-01 | Promotion types: percentage off, fixed amount off, free shipping | M | P6 |
| FR-PRM-02 | Coupon codes with validity window, global usage limit, per-customer limit, minimum order amount, maximum discount cap | M | P6 |
| FR-PRM-03 | Promotion scope: whole order, specific categories, specific products | S | P6 |
| FR-PRM-04 | One coupon per order in v1 (no stacking) | M | P6 |
| FR-PRM-05 | Bulk generation of unique single-use codes | C | P6 |
| FR-PRM-06 | Automatic (codeless) promotions | C | P11 |

### 3.11 Reviews and ratings

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-REV-01 | Only customers with a **delivered** order containing the product can review it, once per product (1–5 stars, title, text) | M | P6 |
| FR-REV-02 | The customer can edit or delete their own review. Edits go back to moderation | S | P6 |
| FR-REV-03 | Moderation queue: approve or reject with a note. Auto-approval can be configured | M | P6 |
| FR-REV-04 | Average rating and count shown on listings and the product page; rating distribution on the product page | M | P6 |
| FR-REV-05 | Sort reviews by newest, highest or lowest rating | S | P6 |
| FR-REV-06 | "Was this helpful?" votes | C | P11 |

### 3.12 Admin dashboard and back office

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-ADM-01 | KPIs: revenue (today, 7 days, 30 days), order count by status, average order value, new customers | M | P6 |
| FR-ADM-02 | Sales trend chart (daily revenue and orders, 30 days) | S | P6 |
| FR-ADM-03 | Work queues: orders awaiting dispatch, low-stock SKUs, pending reviews | M | P6 |
| FR-ADM-04 | Menu and screens are shown according to the user's role. The API enforces the same rules independently | M | P2 |
| FR-ADM-05 | Audit trail of admin changes to products, prices, stock, promotions and orders (who, what, when) | S | P6 |

### 3.13 Notifications

| ID | Requirement | Pri | Phase |
|---|---|---|---|
| FR-NOT-01 | Transactional emails: welcome, order confirmed, order cancelled (with reason), shipment dispatched (tracking), delivered, refund issued | M | P5 |
| FR-NOT-02 | In-app notification centre with unread badge | S | P5 |
| FR-NOT-03 | Real-time push of order status changes to the customer's open browser tabs | S | P5 |
| FR-NOT-04 | Preferences: opt out of non-essential emails. Transactional emails cannot be disabled | S | P5 |
| FR-NOT-05 | Staff alerts in the admin app: low stock, new order awaiting dispatch | S | P5 |
| FR-NOT-06 | Delivery log with status and retry of failed emails | S | P5 |

## 4. Business rules

| ID | Rule |
|---|---|
| BR-01 | **Single store currency**, configurable (default USD, see decision D1). All money is stored with 2 decimal places and an ISO 4217 code |
| BR-02 | Displayed prices **exclude tax**. Tax is a configurable flat percentage (default 0%). A real tax engine is out of scope |
| BR-03 | **Price authority:** Catalog is the price owner. The cart shows current prices. The order uses prices as of order submission, re-validated server-side |
| BR-04 | **Stock reservation TTL: 15 minutes.** The checkout saga times out after **10 minutes**. On timeout, stock and coupon are released and the order is cancelled (reason `Timeout`) |
| BR-05 | An order is **Confirmed** only after stock is reserved, the coupon (if any) is reserved, and payment succeeded |
| BR-06 | Customers may cancel only **Confirmed** orders whose shipment has **not been dispatched**. Pending orders resolve automatically. Shipped orders need a return (out of scope) |
| BR-07 | Cancelling a paid order triggers a **full refund**, restocks the items and restores coupon usage |
| BR-08 | Cart limits: 10 units per line, 50 lines. Customer carts persist for 90 days of inactivity |
| BR-09 | Archived or inactive products cannot be added to the cart. Existing cart lines are flagged "unavailable" and excluded from checkout |
| BR-10 | **Coupons:** one per order. Codes are case-insensitive. The discount never exceeds the eligible subtotal. Free-shipping coupons zero only the shipping cost. Limits are checked at evaluation time and **enforced atomically** at reservation time |
| BR-11 | **Reviews:** one per customer per product. Requires a delivered order containing the product. New and edited reviews start as Pending unless auto-approval is on. Only Approved reviews count in ratings |
| BR-12 | **Shipping rates (seed data):** Standard: flat 5.00, free above 75.00, 3–5 days. Express: flat 15.00, 1–2 days |
| BR-13 | Order numbers: `ORD-{YYYY}-{6-digit sequence}`, unique and never reused |
| BR-14 | **Data retention:** orders, payments and shipments are kept 7 years (accounting). On account deletion, personal data in them is pseudonymised. Carts, wishlists, addresses and notifications are deleted |
| BR-15 | Staff actions that change money, stock or order state require a reason and are audited |

## 5. Key user journeys

| # | Journey | Expected outcome |
|---|---|---|
| J1 | **Happy path.** Guest browses a category, filters by brand and price, opens a product, logs in, adds two variants to the cart, checks out with Standard shipping and `pm_mock_success` | Order Confirmed within seconds. Confirmation email received. Stock decremented. Cart emptied of purchased items |
| J2 | **Payment declined.** Same as J1 with `pm_mock_declined` | Order Cancelled (PaymentFailed). Stock released. Cart still contains the items. Email explains the failure |
| J3 | **Sold out during checkout.** Two customers race for the last unit | Exactly one order Confirmed. The other is Cancelled (OutOfStock) with a clear message |
| J4 | **Fulfilment.** Order manager packs and dispatches an order with a tracking number. The mock carrier delivers it | Customer gets "dispatched" and "delivered" notifications. Order shows Delivered. The customer can now review the products |
| J5 | **Coupon.** Customer applies `WELCOME10` (10% off, single use per customer), then tries to use it again on a second order | The first order is discounted. The second checkout preview rejects the coupon with a clear reason |
| J6 | **Cancellation.** Customer cancels a Confirmed, not-yet-dispatched order | Order Cancelled. Refund issued. Stock restocked. Shipment cancelled. Coupon usage restored |
| J7 | **Admin catalog.** Catalog manager creates a product with three variants and images, publishes it, then changes a price | The product appears in search immediately (cache invalidated). Carts holding it show the new price |

## 6. Non-functional requirements (calibrated to the development laptop)

Reference machine: Intel i3-5005U (2C/4T), 15 GB RAM, Ubuntu 24.04, SSD. Performance targets are measured with the Docker Compose stack in **container mode** (no debugger, Release builds) and a warm cache.

| ID | Category | Requirement / target |
|---|---|---|
| NFR-RES-01 | **Resource budget** | Whole platform (containers + services + Angular dev server) ≤ **5 GB RAM** in dev mode; k3d cluster with all workloads ≤ **5 GB** (+1.2 GB when the observability lab is on). Every container has a memory limit |
| NFR-RES-02 | **Resource budget** | Docker images + build cache + volumes ≤ **15 GB** on the system partition (weekly prune) |
| NFR-RES-03 | **Start-up** | `scripts/dev-up.sh` (infra) healthy in ≤ 3 min; full Compose stack in ≤ 5 min; k3d cluster with all workloads Ready in ≤ 10 min |
| NFR-PERF-01 | Performance | Catalog read APIs p95 ≤ **500 ms at 10 req/s** |
| NFR-PERF-02 | Performance | Other APIs p95 ≤ **800 ms**; `POST /orders` (accepted) p95 ≤ **1.5 s** |
| NFR-PERF-03 | Performance | Order placed → Confirmed (mock payment) p95 ≤ **8 s** |
| NFR-PERF-04 | Frontend | Production build: Lighthouse performance ≥ 80 on the product page (desktop profile); initial bundle ≤ 300 kB compressed |
| NFR-SCAL-01 | Scalability | Services are stateless and scale horizontally. Demonstrated in k3d with HPA (Catalog and gateway scale 1 → 2). Laptop capacity target: **20 concurrent users, 5 orders/min** |
| NFR-AVAIL-01 | Availability | No uptime SLA (local environment). **Zero-downtime rolling update demonstrated** in k3d under light load |
| NFR-REL-01 | Reliability | **No lost orders, payments or stock changes**: transactional outbox, at-least-once delivery, idempotent consumers, DLQ (unchanged from v0.1) |
| NFR-REL-02 | Resilience | Stopping Notification or Redis never blocks browsing or checkout. Stopping Catalog makes checkout fail with a clear 503, never corrupt data |
| NFR-DR-01 | Recovery | Nightly and on-demand `pg_dump` of all databases; copy to an **external drive** (both partitions share one physical disk). RPO ≤ 24 h, RTO ≤ 1 h; restore tested once per milestone |
| NFR-SEC-01 | Security | Controls aligned with OWASP ASVS Level 2 and the OWASP API Security Top 10 (unchanged) |
| NFR-SEC-02 | Security | TLS in the k3d environment (mkcert local CA). No plaintext secrets in Git. Least privilege for every identity |
| NFR-PRIV-01 | Privacy | PII minimised in events and logs. Account deletion completed across services |
| NFR-OBS-01 | Observability | Every request and message traceable across services (Aspire Dashboard in dev; Grafana in the lab). `traceId` in logs and error responses |
| NFR-MAINT-01 | Maintainability | Each service builds, tests and deploys independently. Domain and application layers ≥ 80% line coverage |
| NFR-MAINT-02 | Maintainability | Fresh clone → running infra + one service + Angular app in ≤ 30 min (excluding first image downloads) |
| NFR-MAINT-03 | Build speed | Incremental build of one service ≤ 60 s; that service's unit tests ≤ 30 s; CI per service ≤ 10 min |
| NFR-A11Y-01 | Accessibility | WCAG 2.2 AA for the storefront |
| NFR-COMPAT-01 | Compatibility | Last two versions of evergreen browsers; responsive from 360 px to 1920 px |
| NFR-PORT-01 | Portability | Runs on any CNCF-conformant Kubernetes; no cloud-vendor APIs; the image storage port allows an S3 adapter later |

## 7. Assumptions

1. One store, one brand, one currency, one language (English) in v1.
2. Customers must be logged in to use cart, wishlist and checkout (decision D4).
3. Product counts are in the low thousands. PostgreSQL full-text search is sufficient.
4. Emails are captured by Mailpit (no real delivery in the local environment).
5. "Payment" means one charge (authorisation and capture together) in v1.
6. **The developer's laptop is the only machine.** There is no internet-facing deployment. Kubernetes runs locally in k3d and ephemerally in GitHub Actions. The v0.1 server design (archived) is the scale-up path.
7. Heavy test suites (full-stack E2E, Kubernetes smoke deploy, image scans) run on GitHub-hosted runners.

## 8. Glossary

| Term | Meaning |
|---|---|
| **SKU / Variant** | A sellable unit with its own price and stock (for example "Shoe X2, size 42, black"). Products group variants |
| **Reservation** | Stock held for a pending order for a limited time. Not yet deducted from on-hand stock |
| **Aggregate** | A cluster of domain objects changed together under one consistency boundary (DDD) |
| **Bounded context** | A boundary within which a domain model and its language are consistent. Roughly one microservice |
| **Integration event** | A message announcing that something happened in one service, consumed by others (past tense: `OrderConfirmed`) |
| **Command (message)** | A message asking one specific service to do something (imperative: `ReserveStock`) |
| **Saga** | A long-running business transaction across services, made of local transactions plus compensating actions |
| **Transactional outbox** | Storing outgoing messages in the same DB transaction as the state change, then relaying them to the broker |
| **Idempotency** | Processing the same request or message twice has the same effect as processing it once |
| **Replica / read model** | A service's local copy of another service's data, kept up to date by events |
| **DLQ** | Dead-letter queue: where messages go after exhausting retries, for inspection and replay |
