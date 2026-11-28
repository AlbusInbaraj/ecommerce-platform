# System Architecture

| | |
|---|---|
| **Status** | Draft v0.2 (laptop-scale edition), awaiting review |
| **Date** | 2026-11-17 |
| **Related** | [MICROSERVICES_DESIGN.md](MICROSERVICES_DESIGN.md), [DATABASE_DESIGN.md](DATABASE_DESIGN.md), [SECURITY_DESIGN.md](SECURITY_DESIGN.md), [DOCKER_KUBERNETES_DESIGN.md](DOCKER_KUBERNETES_DESIGN.md) |

---

## 1. Architectural drivers

| Driver | Why it matters | Main response |
|---|---|---|
| **Fits a 2-core / 15 GB laptop** | The only machine available | 5 services (not 10), memory-capped containers, lightweight dev observability, k3d instead of a server, heavy tests in CI |
| **Correctness of money and stock** | Lost or duplicated orders, payments or stock changes are unacceptable | Transactional outbox, idempotent consumers, orchestrated checkout saga, DB constraints, optimistic concurrency |
| **Learnability and maintainability** | Solo, part-time, long-lived learning project | One service template, Clean Architecture, explicit modules, few technologies, ADRs |
| **Independent deployability** | Core microservice promise | Database per service, versioned contracts, per-service pipelines and Helm releases |
| **Evolvability to full scale** | A server may come later | Modules with their own DB schema and facade, so they can be split into services without redesign (v0.1 is the target) |
| **Security** | Real-world practice | Keycloak OIDC, authorisation in every service, least privilege, encrypted secrets |

## 2. Architectural style

- **Microservices aligned to bounded contexts**: **5 business services**. Where v0.1 had separate services for closely related contexts, v0.2 hosts them as **modules inside one service** (a "modular microservice"). Each module has its own folder, DB schema and facade.
- **Clean Architecture inside each service** (Domain → Application → Infrastructure → API).
- **API Gateway** (YARP) as the single entry point.
- **Event-driven integration** over RabbitMQ (events publish/subscribe, commands point to point), with outbox and inbox.
- **Database per service** on PostgreSQL; **schema per module**.
- **Containerised** (Docker Compose for daily work) and **orchestrated** on K3s via k3d for Kubernetes practice.

## 3. System context

```mermaid
flowchart LR
    customer(["Customer / Guest<br/>browser"])
    staff(["Store staff<br/>same app, /admin area"])
    subgraph platform["E-Commerce Platform - developer laptop"]
        web["Angular app"]
        api["API Gateway + 5 microservices"]
        idp["Keycloak"]
    end
    smtp["Mailpit<br/>captures email"]
    pay["Mock payment provider<br/>inside Payment"]
    carrier["Mock carrier<br/>inside Ordering - Shipping module"]
    customer --> web
    staff --> web
    web --> api
    web -. "OIDC login" .-> idp
    api --> smtp
    api --> pay
    api --> carrier
```

## 4. Container view

```mermaid
flowchart TB
    browser(["Browser"])
    web["Angular app<br/>ng serve in dev, nginx in containers"]
    kc["Keycloak<br/>OIDC / OAuth 2.0"]
    gw["API Gateway - YARP<br/>routing, JWT pre-check, rate limit"]
    subgraph svcs["Microservices - ASP.NET Core .NET 10"]
        cat["Catalog<br/>Products | Inventory | Reviews"]
        cus["Customer<br/>Profiles | Basket"]
        ord["Ordering<br/>Orders | Promotions | Shipping"]
        pay["Payment"]
        ntf["Notification<br/>+ SignalR hub"]
    end
    subgraph data["Data and messaging"]
        pg[("PostgreSQL<br/>5 service DBs + keycloak")]
        mq{{"RabbitMQ<br/>quorum queues"}}
        rd[("Redis<br/>64 MB cache")]
        fs[("Media volume<br/>product images")]
    end
    dash["Aspire Dashboard<br/>OTLP: traces, metrics, logs"]
    mail["Mailpit"]
    browser --> web
    browser --> kc
    browser -->|"/api, /hubs, /media"| gw
    gw --> cat & cus & ord & pay & ntf
    svcs --> pg
    svcs <--> mq
    cat --> rd
    cat --> fs
    ntf --> mail
    svcs -. "OTLP" .-> dash
```

