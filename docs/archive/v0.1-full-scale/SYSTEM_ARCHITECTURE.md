# System Architecture

| | |
|---|---|
| **Status** | Draft v0.1, awaiting review |
| **Date** | 2026-11-10 |
| **Related** | [MICROSERVICES_DESIGN.md](MICROSERVICES_DESIGN.md), [DATABASE_DESIGN.md](DATABASE_DESIGN.md), [SECURITY_DESIGN.md](SECURITY_DESIGN.md), [DOCKER_KUBERNETES_DESIGN.md](DOCKER_KUBERNETES_DESIGN.md) |

---

## 1. Architectural drivers

| Driver | Why it matters | Main architectural response |
|---|---|---|
| **Correctness of money and stock** | Lost or duplicated orders, payments or stock changes are unacceptable | Transactional outbox, idempotent consumers, orchestrated checkout saga, DB constraints, optimistic concurrency |
| **Learnability and maintainability** | One developer, part-time, long-lived learning project | Consistent service template, Clean Architecture, few well-justified technologies, ADRs |
| **Independent deployability** | Core microservices promise | Database per service, versioned contracts, per-service pipelines and Helm releases |
| **Operability on one server** | Self-managed Linux, no managed cloud | K3s, operators for stateful infra, GitOps, full observability, off-host backups |
| **Security** | Real customer data and admin powers | Keycloak OIDC, defence in depth (gateway + service authorisation), least privilege, secrets encryption |
| **Performance of browsing** | Most traffic is read-only catalog traffic | Redis-backed HybridCache, HTTP caching, efficient indexes, horizontal scaling of Catalog |

## 2. Architectural style

- **Microservices aligned to bounded contexts.** There are 10 business services, and each owns its data and its part of the domain language.
- **Clean Architecture inside each service.** Layers are Domain → Application → Infrastructure → API, with dependencies pointing inward.
- **API Gateway pattern.** One public entry point for the SPAs, which hides the internal topology.
- **Event-driven integration.** RabbitMQ carries integration events (publish/subscribe) and commands (point to point). The outbox and inbox patterns give reliability.
- **Database per service** on PostgreSQL, isolated by database and role.
- **Containerised and orchestrated.** Docker images run on K3s and are deployed through Helm and Argo CD (GitOps).

## 3. System context

```mermaid
flowchart LR
    customer(["Customer / Guest<br/>web browser"])
    staff(["Store staff<br/>admin browser"])
    subgraph platform["E-Commerce Platform - self-hosted K3s"]
        storefront["Storefront SPA"]
        admin["Admin SPA"]
        api["API Gateway + Microservices"]
        idp["Keycloak<br/>identity provider"]
    end
    smtp["SMTP relay<br/>Mailpit in dev"]
    pay["Mock payment provider<br/>simulated inside Payment"]
    carrier["Mock carrier<br/>simulated inside Shipping"]
    customer --> storefront
    staff --> admin
    storefront --> api
    admin --> api
    storefront -. "OIDC login" .-> idp
    admin -. "OIDC login + MFA" .-> idp
    api --> smtp
    api --> pay
    api --> carrier
```

The mock payment provider and mock carrier sit behind **ports** (interfaces) in the Payment and Shipping services. A real provider later becomes a new adapter. The domain does not change.

## 4. Container view

```mermaid
flowchart TB
    browser(["Browser"])
    subgraph edge["Edge"]
        traefik["Traefik ingress<br/>TLS termination, host routing,<br/>security headers, coarse rate limit"]
    end
    subgraph web["Web apps - nginx static"]
        sf["storefront<br/>Angular"]
        ad["admin<br/>Angular"]
    end
    gw["API Gateway<br/>YARP: routing, JWT pre-check,<br/>per-user rate limit, header hygiene"]
    kc["Keycloak<br/>OIDC / OAuth 2.0"]
    subgraph svcs["Microservices - ASP.NET Core .NET 10"]
        cat["Catalog"]
        inv["Inventory"]
        bsk["Basket"]
        ord["Ordering"]
        pay["Payment"]
        shp["Shipping"]
        prm["Promotion"]
        rev["Review"]
        cus["Customer"]
        ntf["Notification<br/>+ SignalR hub"]
    end
    subgraph data["Data and messaging"]
        pg[("PostgreSQL<br/>one database + role per service")]
        mq{{"RabbitMQ<br/>quorum queues"}}
        rd[("Redis<br/>cache, SignalR backplane")]
        s3[("SeaweedFS<br/>S3 API: product images")]
    end
    browser --> traefik
    traefik --> sf
    traefik --> ad
    traefik --> gw
    traefik --> kc
    gw --> cat & inv & bsk & ord & pay & shp & prm & rev & cus & ntf
    svcs --> pg
    svcs <--> mq
    cat --> rd
    prm --> rd
    ntf --> rd
    cat --> s3
    traefik -->|"media host, read-only"| s3
```

### Hostnames (production)

| Host | Routes to | Notes |
|---|---|---|
| `shop.example.com` | storefront (`/`), gateway (`/api`, `/hubs`) | Same origin for SPA and API, so no CORS is needed |
| `admin.example.com` | admin (`/`), gateway (`/api`) | Optional IP allowlist at Traefik |
| `auth.example.com` | Keycloak public endpoints | Keycloak admin console **not** exposed here |
| `auth-admin.example.com` | Keycloak admin console | IP allowlist or VPN only |
| `media.example.com` | SeaweedFS public-read bucket `product-images` | Read-only, cache headers |
| `registry.example.com`, `grafana.example.com`, `argocd.example.com` | Harbor, Grafana, Argo CD | Behind auth; Grafana and Argo CD are IP-restricted |

## 5. Logical layers

```mermaid
flowchart LR
    subgraph L1["Presentation"]
        a1["Angular storefront"]
        a2["Angular admin"]
    end
    subgraph L2["Edge + Gateway"]
        b1["Traefik"]
        b2["YARP gateway"]
    end
    subgraph L3["Business services"]
        c1["10 microservices"]
    end
    subgraph L4["Integration"]
        d1["RabbitMQ"]
    end
    subgraph L5["State"]
        e1["PostgreSQL"]
        e2["Redis"]
        e3["SeaweedFS"]
    end
    subgraph X["Cross-cutting"]
        x1["Keycloak"]
        x2["OpenTelemetry → Prometheus / Loki / Tempo / Grafana"]
    end
    L1 --> L2 --> L3
    L3 <--> L4
    L3 --> L5
```

## 6. Communication rules

These rules decide whether an interaction is **synchronous (HTTP)** or **asynchronous (RabbitMQ)**:

| # | Rule |
|---|---|
| R1 | **Browser → system** is always synchronous REST through the gateway. Long-running operations return `202 Accepted` plus a status resource (polling or SignalR push). |
| R2 | **State changes that other services react to** are announced as **integration events** (publish/subscribe). The publisher does not know its consumers. |
| R3 | **Steps of a multi-service business transaction** are sent as **commands** to the one service that owns the capability (point to point), orchestrated by a saga. |
| R4 | **Synchronous service-to-service calls are allowed only for queries that need fresh, authoritative data during a user request**, where a stale replica would be wrong (prices at checkout, coupon evaluation, shipping quote). They must be idempotent, have timeouts and circuit breakers, and use internal endpoints (`/internal/v1/...`). |
| R5 | **Data needed frequently from another service** is **replicated** locally from events (event-carried state transfer). Examples: product snapshots in Basket, ratings and stock status in Catalog. |
| R6 | **No shared databases. No distributed (2PC) transactions. No synchronous call chains deeper than one hop** (gateway → service → service at most). |
| R7 | A service never blocks its own write path on another service being available, except Ordering at checkout (R4), which is a deliberate, documented trade-off. |

### Synchronous dependency map

```mermaid
flowchart LR
    gw["API Gateway"] --> all["All services<br/>public + admin endpoints"]
    ord["Ordering"] -->|"pricing quote"| cat["Catalog"]
    ord -->|"evaluate coupon"| prm["Promotion"]
    ord -->|"shipping quote"| shp["Shipping"]
    allsvc["All services"] -.->|"JWKS, cached"| kc["Keycloak"]
    ord -.->|"client-credentials token, cached"| kc
```

That is the **only** service-to-service HTTP in the system. Everything else is messaging.

## 7. Key flows

### 7.1 Browsing (cache-aside with HybridCache)

```mermaid
sequenceDiagram
    autonumber
    actor C as Customer
    participant GW as API Gateway
    participant CAT as Catalog
    participant L1 as In-memory cache (L1)
    participant RD as Redis (L2)
    participant DB as catalog_db
    C->>GW: GET /api/v1/products/trail-running-shoe-x2
    GW->>CAT: forward (anonymous allowed)
    CAT->>L1: get product:slug
    alt L1 hit
        L1-->>CAT: product DTO
    else L1 miss
        CAT->>RD: get product:slug
        alt Redis hit
            RD-->>CAT: product DTO (populate L1)
        else Redis miss
            CAT->>DB: query (AsNoTracking projection)
            DB-->>CAT: rows
            CAT->>RD: set (TTL 10 min)
        end
    end
    CAT-->>C: 200 OK + ETag + Cache-Control
```