### Local hostnames

| Environment | Angular | API | Keycloak | Tools |
|---|---|---|---|---|
| Dev (Compose + IDE) | `http://localhost:4200` (`ng serve`, proxies `/api`, `/hubs`, `/media` to the gateway) | `http://localhost:5000` | `http://localhost:8180` | Aspire `http://localhost:18888`, RabbitMQ `:15672`, Mailpit `:8025` |
| k3d cluster | `https://shop.localhost` (`/api`, `/hubs`, `/media` → gateway) | same origin | `https://auth.localhost` | `https://dash.localhost`, `https://mail.localhost`, `https://grafana.localhost` (lab) |

`*.localhost` names resolve to 127.0.0.1 on Ubuntu (systemd-resolved). TLS uses an **mkcert** local CA (SECURITY_DESIGN.md §10).

## 5. Inside a service: modules

```mermaid
flowchart LR
    subgraph catalog["Catalog service (one process, one DB)"]
        p["Products module<br/>schema: catalog"]
        i["Inventory module<br/>schema: inventory"]
        r["Reviews module<br/>schema: reviews"]
        p -. "IInventoryModule facade" .-> i
        r -. "in-process event: RatingChanged" .-> p
        i -. "in-process event: StockStatusChanged" .-> p
    end
```

Rules (enforced by architecture tests):

1. A module owns its tables (schema). Other modules **never** read or write them directly.
2. Modules call each other only through a small **facade interface** or **in-process domain events** handled in the same transaction.
3. Each module's code lives under its own namespace in each layer (`Catalog.Domain.Inventory`, `Catalog.Application.Inventory`, …).
4. Splitting a module into its own service later means: move its folders to a new service, replace the facade with an HTTP client or messages, and move its schema to a new database. No redesign is needed. This is how v0.2 grows back into v0.1.

## 6. Communication rules