Writes in Catalog invalidate the affected keys. HybridCache also protects against stampedes (concurrent misses for the same key share one DB query).

### 7.2 Authentication

See [SECURITY_DESIGN.md §3](SECURITY_DESIGN.md) for the Authorization Code + PKCE flow and the client-credentials flow.

### 7.3 Checkout (orchestrated saga)

```mermaid
sequenceDiagram
    autonumber
    actor C as Customer (Angular)
    participant GW as API Gateway
    participant ORD as Ordering
    participant CAT as Catalog
    participant PRM as Promotion
    participant SHP as Shipping
    participant MQ as RabbitMQ
    participant INV as Inventory
    participant PAY as Payment
    C->>GW: POST /api/v1/orders (Idempotency-Key)
    GW->>ORD: forward with JWT
    ORD->>CAT: POST /internal/v1/pricing/quote
    CAT-->>ORD: authoritative prices, active flags
    ORD->>PRM: POST /internal/v1/promotions/evaluate
    PRM-->>ORD: discount breakdown
    ORD->>SHP: POST /internal/v1/shipping/quotes
    SHP-->>ORD: shipping cost
    Note over ORD: ONE local transaction - insert Order (Pending),<br/>CheckoutSaga state, outbox message ReserveStock
    ORD-->>C: 202 Accepted (orderId, orderNumber, Pending)
    ORD-)MQ: ReserveStock (relayed from outbox)
    MQ-)INV: ReserveStock
    INV-)MQ: StockReserved
    MQ-)ORD: StockReserved
    opt coupon applied
        ORD-)MQ: ReserveCoupon
        MQ-)PRM: ReserveCoupon
        PRM-)MQ: CouponReserved
        MQ-)ORD: CouponReserved
    end
    ORD-)MQ: ProcessPayment
    MQ-)PAY: ProcessPayment
    PAY-)MQ: PaymentSucceeded
    MQ-)ORD: PaymentSucceeded
    Note over ORD: Order becomes Confirmed
    ORD-)MQ: CommitStock, ConfirmCoupon, OrderConfirmed
    C->>GW: GET /api/v1/orders/{id} (poll) or SignalR push
```

Order status (customer-visible):

```mermaid
stateDiagram-v2
    [*] --> Pending: order placed
    Pending --> Confirmed: payment succeeded
    Pending --> Cancelled: out of stock, coupon invalid, payment failed, timeout
    Confirmed --> Shipped: shipment dispatched
    Confirmed --> Cancelled: cancelled before dispatch, refund issued
    Shipped --> Delivered: shipment delivered
    Delivered --> [*]
    Cancelled --> [*]
```

Saga state machine (internal to Ordering):

```mermaid
stateDiagram-v2
    [*] --> AwaitingStock: ReserveStock sent
    AwaitingStock --> AwaitingCoupon: StockReserved (coupon present)
    AwaitingStock --> AwaitingPayment: StockReserved (no coupon)
    AwaitingStock --> Failed: StockReservationFailed
    AwaitingCoupon --> AwaitingPayment: CouponReserved
    AwaitingCoupon --> Compensating: CouponReservationFailed
    AwaitingPayment --> Completed: PaymentSucceeded
    AwaitingPayment --> Compensating: PaymentFailed
    AwaitingStock --> Compensating: CheckoutTimeout
    AwaitingCoupon --> Compensating: CheckoutTimeout
    AwaitingPayment --> Compensating: CheckoutTimeout
    Compensating --> Failed: ReleaseStock and ReleaseCoupon sent
    Completed --> [*]
    Failed --> [*]
```

### 7.4 Fulfilment and after-sales

```mermaid
sequenceDiagram
    autonumber
    participant ORD as Ordering
    participant MQ as RabbitMQ
    participant SHP as Shipping
    participant NTF as Notification
    participant BSK as Basket
    participant REV as Review
    actor OM as Order Manager
    ORD-)MQ: OrderConfirmed
    MQ-)SHP: create Shipment (Pending)
    MQ-)NTF: email + in-app "Order confirmed"
    MQ-)BSK: remove purchased lines from cart
    OM->>SHP: pack, then dispatch (carrier, tracking no.)
    SHP-)MQ: ShipmentDispatched
    MQ-)ORD: Order becomes Shipped
    MQ-)NTF: "Your order is on its way" (tracking)
    SHP-)MQ: ShipmentDelivered (admin or mock carrier)
    MQ-)ORD: Order becomes Delivered
    ORD-)MQ: OrderDelivered
    MQ-)REV: record review eligibility per product
    MQ-)NTF: "Delivered - leave a review"
```

## 8. Event-driven architecture

### 8.1 Technology

- **RabbitMQ 4.x** as the broker. **Quorum queues** for all durable queues (replicated and data-safe; classic mirrored queues were removed in RabbitMQ 4). Publisher confirms are on.
- **Wolverine** (MIT) as the .NET messaging framework. It provides the RabbitMQ transport, the **transactional outbox and inbox on PostgreSQL** integrated with EF Core, retry and error policies, scheduled messages (timeouts), **sagas** persisted through EF Core, and OpenTelemetry instrumentation.
- Application code depends on a small port (`IIntegrationEventPublisher`, `ICommandSender`) defined in `BuildingBlocks.Application`. Wolverine is referenced only from Infrastructure and the composition root. If we ever have to swap the library, the change stays in one layer.

> The Wolverine-specific configuration (exact topology declarations, dead-letter mode, saga storage) is validated in the **P3 spike** (DEVELOPMENT_ROADMAP.md) before it is rolled out to all services.

### 8.2 Message kinds

| Kind | Scope | Naming | Delivery | Example |
|---|---|---|---|---|
| **Domain event** | In-process, inside one service | Past tense | Dispatched before or within `SaveChanges` in the same transaction | `ProductPriceChangedDomainEvent` |
| **Integration event** | Cross-service, publish/subscribe | Past tense, versioned | Outbox → topic exchange → each subscriber's queue | `ordering.order.confirmed.v1` |
| **Command** | Cross-service, point to point | Imperative, versioned | Outbox → direct exchange → the owner's command queue | `inventory.reserve-stock.v1` |
| **Reply event** | Result of a command | Past tense | Published as a normal integration event; the saga correlates by `orderId` | `inventory.stock.reserved.v1` |

Domain events are translated to integration events in the Application layer. Internal model details never leak into contracts.

### 8.3 Exchange and queue topology

| Element | Convention | Owner |
|---|---|---|
| Event exchange | `{publisher}.events`, type **topic**, durable | Publisher |
| Event routing key | `{publisher}.{aggregate}.{event}.v{n}`, e.g. `ordering.order.confirmed.v1` | Publisher |
| Command exchange | `{receiver}.commands`, type **direct**, durable | Receiver |
| Command queue | `{receiver}.commands` (quorum) | Receiver |
| Subscriber queue | `{consumer}.{publisher}-events` (quorum), bound with the routing keys the consumer handles | Consumer |
| Dead-letter queue | `{queue}.dlq` via a dead-letter exchange `dlx` (direct) | Consumer |
| Virtual hosts | `/staging`, `/prod` (one RabbitMQ cluster, isolated environments) | Platform |

```mermaid
flowchart LR
    subgraph ordering["Ordering service"]
        ob["Outbox relay"]
    end
    ex1{{"ordering.events<br/>topic exchange"}}
    q1[["shipping.ordering-events"]]
    q2[["notification.ordering-events"]]
    q3[["basket.ordering-events"]]
    q4[["review.ordering-events"]]
    dlx{{"dlx<br/>direct exchange"}}
    dlq1[["shipping.ordering-events.dlq"]]
    ob -->|"ordering.order.confirmed.v1"| ex1
    ex1 -->|"ordering.order.confirmed.v1<br/>ordering.order.cancelled.v1"| q1
    ex1 -->|"ordering.order.*.v1"| q2
    ex1 -->|"ordering.order.confirmed.v1"| q3
    ex1 -->|"ordering.order.delivered.v1"| q4
    q1 -. "rejected after retries" .-> dlx --> dlq1
```

Why one queue per consumer **and** per publisher: a backlog or poison message from one source does not block unrelated messages, and queue depth metrics show where a problem is.

### 8.4 Contracts and versioning