| # | Rule |
|---|---|
| R1 | **Browser → system** is synchronous REST through the gateway. Long-running operations return `202 Accepted` plus a status resource (polling or SignalR push). |
| R2 | **State changes other services react to** are published as **integration events**. |
| R3 | **Steps of a cross-service business transaction** are **commands** to the owning service, orchestrated by a saga. |
| R4 | **Synchronous service-to-service calls only for fresh, authoritative data during a user request.** v0.2 has **exactly one**: Ordering → Catalog pricing quote at checkout. |
| R5 | Frequently needed foreign data is **replicated** from events (product snapshots in Customer's Basket module). |
| R6 | No shared databases, no 2PC, no call chains deeper than gateway → service → service. |
| R7 | **Inside a service**, modules use in-process facades and events (same transaction), never messages. |

```mermaid
flowchart LR
    gw["API Gateway"] --> all["All 5 services"]
    ord["Ordering"] -->|"POST /internal/v1/pricing/quote"| cat["Catalog"]
    cus["Customer"] -.->|"Admin API: disable user on account deletion"| kc["Keycloak"]
    svc["All services"] -.->|"JWKS, cached"| kc
```

## 7. Key flows

### 7.1 Browsing (cache-aside with HybridCache)

```mermaid
sequenceDiagram
    autonumber
    actor C as Customer
    participant GW as API Gateway
    participant CAT as Catalog
    participant L1 as In-memory (L1)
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
            RD-->>CAT: product DTO
        else Redis miss
            CAT->>DB: AsNoTracking projection
            CAT->>RD: set (TTL 10 min)
        end
    end
    CAT-->>C: 200 OK + ETag + Cache-Control
```

### 7.2 Checkout (orchestrated saga)

Coupons and shipping now live **inside Ordering**. The coupon is reserved **atomically in the same transaction** that creates the order, and the shipping cost is computed locally. The saga still coordinates **three services** (Ordering, Catalog/Inventory, Payment), which keeps the important lessons: commands, replies, compensation, timeouts and late replies.

```mermaid
sequenceDiagram
    autonumber
    actor C as Customer (Angular)
    participant GW as API Gateway
    participant ORD as Ordering
    participant CAT as Catalog (Inventory)
    participant MQ as RabbitMQ
    participant PAY as Payment
    C->>GW: POST /api/v1/orders (Idempotency-Key)
    GW->>ORD: forward with JWT
    ORD->>CAT: POST /internal/v1/pricing/quote
    CAT-->>ORD: authoritative prices, active flags, category ids
    Note over ORD: Local - evaluate coupon, compute shipping and totals
    Note over ORD: ONE transaction - insert Order (Pending), reserve coupon usage,<br/>CheckoutSaga state, outbox ReserveStock
    ORD-->>C: 202 Accepted (orderId, orderNumber, Pending)
    ORD-)MQ: ReserveStock
    MQ-)CAT: ReserveStock
    CAT-)MQ: StockReserved
    MQ-)ORD: StockReserved
    ORD-)MQ: ProcessPayment
    MQ-)PAY: ProcessPayment
    PAY-)MQ: PaymentSucceeded
    MQ-)ORD: PaymentSucceeded
    Note over ORD: Order Confirmed, coupon Confirmed, shipment created (local)
    ORD-)MQ: CommitStock, OrderConfirmed
    C->>GW: GET /api/v1/orders/{id} (poll) or SignalR push
```

Order status (customer-visible):

```mermaid
stateDiagram-v2
    [*] --> Pending: order placed
    Pending --> Confirmed: payment succeeded
    Pending --> Cancelled: out of stock, payment failed, timeout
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
    AwaitingStock --> AwaitingPayment: StockReserved
    AwaitingStock --> Failed: StockReservationFailed (release coupon locally)
    AwaitingPayment --> Completed: PaymentSucceeded
    AwaitingPayment --> Compensating: PaymentFailed
    AwaitingStock --> Compensating: CheckoutTimeout
    AwaitingPayment --> Compensating: CheckoutTimeout
    Compensating --> Failed: ReleaseStock sent, coupon released locally
    Completed --> [*]
    Failed --> [*]
```

A coupon that is exhausted or invalid is rejected **synchronously** with 422 at `POST /orders`. That is better for the customer and needs no saga step.

### 7.3 Fulfilment and after-sales

```mermaid
sequenceDiagram
    autonumber
    participant ORD as Ordering (Orders + Shipping)
    participant MQ as RabbitMQ
    participant CUS as Customer (Basket)
    participant NTF as Notification
    participant CAT as Catalog (Reviews)
    actor OM as Order Manager
    ORD-)MQ: OrderConfirmed
    MQ-)CUS: remove purchased lines from cart
    MQ-)NTF: email + in-app "Order confirmed"
    OM->>ORD: pack, then dispatch (carrier, tracking no.)
    Note over ORD: Shipping module updates the order locally
    ORD-)MQ: OrderShipped (carrier, tracking)
    MQ-)NTF: "Your order is on its way"
    Note over ORD: Mock carrier job marks Delivered
    ORD-)MQ: OrderDelivered
    MQ-)CAT: record review eligibility per product
    MQ-)NTF: "Delivered - leave a review"
```

## 8. Event-driven architecture

### 8.1 Technology

- **RabbitMQ 4.x**, single node, **quorum queues**, publisher confirms, memory high-watermark set to 256 MiB.
- **Wolverine** (MIT): RabbitMQ transport, **transactional outbox and inbox on PostgreSQL** with EF Core, retry and dead-letter policies, scheduled messages (timeouts), **saga** persistence, OpenTelemetry.
- Application code depends only on our ports (`IIntegrationEventPublisher`, `ICommandSender`). Wolverine appears only in Infrastructure.
- Validated by the **P3 spike** before rollout.

### 8.2 Message kinds

| Kind | Scope | Example |
|---|---|---|
| Domain event | In-process, inside one service (also between its modules) | `StockStatusChangedDomainEvent` |
| Integration event | Cross-service publish/subscribe | `ordering.order.confirmed.v1` |
| Command | Cross-service point to point | `catalog.reserve-stock.v1` |
| Reply event | Result of a command, correlated by `orderId` | `catalog.stock.reserved.v1` |

### 8.3 Topology

| Element | Convention |
|---|---|
| Event exchange | `{publisher}.events` (topic). Four exist: `catalog.events`, `customer.events`, `ordering.events`, `payment.events` |
| Routing key | `{publisher}.{aggregate}.{event}.v{n}` |
| Command exchange and queue | `{receiver}.commands` (direct + quorum queue). Two exist: `catalog.commands`, `payment.commands` |
| Subscriber queue | `{consumer}.{publisher}-events` |
| Dead-letter queue | `{queue}.dlq` via exchange `dlx` |
| Virtual hosts | `/dev` (Compose), `/k8s` (k3d) |

Queues in v0.2 (13): `customer.catalog-events`, `customer.ordering-events`, `ordering.catalog-events`, `ordering.payment-events`, `ordering.customer-events`, `catalog.commands`, `catalog.ordering-events`, `catalog.customer-events`, `payment.commands`, `notification.catalog-events`, `notification.customer-events`, `notification.ordering-events`, `notification.payment-events`.

```mermaid
flowchart LR
    ob["Ordering outbox relay"] -->|"ordering.order.confirmed.v1"| ex{{"ordering.events<br/>topic"}}
    ex -->|"ordering.order.confirmed.v1"| q1[["customer.ordering-events"]]
    ex -->|"ordering.order.*.v1"| q2[["notification.ordering-events"]]
    ex -->|"ordering.order.delivered.v1"| q3[["catalog.ordering-events"]]
    q2 -. "rejected after retries" .-> dlx{{"dlx"}} --> dlq[["notification.ordering-events.dlq"]]
```

### 8.4 Contracts and versioning

- All contracts are C# `record`s in **one shared project**, `ECommerce.Contracts`, with one folder per owning service (`Catalog/`, `Ordering/`, …). This is fewer projects to build than v0.1's per-service contract projects; ownership is kept by folder and by CODEOWNERS.
- JSON (System.Text.Json, camelCase). The Wolverine envelope carries message id, correlation id and `traceparent`.
- Stable **message identity aliases** (`ordering.order.confirmed.v1`), not CLR type names.
- Evolution: additive only; tolerant readers; breaking change → `.v2` published in parallel; **Verify snapshot tests** fail CI on accidental changes.
- PII minimised: IDs, not emails; the shipping address only where needed.

### 8.5 Delivery guarantees

| Layer | Mechanism |
|---|---|
| Producer | Transactional outbox (state change + envelope in one transaction, relayed with publisher confirms) |
| Broker | Durable quorum queues, persistent messages, manual ack |
| Consumer, technical | Durable inbox (message id recorded in the same transaction as the handler's changes) |
| Consumer, business | Natural idempotency through unique constraints (`stock_reservations.order_id`, `payments.order_id`, `notifications(source_message_id, channel, recipient_id)`, …) |

```mermaid
sequenceDiagram
    participant H as Use-case handler
    participant DB as Service DB
    participant R as Outbox relay
    participant MQ as RabbitMQ
    participant CH as Consumer handler
    participant CDB as Consumer DB
    H->>DB: BEGIN, change aggregate, insert envelope, COMMIT
    R->>DB: read pending envelopes
    R->>MQ: publish (confirm)
    R->>DB: delete envelope
    MQ->>CH: deliver (at least once)
    CH->>CDB: BEGIN, inbox check, apply change, insert inbox row, COMMIT
    CH-->>MQ: ack
```

### 8.6 Retries and dead-lettering

| Failure | Policy |
|---|---|
| Transient (DB timeout, deadlock, broker blip) | Immediate retries: 3× (100 ms, 500 ms, 2 s) |
| Still failing | Scheduled retries: +30 s, +2 min, +10 min |
| Exhausted | Dead-letter queue + `messages_dead_lettered` metric (visible in the Aspire Dashboard; alerted in the lab) |
| Non-transient (validation, deserialisation) | Straight to DLQ |
| Business rejection (insufficient stock) | Not an error: publish a failure reply and ack |

Replay after the fix follows `docs/runbooks/replay-dead-letters.md`; it is safe because consumers are idempotent.

### 8.7 Ordering and concurrency

No reliance on message order. Replicas carry a `version` and apply only newer ones. The saga ignores messages that are invalid for its current state. Aggregates use `xmin` optimistic concurrency.

### 8.8 Saga details

| Step | Command (to) | Success | Failure | Compensation |
|---|---|---|---|---|
| 0 (local, at placement) | Reserve coupon usage (Promotions module, same transaction) | n/a | 422 to the client | Release coupon locally |
| 1 | `ReserveStock` (Catalog) | `StockReserved` | `StockReservationFailed` | `ReleaseStock` |
| 2 | `ProcessPayment` (Payment) | `PaymentSucceeded` | `PaymentFailed` | `RefundPayment` (late success only) |
| 3 | On success: `CommitStock`, confirm coupon (local), create shipment (local), publish `OrderConfirmed` | n/a | n/a | n/a |

- **Timeout:** a durable `CheckoutTimeout` message is scheduled for +10 min. Inventory also expires reservations after 15 min on its own.
- **Late replies:** `PaymentSucceeded` after cancellation → `RefundPayment`; `StockReserved` after cancellation → `ReleaseStock`; duplicates are ignored (inbox + state).
- **Cancellation after confirmation** (before dispatch): Ordering cancels locally (order, shipment, coupon), then sends `ReleaseStock` (restock) and `RefundPayment` and publishes `OrderCancelled`.

### 8.9 Messaging observability

The trace context flows through message headers, so one trace shows HTTP → outbox → RabbitMQ → consumer → next command, viewable in the **Aspire Dashboard** (dev) or Grafana (lab). Metrics cover publish and consume rates, failures, dead-letters, outbox backlog and queue depth (RabbitMQ management UI in dev).

## 9. Data architecture (summary)

- PostgreSQL 18, **one database and one role per service** (5 + Keycloak), **one schema per module**.
- No cross-service FKs; references by ID; snapshots where history matters.
- Migrations per service (EF Core), applied at startup in dev, by a Job in k3d.
- Details: [DATABASE_DESIGN.md](DATABASE_DESIGN.md).

## 10. Caching (Redis, capped)

| What | Where | Pattern | TTL / invalidation |
|---|---|---|---|
| Product detail, category tree, brands | Catalog | HybridCache (L1 + Redis L2) | 10 min + explicit invalidation |
| Listing and search pages | Catalog | HybridCache | 60 s |
| Active promotions, shipping methods | Ordering | **In-memory only** (single replica, small data) | 5 min + invalidation |
| SignalR backplane | Notification | Redis, **only when scaled above 1 replica** (k3d HPA lab) | n/a |
| HTTP caching | Browser | `Cache-Control` + `ETag` on public catalog GETs | 60 s |

Redis runs with `maxmemory 64mb` and `allkeys-lru`. If Redis is down, services fall back to the database.

## 11. Search

PostgreSQL full-text search in the Catalog Products module: a weighted `tsvector` with GIN, `pg_trgm` for autocomplete and fuzzy matching, indexed filters. A search engine (OpenSearch or Meilisearch) is out of scope on this hardware; the upgrade path is in TECHNOLOGY_DECISIONS.md.

## 12. Image storage

- `IImageStorage` port with a **filesystem adapter**: images stored under the Catalog media volume (`/data/media/products/{productId}/{sha256}.webp`).
- Served by Catalog's static-file middleware at `/media/**` (routed by the gateway) with `Cache-Control: public, max-age=31536000, immutable` (content-addressed names).
- Upload validation: size ≤ 5 MB, allowlisted MIME type **and** magic bytes, re-encoding.
- **Later:** an S3 adapter (SeaweedFS, Garage) behind the same port, configuration-only switch.

## 13. Cross-cutting concerns

| Concern | Approach |
|---|---|
| Configuration | appsettings → environment file → environment variables; options validated on start |
| Logging | `ILogger` structured → OpenTelemetry (Aspire Dashboard / Loki) + console |
| Tracing and metrics | OpenTelemetry .NET SDK in `BuildingBlocks.Web` |
| Resilience (HTTP) | Standard resilience handler on the one internal call (timeout 2 s, total 6 s, retries 2, circuit breaker) |
| Resilience (messaging) | §8.6 |
| Health | `/health/live`, `/health/ready` |
| Time | UTC everywhere; `TimeProvider` injected |
| IDs | UUIDv7 (`Guid.CreateVersion7()`) |
| Errors | RFC 9457 Problem Details with `traceId` |
| **Runtime footprint** | **Workstation GC** (`DOTNET_gcServer=0`) + `DOTNET_GCConserveMemory` for all services; container memory limits; `ReadyToRun` disabled in dev builds for faster compiles |

## 14. Deployment views

### 14.1 Daily development (Docker Compose, hybrid mode)

```mermaid
flowchart LR
    subgraph laptop["Laptop - 15 GB RAM"]
        ide["IDE / dotnet watch<br/>1-2 services you are editing"]
        ng["ng serve :4200"]
        subgraph compose["Docker Compose - memory capped"]
            pg[("postgres 384M")]
            mq{{"rabbitmq 384M"}}
            rd[("redis 96M")]
            kc["keycloak 768M"]
            mp["mailpit 64M"]
            dash["aspire-dashboard 256M"]
            other["other services as<br/>containers 224M each (optional)"]
        end
    end
    ng --> ide
    ide --> pg & mq & rd & kc & mp
    ide -.-> dash
```

### 14.2 Kubernetes practice (k3d)

A single-node K3s cluster running inside Docker, with Traefik ingress, CloudNativePG, and our Helm charts. Started with `scripts/k8s-up.sh` **after stopping Compose**. See [DOCKER_KUBERNETES_DESIGN.md §5](DOCKER_KUBERNETES_DESIGN.md).

### 14.3 CI (GitHub-hosted runners)

Full-stack E2E (Compose) and an ephemeral **k3d cluster smoke deploy** run in GitHub Actions, so the laptop does not have to run the heaviest suites.

## 15. Scalability

Services are stateless and scale horizontally; this is demonstrated in k3d with HPA (Catalog and gateway 1 → 2 replicas). Real capacity is bounded by the laptop. **Scale-up path:** restore the v0.1 server design: split modules into services, add replicas, staging, Harbor, Argo CD and the full observability stack.

## 16. Technical challenges and trade-offs

| # | Challenge / trade-off | Decision and mitigation |
|---|---|---|
| 1 | **Laptop CPU (2C/4T)** makes builds and container start-up slow | ≈ 32 projects (not 78), solution filters, Testcontainers reuse, heavy suites in CI, Release container images built once and reused |
| 2 | **15 GB RAM** | 5 services, memory limits on every container, Workstation GC, one Angular app, Aspire Dashboard instead of the LGTM stack, Compose and k3d never together |
| 3 | **Bigger services from merging contexts** | Strict modules (schema + facade + namespace), enforced by architecture tests; split path documented |
| 4 | **Fewer cross-service hops = fewer distributed-systems lessons** | Kept on purpose: checkout saga across 3 services, event replicas (cart snapshots), choreographed reactions (cart cleanup, notifications, review eligibility), outbox and inbox everywhere |
| 5 | **Distributed checkout** | Saga with compensation, timeouts, late-reply handling, failure-path E2E tests |
| 6 | **One sync dependency at checkout** (Catalog pricing) | Timeouts + circuit breaker + clear 503; Catalog is the most-tested service |
| 7 | **Eventual consistency of cart snapshots** | Versioned events, price re-validation at checkout, rebuild runbook |
| 8 | **No production server** | k3d locally + ephemeral k3d in CI; v0.1 archived as the target |
| 9 | **Backups on the same physical disk** | `pg_dump` copies to an external drive |
| 10 | **SPA token security** | Short tokens, rotation, strict CSP; BFF later |
| 11 | **Dependency licensing churn** | License check for every dependency; watch-list |
| 12 | **Cancel vs dispatch race** | Both in Ordering now (Orders + Shipping modules), so it is solved by one local transaction with optimistic concurrency |

## 17. Risk register

| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| Laptop runs out of memory while developing | Medium | Medium | Memory limits, 8 GB swap, run only what you work on, `scripts/dev-down.sh` |
| Wolverine doesn't fit a needed pattern | Low | Medium | P3 spike; ports; fallbacks (MassTransit v8 / OpenTransit fork / Rebus) |
| CI minutes exhausted (private repo) | Medium | Medium | Public repo (D10) or path filters + nightly-only E2E |
| Modules leak into each other (big ball of mud) | Medium | High | Architecture tests per module; code review checklist |
| Scope creep | High | High | MVP milestone at P4; optional backlog separate |
| Disk fills (Docker) | Medium | Medium | Weekly `docker system prune`, image budget ≤ 15 GB |