- Contracts are C# `record`s in the publisher's `*.Contracts` project (or the receiver's, for commands). Consumers reference only that project.
- Wire format: JSON (System.Text.Json, camelCase). Wolverine's envelope carries message id, correlation id, causation id, timestamps and the W3C `traceparent`.
- **Message identity** is the stable alias (`ordering.order.confirmed.v1`), not the CLR type name. Renaming a C# type never breaks the wire.
- **Evolution rules:**
  1. Additive changes only (new optional fields). Consumers are *tolerant readers* and ignore unknown fields.
  2. Never rename, remove or change the meaning or type of a field.
  3. A breaking change means a **new message version** (`.v2`). The publisher emits both versions until every consumer has migrated, then retires `.v1`.
  4. Snapshot tests (Verify) on serialized contracts fail CI on accidental breaking changes.
- **PII minimisation:** events carry identifiers, not personal data, unless the consumer genuinely needs a snapshot. For example, `OrderConfirmed` carries the shipping address because Shipping needs it. Emails are **not** carried; Notification keeps its own recipient replica.

Example (`ordering.order.confirmed.v1` payload):

```json
{
  "orderId": "01933b7e-8f2a-7c4d-9b1e-3f5a2c8d9e10",
  "orderNumber": "ORD-2026-000123",
  "customerId": "5f0c1a7e-2b3d-4c5e-8f9a-0b1c2d3e4f50",
  "currency": "USD",
  "lines": [
    { "productId": "…", "variantId": "…", "sku": "SHOE-X2-42-BLK", "name": "Trail Running Shoe X2 - 42 / Black", "quantity": 1, "unitPrice": 89.99 }
  ],
  "totals": { "subtotal": 89.99, "discount": 9.00, "shipping": 0.00, "tax": 0.00, "grandTotal": 80.99 },
  "shippingMethodCode": "STANDARD",
  "shippingAddress": { "recipientName": "…", "line1": "…", "city": "…", "postalCode": "…", "countryCode": "US" },
  "confirmedAt": "2026-11-10T14:03:27Z"
}
```

### 8.5 Delivery guarantees

The broker delivers **at least once**. The system as a whole achieves **effectively once** processing:

| Layer | Mechanism |
|---|---|
| Producer | **Transactional outbox**: the state change and the outgoing message are committed in one PostgreSQL transaction, then relayed by a background agent with publisher confirms. No dual-write problem. |
| Broker | Durable quorum queues, persistent messages, manual acks after successful processing. |
| Consumer, technical | **Durable inbox**: the message id is recorded in the consumer's DB in the same transaction as the handler's changes. Redeliveries are detected and skipped. |
| Consumer, business | **Natural idempotency** through unique constraints and state checks (e.g. `stock_reservations.order_id UNIQUE`, `coupon_redemptions.order_id UNIQUE`, `notifications(source_message_id, channel) UNIQUE`). A handler that sees "already done" acknowledges and exits. |

```mermaid
sequenceDiagram
    participant H as Use-case handler
    participant DB as Service DB
    participant R as Outbox relay
    participant MQ as RabbitMQ
    participant CH as Consumer handler
    participant CDB as Consumer DB
    H->>DB: BEGIN, change aggregate, insert outgoing envelope, COMMIT
    R->>DB: read pending envelopes
    R->>MQ: publish (publisher confirm)
    R->>DB: delete envelope after confirm
    MQ->>CH: deliver (at least once)
    CH->>CDB: BEGIN, inbox check by message id, apply change, insert inbox row, COMMIT
    CH-->>MQ: ack
```

### 8.6 Retries, dead-lettering and poison messages

| Failure type | Policy |
|---|---|
| Transient (DB deadlock or timeout, broker blip, HTTP 503 from a dependency) | **Immediate retries:** 3 attempts with 100 ms, 500 ms and 2 s cooldown |
| Still failing | **Scheduled retries** (durable, message rescheduled rather than blocking the consumer): +30 s, +2 min, +10 min |
| Exhausted | Moved to the **dead-letter queue**, and the `messages_dead_lettered_total` metric is incremented → **alert** |
| Non-transient (validation failure, deserialization error, unknown message) | Straight to DLQ, no retries |
| Business rejection (e.g. insufficient stock) | **Not an error.** The handler publishes a failure reply event (`StockReservationFailed`) and acks |

**Replay:** after the fix is deployed, DLQ messages are moved back to the source queue (Wolverine dead-letter replay or a RabbitMQ shovel), following `docs/runbooks/replay-dead-letters.md`. Because consumers are idempotent, replay is safe.

The quorum queue `delivery-limit` is set as a broker-level backstop against infinite redelivery loops.

### 8.7 Ordering and concurrency

RabbitMQ preserves order per queue only if there is one consumer and no retries. We **do not rely on message order**:

- Replicas (product snapshots, ratings, availability) carry a monotonically increasing **`version`** from the source aggregate. Consumers apply an update only if `incoming.version > stored.version`.
- Saga messages are correlated by `orderId`. The saga state machine ignores messages that are invalid for the current state, and handles late replies (§8.8).
- Handlers that update the same aggregate use optimistic concurrency (`xmin`). A conflict causes a retry.

### 8.8 Saga pattern

**Orchestration for checkout** (one place to see state, timeouts and compensation). **Choreography everywhere else** (simple reactions: send email, clear cart, update replica).

| Step | Command (to) | Success reply | Failure reply | Compensation if a later step fails |
|---|---|---|---|---|
| 1 | `ReserveStock` (Inventory) | `StockReserved` | `StockReservationFailed` | `ReleaseStock` |
| 2 (if coupon) | `ReserveCoupon` (Promotion) | `CouponReserved` | `CouponReservationFailed` | `ReleaseCoupon` |
| 3 | `ProcessPayment` (Payment) | `PaymentSucceeded` | `PaymentFailed` | `RefundPayment` (only in late-success cases, see below) |
| 4 | (on success) `CommitStock`, `ConfirmCoupon`, publish `OrderConfirmed` | n/a | n/a | n/a |

**Timeouts:** when the saga starts, it schedules a durable `CheckoutTimeout` message for +10 minutes. If the saga is still active when the message arrives, it compensates and cancels with reason `Timeout`. Inventory also expires reservations after 15 minutes on its own (a safety net if the saga never sends a release).

**Late replies** (the tricky part):

| Situation | Handling |
|---|---|
| `PaymentSucceeded` arrives **after** the saga timed out and cancelled | The saga (or the Ordering handler for a completed saga) sends `RefundPayment`. The order stays Cancelled. An alert metric is incremented |
| `StockReserved` arrives after cancellation | Send `ReleaseStock` (idempotent) |
| Duplicate replies | Ignored through the inbox, plus state checks |

**Cancellation after confirmation** (customer or admin, before dispatch) is a simple choreographed flow. Ordering marks the order Cancelled, then sends `ReleaseStock` (which restocks committed stock), `RefundPayment` and `ReleaseCoupon`, and publishes `OrderCancelled`. Shipping cancels the pending shipment.

### 8.9 Messaging observability

- W3C trace context propagates through message headers, so one trace shows HTTP → outbox → RabbitMQ → consumer → next command.
- Metrics: publish and consume rates, handler duration, retries, dead-letters, **outbox backlog (age of the oldest pending envelope)**, queue depth (RabbitMQ Prometheus plugin).
- Alerts: any DLQ message, outbox backlog older than 60 s, queue depth growing for 10 minutes. See DEVOPS_AND_MONITORING.md.

## 9. Data architecture (summary)

- PostgreSQL 18. **One database and one login role per service.** A role can connect only to its own database. Dev and production run one PostgreSQL cluster hosting all service databases; a service can move to its own cluster without code changes (only the connection string).
- **References across services are IDs only**, never foreign keys.
- **Replicated data** is listed in [DATABASE_DESIGN.md §9](DATABASE_DESIGN.md) with source event, staleness tolerance and rebuild procedure.
- Schema changes: EF Core migrations per service, applied by a Kubernetes Job before rollout, following the expand/contract rule for zero downtime.

## 10. Caching strategy (Redis)

| What | Where | Pattern | TTL / invalidation |
|---|---|---|---|
| Product detail, category tree, brand list | Catalog | HybridCache (L1 in-memory + L2 Redis) | 10 min TTL plus explicit invalidation on write and on replica updates |
| Product listing and search result pages | Catalog | HybridCache keyed by normalised query | 60 s TTL (short, because filters multiply keys) |
| Active promotions and coupon definitions | Promotion | HybridCache | 5 min TTL plus invalidation on admin change. **Usage counters are never cached** |
| Shipping methods | Shipping | In-memory only | 10 min |
| SignalR backplane | Notification | Redis pub/sub | n/a |
| HTTP caching | Browser and Traefik | `Cache-Control: public, max-age=60` + `ETag` on public catalog GETs | 304 on `If-None-Match` |

**Not cached in Redis:** carts (PostgreSQL is the source of truth and is fast enough), anything that must be transactionally consistent (stock, coupon usage, idempotency keys). **Not used as:** primary data store, message broker or distributed lock. If Redis is unavailable, services fall back to the database (cache failures are logged, never thrown to users).

## 11. Search architecture

- v1 uses **PostgreSQL full-text search** in Catalog:
  - A stored generated `tsvector` column (weighted: name A, brand and category B, description C) with a GIN index. Queries use `websearch_to_tsquery` and rank with `ts_rank_cd`.
  - The `pg_trgm` extension with a GIN trigram index on name, for typo-tolerant autocomplete and fuzzy fallback.
  - Filters on indexed columns. Variant options are stored as `jsonb` with a GIN index.
- **Upgrade path:** if relevance, facets or scale outgrow PostgreSQL, add a search service backed by OpenSearch (Apache 2.0) or Meilisearch (MIT), fed by Catalog events. The public API stays the same. Not planned for v1.

## 12. Object storage

- **SeaweedFS** with the S3 API (Apache 2.0). Bucket `product-images` is public-read through `media.example.com`. Bucket `backups` is private (database backups, before they are copied off-host).
- Upload flow: admin uploads through the Catalog API (multipart). Catalog validates size, MIME type **and magic bytes**, re-encodes to WebP (optional, P7), stores the object with a content-addressed key (`products/{productId}/{sha256}.webp`), and records the key. Image URLs are immutable, so they can be cached forever (`Cache-Control: max-age=31536000, immutable`).
- Code uses the S3 API through `AWSSDK.S3` (Apache 2.0, generic S3 client) with path-style addressing. Any S3-compatible store (Garage, Ceph RGW, a MinIO fork) can replace SeaweedFS through configuration only.

## 13. Cross-cutting concerns

| Concern | Approach |
|---|---|
| Configuration | `appsettings.json` → environment-specific file → environment variables (12-factor). Kubernetes ConfigMaps and Secrets map to environment variables. Options are validated at startup (`ValidateOnStart`) |
| Logging | `ILogger` structured logging → OpenTelemetry → Loki. Console JSON fallback. PII redaction (see DEVOPS_AND_MONITORING.md) |
| Tracing and metrics | OpenTelemetry .NET SDK, configured once in `BuildingBlocks.Web` ("service defaults") |
| Resilience (HTTP) | `Microsoft.Extensions.Http.Resilience` standard handler: attempt timeout 2 s, total 6 s, 2 retries with jitter (idempotent calls only), circuit breaker |
| Resilience (messaging) | Wolverine retry and error policies (§8.6) |
| Health | `/health/live` (process only) and `/health/ready` (DB, RabbitMQ). Not exposed through the gateway |
| Time | All timestamps in UTC (`timestamptz`, `DateTimeOffset`), `TimeProvider` injected for testability |
| IDs | **UUIDv7** generated in the application (`Guid.CreateVersion7()`): time-ordered (index-friendly) and safe to generate before insert |
| Errors | RFC 9457 Problem Details everywhere, with `traceId` |
| Feature flags | Configuration-based flags via `Microsoft.FeatureManagement` (MIT) for staged rollouts (e.g. SignalR push). No flag server |
| Auditing | Admin mutations write an audit record (user, action, entity, before/after summary) in the owning service's DB |

## 14. Deployment views

**Local development (Docker Compose):** infrastructure runs in containers. Services run either from the IDE (`dotnet watch`, hot reload) or as containers. See [DOCKER_KUBERNETES_DESIGN.md §3](DOCKER_KUBERNETES_DESIGN.md).

```mermaid
flowchart LR
    subgraph laptop["Developer machine"]
        ide["IDE / dotnet watch<br/>services under development"]
        ng["ng serve<br/>storefront :4200, admin :4300"]
        subgraph compose["Docker Compose"]
            pg[("postgres")]
            mq{{"rabbitmq"}}
            rd[("redis")]
            kc["keycloak"]
            sw[("seaweedfs")]
            mp["mailpit"]
            lgtm["otel-lgtm<br/>Grafana, Prometheus, Loki, Tempo"]
            other["other services<br/>as containers"]
        end
    end
    ng --> ide
    ide --> pg & mq & rd & kc & sw & mp
    ide -.-> lgtm
```

**Production (K3s on Ubuntu):** see [DOCKER_KUBERNETES_DESIGN.md §4](DOCKER_KUBERNETES_DESIGN.md).

## 15. Scalability and availability

- All business services are **stateless** (state lives in PostgreSQL, Redis, RabbitMQ, S3), so they scale horizontally with HPA. Catalog and the gateway take most traffic and are scaled first.
- Message consumers scale by adding replicas: competing consumers on the same queue, safe because of idempotency.
- **Honest limitation:** with a single node, losing the server means downtime. Replicas protect against process crashes and allow zero-downtime deployments. **Path to HA:** three K3s server nodes (embedded etcd), CNPG with 1 primary + 2 replicas, a 3-node RabbitMQ quorum cluster, and Longhorn for replicated volumes. No application changes are needed.

## 16. Technical challenges and trade-offs

| # | Challenge / trade-off | Impact | Decision and mitigation |
|---|---|---|---|
| 1 | **10 services for one developer** | High cognitive and operational load | Strict service template, generic Helm chart, reusable CI workflows. Services are introduced phase by phase, so you never start ten at once |
| 2 | **Distributed checkout** (stock + coupon + payment) | Risk of inconsistent state, overselling, charging for cancelled orders | Orchestrated saga, outbox and inbox, timeouts, late-reply compensation, reconciliation job, end-to-end tests for failure paths |
| 3 | **Sync calls in checkout** (Catalog, Promotion, Shipping) | Checkout availability depends on 3 services | Accepted: prices and coupons must be authoritative. Mitigated with timeouts, circuit breakers, cached read paths, and a clear 503 "try again". Alternative (local replicas of prices and coupons) is documented for later |
| 4 | **Eventual consistency of replicas** | Cart can briefly show a stale price; ratings lag | Versioned events, price re-validation at checkout, UI messaging ("price updated"), rebuild runbooks |
| 5 | **Replica bootstrap** | A new consumer has no historical data | Each source service exposes an internal paged "snapshot" endpoint, or an admin command that republishes current state, used by the rebuild runbook |
| 6 | **Single server** | No node-level HA. Backups on the same disk are not backups | Off-host backup copy (rclone to a second machine), quarterly restore drills, documented path to 3 nodes |
| 7 | **Resource footprint** (Harbor, observability, Keycloak) | 32 GB RAM needed for everything | Sized deployments. Optional components (Harbor → GHCR fallback, tail sampling) can be cut. Retention limits |
| 8 | **SPA token security** | Tokens in browser storage are exposed to XSS | Short-lived access tokens, refresh-token rotation, strict CSP. BFF upgrade path in SECURITY_DESIGN.md |
| 9 | **SEO for a SPA storefront** | Product pages are poorly indexed without SSR | Angular SSR with hydration added in P11. The routing design keeps it possible from day one |
| 10 | **Search quality on PostgreSQL** | Weaker relevance and faceting than a search engine | Good enough at our scale. Search engine upgrade path (§11) |
| 11 | **Zero-downtime schema changes** | Rolling deployments run old and new code against one schema | Expand/contract migrations, forward-only, reviewed SQL scripts |
| 12 | **Debugging async flows** | Hard to see why an order is stuck | Tracing from P3, saga state visible in the admin order detail, DLQ alerts, correlation IDs in every log |
| 13 | **Monorepo vs independent deployability** | Shared code can couple services | Contracts-only references enforced by architecture tests. BuildingBlocks limited to technical concerns. Path-filtered pipelines |
| 14 | **Dependency licensing churn** | Libraries can turn commercial mid-project | License check for every dependency. Messaging behind a port. Watch-list in TECHNOLOGY_DECISIONS.md |
| 15 | **Cancel vs dispatch race** | Order cancelled while staff are dispatching | Shipping rejects dispatch for cancelled orders. Dispatch-after-cancel raises an admin alert for manual resolution (returns are out of scope) |

## 17. Risk register

| Risk | Likelihood | Impact | Mitigation | Owner phase |
|---|---|---|---|---|
| Wolverine does not fit a needed pattern | Low | Medium | P3 spike before rollout. Messaging is behind ports. Fallbacks: MassTransit v8, the OpenTransit fork, Rebus | P3 |
| Scope creep stalls the project | High | High | MVP milestone at P4. Optional backlog (P11) kept separate | All |
| Server resources insufficient | Medium | Medium | Sizing table, staging on fewer replicas, optional components | P8 |
| Data loss from disk failure | Low | Very high | WAL archiving + off-host copy + restore drills | P10 |
| Keycloak misconfiguration (open registration of staff roles, weak policies) | Medium | High | Realm stored as code and reviewed. Staff roles never default. MFA required | P1 |
