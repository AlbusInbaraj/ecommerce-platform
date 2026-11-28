# Development Roadmap

| | |
|---|---|
| **Status** | Draft v0.1, awaiting review |
| **Date** | 2026-11-10 |
| **Related** | [BUSINESS_REQUIREMENTS.md](BUSINESS_REQUIREMENTS.md) (requirement IDs and phases), all design documents |

---

## 1. Approach

1. **Walking skeleton first.** Phase 0 delivers a thin end-to-end slice (Angular → gateway → service → PostgreSQL, built by CI), so every later phase only adds features to a working system.
2. **Vertical slices.** Each phase delivers user-visible functionality across backend, frontend, tests and docs, not "all the backend first".
3. **Working store before platform depth.** The MVP purchasable store (M1) comes at the end of P4. Full containerisation, Kubernetes, GitOps and production observability follow (P7–P10). Just enough infrastructure is introduced early to support the features (PostgreSQL and Keycloak in Compose from P0–P1, RabbitMQ in P3).
4. **Security and observability from day one:** auth is in P1, and tracing is in the service template. They are not bolted on at the end.
5. **Spikes before commitments.** Risky technology decisions are validated by a time-boxed spike at the start of the phase that needs them.
6. **Every phase ends demo-able**, with its completion criteria met and its docs updated.

Effort sizes are **relative** (S ≈ 1 week, M ≈ 2 weeks, L ≈ 3–4 weeks, XL ≈ 5+ weeks of part-time work). Adjust after P0 when your real pace is known.

## 2. Phase overview

```mermaid
flowchart LR
    P0["P0<br/>Foundations<br/>walking skeleton"] --> P1["P1<br/>Identity &<br/>customer accounts"]
    P1 --> P2["P2<br/>Catalog &<br/>storefront browse"]
    P2 --> P3["P3<br/>Cart, wishlist &<br/>messaging foundation"]
    P3 --> P4["P4<br/>Checkout MVP<br/>M1"]
    P4 --> P5["P5<br/>Fulfilment &<br/>notifications"]
    P5 --> P6["P6<br/>Promotions, reviews,<br/>dashboard - M2"]
    P6 --> P7["P7<br/>Containerisation,<br/>caching, resilience - M3"]
    P7 --> P8["P8<br/>Kubernetes<br/>& Helm"]
    P8 --> P9["P9<br/>CI/CD & GitOps<br/>M4"]
    P9 --> P10["P10<br/>Production ops<br/>& hardening - M5"]
    P10 --> P11["P11<br/>Advanced backlog<br/>optional"]
```

| Phase | Theme | New services and components | Size | Milestone |
|---|---|---|---|---|
| P0 | Foundations and walking skeleton | Repo, BuildingBlocks, gateway, Catalog skeleton, Angular workspace, CI, Compose (PostgreSQL) | L | |
| P1 | Identity and customer accounts | Keycloak, Customer service, Angular auth | M | |
| P2 | Product catalog and storefront browsing | Catalog (full), SeaweedFS, admin catalog UI | L | |
| P3 | Cart, wishlist and messaging foundation | Basket, RabbitMQ, Wolverine outbox and inbox, Redis (introduced), dev observability | L | |
| P4 | Checkout MVP | Ordering, Inventory, Payment (mock), Shipping (methods and quotes) | XL | **M1: purchasable store** |
| P5 | Fulfilment and notifications | Shipping (shipments), Notification, cancellation and refunds | L | |
| P6 | Promotions, reviews and admin dashboard | Promotion, Review, dashboard, account deletion | L | **M2: feature complete** |
| P7 | Containerisation, caching and resilience | All images, full Compose stack, HybridCache, resilience, E2E in CI, load baseline | M | **M3: containerised** |
| P8 | Kubernetes and Helm | k3d → K3s server, generic charts, operators, ingress/TLS, secrets | L | |
| P9 | CI/CD and GitOps | Harbor, image pipelines, Argo CD, staging and production | M | **M4: deployed on server** |
| P10 | Production observability and operations | Full LGTM stack on K8s, alerts, SLOs, backups and drills, security hardening | L | **M5: production-ready** |
| P11 | Advanced backlog (optional) | SSR, BFF, guest cart, search engine, KEDA, multi-node, signing… | open | |

---

## 3. Phases in detail

### P0: Foundations and walking skeleton (L)

| | |
|---|---|
| **Features** | No business features. A "ping" slice: storefront shell → gateway → Catalog `GET /api/v1/categories` (empty list) → PostgreSQL |
| **Services involved** | API Gateway (YARP), Catalog (skeleton), Angular storefront and admin shells |
| **Work items** | Monorepo layout (PROJECT_OVERVIEW.md §7); `global.json`, `Directory.Build.props` (net10.0, nullable, analyzers, warnings as errors), Central Package Management, `.editorconfig`; **BuildingBlocks**: Domain primitives (Entity, AggregateRoot, ValueObject, Result/Error), Web service defaults (ProblemDetails, versioning, OpenAPI + Scalar, health checks, OpenTelemetry wiring, JSON options); **service template** applied to Catalog (4 layers + Contracts + tests); EF Core + snake_case + first migration; YARP gateway with one route; Angular workspace: two apps, shared libs, Material 3 theme, layout shell, runtime config loader, interceptors (correlation, error); Compose `compose.yaml` with PostgreSQL + init script; GitHub Actions: reusable .NET and Angular workflows (build, test, lint, no images yet); ADR folder with ADR-0001..0005 (copied from TECHNOLOGY_DECISIONS.md); README quick start |
| **Concepts to learn** | Clean Architecture and the dependency rule; Minimal APIs and endpoint groups; EF Core migrations; Central Package Management; Angular standalone, signals, zoneless; YARP basics; GitHub Actions reusable workflows; Testcontainers |
| **Depends on** | Approval of this design package |
| **Deliverables** | Working skeleton, green CI, service template documented in `backend/services/README.md` |
| **Testing** | Architecture tests (layer rules); one unit test; one integration test (WebApplicationFactory + Testcontainers PostgreSQL); one Vitest test; CI runs all |
| **Completion criteria** | Fresh clone → `scripts/bootstrap.sh` → storefront shows data from the API in < 30 min · CI green in < 10 min · Architecture tests fail when a rule is deliberately broken · Trace of the ping request visible in console exporter output |

### P1: Identity and customer accounts (M)

| | |
|---|---|
| **Features** | FR-IAM-01..04, FR-CUS-01, FR-CUS-02: register, verify email, login/logout, password reset, staff MFA, profile, address book; admin app login with role-based menu |
| **Services involved** | Keycloak (Compose, realm as code), Customer service (new), gateway (JWT validation, admin prefix policy), storefront + admin |
| **Work items** | **Spike S1** (2 days): `angular-auth-oidc-client` + Keycloak + refresh-token rotation + silent restore after reload. Realm JSON (clients, roles, audience mapper, password policy, OTP for staff, test users); `AddServiceAuthentication()` + role claims transformation + policies in BuildingBlocks; `ICurrentUser`; fake JWT issuer for tests; Customer service (JIT provisioning, addresses CRUD, ownership-filtered queries); Angular auth core (`AuthFacade`, guards), account pages (profile, address book), admin shell with role-filtered navigation; Mailpit in Compose (Keycloak emails) |
| **Concepts to learn** | OAuth 2.0 / OIDC, Authorization Code + PKCE, JWT validation, refresh-token rotation, RBAC policies, resource ownership checks, Keycloak realm administration |
| **Depends on** | P0 |
| **Deliverables** | Users can register and sign in; profile and addresses work; staff sign in to admin with MFA |
| **Testing** | Integration tests for every Customer endpoint: 401 (no token), 403 (wrong role), 404 (user A → user B's address), success; unit tests for address rules (single default); Playwright: register → verify email (via Mailpit API) → login → add address |
| **Completion criteria** | No endpoint without explicit auth metadata (test enforced) · Keycloak realm fully reproducible from Git · Staff cannot sign in without OTP |

### P2: Product catalog and storefront browsing (L)

| | |
|---|---|
| **Features** | FR-CAT-01..08, FR-SRCH-01..05, FR-ADM-04: products with variants, images, categories, brands, lifecycle; search, filters, sort, autocomplete; storefront category, search and product pages; admin catalog management |
| **Services involved** | Catalog (full), SeaweedFS (Compose), gateway routes, storefront, admin |
| **Work items** | **Spike S2** (1 day): SeaweedFS S3 with `AWSSDK.S3` (path-style, public-read bucket via proxy). **Spike S3** (1 day): PostgreSQL FTS + trigram relevance on 200 seed products. Domain model (Product aggregate with variants, invariants), admin endpoints with `If-Match`, image upload with validation, search query (tsvector + filters + sort) with indexes from DATABASE_DESIGN.md §5.1, public endpoints with ETag and Cache-Control, seed data script; storefront: layout, category page with URL-driven filters, search with autocomplete, product detail with variant selector; admin: product list (server paging), product editor (variants, images drag-and-drop), category tree, brands |
| **Concepts to learn** | DDD aggregates and invariants; CQRS-lite read models; PostgreSQL full-text search, GIN and trigram indexes, `EXPLAIN ANALYZE`; optimistic concurrency with ETags; S3 API; Angular resources, URL state, Material tables and forms |
| **Depends on** | P1 (admin endpoints are protected from the start) |
| **Deliverables** | Browsable, searchable storefront; catalog managers maintain the catalog in the admin app |
| **Testing** | Domain unit tests (publish rules, price invariants); integration tests for search (filter combinations, sort, paging) against seeded PostgreSQL; concurrency test (two updates, one 412); upload validation tests (wrong magic bytes rejected); Playwright: search → filter → open product → switch variant |
| **Completion criteria** | Search p95 < 300 ms on seed data (without Redis yet) · `EXPLAIN` shows index usage for each list query · Lighthouse performance ≥ 85 on product page (dev build excluded) |

### P3: Cart, wishlist and messaging foundation (L)

| | |
|---|---|
| **Features** | FR-CART-01..04, FR-WISH-01..02: cart and wishlist with live price and availability flags |
| **Services involved** | Basket (new), Catalog (starts publishing events), RabbitMQ + Redis + otel-lgtm (Compose) |
| **Work items** | **Spike S4** (3–4 days, critical): Wolverine with RabbitMQ: transactional outbox with EF Core on PostgreSQL, durable inbox, retry and DLQ configuration, explicit topology (SYSTEM_ARCHITECTURE.md §8.3), message identity aliases, OpenTelemetry propagation, test harness; the spike also decides schema management for Wolverine tables. Then: messaging setup in BuildingBlocks.Infrastructure (ports `IIntegrationEventPublisher`); Catalog publishes `product.*` events through the outbox; Basket consumes them into `product_snapshots` with version guards; cart and wishlist endpoints; Angular `CartStore` (optimistic updates), mini-cart, cart page, wishlist page; the first `docs/events/*.md` pages; replica rebuild endpoint and runbook |
| **Concepts to learn** | Event-driven architecture; RabbitMQ exchanges, queues, bindings, quorum queues, DLX; transactional outbox and inbox; idempotent consumers; eventual consistency and version guards; distributed tracing across messages; SignalStore |
| **Depends on** | P2 (products to put in the cart) |
| **Deliverables** | Working cart and wishlist; first cross-service event flow visible as one trace in local Grafana |
| **Testing** | Integration test: Catalog price change → Basket snapshot updated (Testcontainers RabbitMQ + PostgreSQL); idempotency test (deliver the same message twice → one effect); out-of-order test (older version ignored); poison-message test (lands in DLQ); contract snapshot tests (Verify) for all Catalog events; Playwright: add to cart, change quantity, wishlist → move to cart |
| **Completion criteria** | Killing RabbitMQ during a price change loses no event (outbox drains after restart) · Duplicate deliveries produce no duplicate effects · The trace for "admin changes price" shows Catalog → RabbitMQ → Basket |

### P4: Checkout MVP (XL), **Milestone M1: purchasable store**

| | |
|---|---|
| **Features** | FR-ORD-01..05, 07..09 (without coupons), FR-PAY-01, 02, 05, 06, FR-INV-01..04, 06, FR-SHP-01: checkout with address, shipping method, mock payment; idempotent placement; live status; order history; admin orders; stock reservation; admin inventory |
| **Services involved** | Ordering (new, saga orchestrator), Inventory (new), Payment (new, mock provider), Shipping (new: methods and quotes only), Catalog (pricing quote internal endpoint), Keycloak (service clients) |
| **Work items** | Service-to-service auth (client credentials + token caching); resilient HTTP clients (standard resilience handler); Catalog `/internal/v1/pricing/quote`; Shipping methods + quote; Inventory: stock items from Catalog events, conditional reservation SQL, commit/release, expiry sweeper, admin receipts and adjustments with ledger; Payment: `IPaymentProvider` + `MockPaymentProvider`, `ProcessPayment` handler, idempotent provider calls; Ordering: Order aggregate + state machine, checkout preview, `POST /orders` with Idempotency-Key, **CheckoutSaga** (stock → payment, timeouts, compensation, late replies), status history, order queries, admin list with keyset paging; Basket clears purchased lines on `OrderConfirmed`; storefront checkout wizard, order confirmation with polling, order history and detail; admin orders list and detail (incl. saga state), inventory screens |
| **Concepts to learn** | Saga orchestration, compensation, timeouts, late replies; reservation pattern; conditional updates vs locks; idempotency keys (HTTP); client credentials; resilience (timeouts, retries, circuit breakers); async HTTP API pattern (202 + status) |
| **Depends on** | P3 (messaging), P1 (auth), P2 (catalog) |
| **Deliverables** | **A customer can buy a product end to end with mock payment.** Failure paths behave correctly |
| **Testing** | Unit: Order state machine transitions, totals calculation, saga transitions (every state × every message). Integration: reservation concurrency test (50 parallel reservations for 10 units → exactly 10 succeed), idempotent `POST /orders` (same key twice → one order), saga happy path and each failure path with real RabbitMQ, late `PaymentSucceeded` after timeout → refund command. Playwright: journeys J1, J2, J3 (BUSINESS_REQUIREMENTS.md §5) |
| **Completion criteria** | J1–J3 pass in E2E · No overselling under concurrent load test (k6 smoke: 20 VUs on 1 SKU) · Stuck sagas impossible to miss (visible in admin and logged) · Order placed → Confirmed p95 < 5 s locally |

### P5: Fulfilment and notifications (L)

| | |
|---|---|
| **Features** | FR-SHP-02..05, FR-NOT-01..06, FR-ORD-06, FR-PAY-03, FR-INV-05: shipments and admin fulfilment workflow, mock carrier, tracking; emails and in-app notifications with real-time push; customer cancellation with refund; low-stock alerts |
| **Services involved** | Shipping (shipments), Notification (new: Fluid templates, MailKit SMTP, SignalR hub + Redis backplane), Ordering (status updates, cancellation flow), Payment (refunds, simulated webhook), Inventory (restock, low-stock events), Customer (`CustomerRegistered` → welcome email) |
| **Work items** | Shipment aggregate and admin endpoints; mock carrier background job; `OrderShipped` and `OrderDelivered`; Notification consumers per event with idempotent creation, recipient replica, preferences, delivery log and resend; SignalR hub with JWT auth and per-user groups; gateway WebSocket route; cancellation flow (release/restock, refund, cancel shipment, notify); HMAC-signed mock webhook endpoint in Payment; Angular: notification bell and centre, live order status via SignalR (polling fallback), tracking timeline, cancel order, preferences; admin: shipment work queue, pack and dispatch dialogs, notification log |
| **Concepts to learn** | Choreography vs orchestration; email templating; SignalR scale-out with a backplane; webhook security (HMAC, replay protection); background services (`BackgroundService`, scheduled messages) |
| **Depends on** | P4 |
| **Deliverables** | The full order lifecycle from placement to delivery with notifications |
| **Testing** | Integration: `OrderConfirmed` → shipment created exactly once; duplicate event → one email; cancellation → refund + restock + shipment cancelled; webhook signature rejection. Playwright: J4 and J6, email content assertions via the Mailpit API |
| **Completion criteria** | Every customer-facing state change produces exactly one email and one in-app notification · Live status update arrives in < 2 s · Cancellation race (dispatch vs cancel) handled as documented |

### P6: Promotions, reviews and admin dashboard (L), **Milestone M2: feature complete**

| | |
|---|---|
| **Features** | FR-PRM-01..05, FR-REV-01..05, FR-ADM-01..03, 05, FR-CUS-03..04, FR-PAY-04, FR-SRCH-06: coupons in checkout, reviews and moderation with ratings in Catalog, KPI dashboard, audit trail, account deletion, partial refunds, facet counts |
| **Services involved** | Promotion (new), Review (new), Ordering (saga extended with the coupon step; stats endpoint), Catalog (rating replica, facets), Customer (deletion), all services (`CustomerDeleted` handling) |
| **Work items** | Promotion: promotions, coupons, evaluation endpoint, atomic reserve/confirm/release commands. **Extend the saga** with the `AwaitingCoupon` step (a lesson in evolving a running workflow: version the saga state, handle in-flight sagas); checkout UI coupon field. Review: eligibility from `OrderDelivered`, review CRUD, moderation, rating summary → Catalog. Admin: dashboard (KPIs, chart, work queues), promotion management, moderation queue, customer lookup, audit log views. Account deletion workflow across services |
| **Concepts to learn** | Evolving sagas and contracts safely; atomic counters under concurrency; aggregation queries (BRIN, date bucketing); GDPR-style data erasure across microservices; composing dashboards client-side |
| **Depends on** | P5 |
| **Deliverables** | All Must and Should requirements implemented |
| **Testing** | Concurrency test: coupon with `usage_limit` 5 under 30 parallel checkouts → exactly 5 redemptions; saga tests including coupon failure compensation; review eligibility tests; deletion test verifies PII removed in every service DB. Playwright: J5, J7, review flow |
| **Completion criteria** | All journeys J1–J7 green · Requirements traceability: every M/S requirement mapped to at least one test · Docs updated (event catalog complete) |

### P7: Containerisation, caching and resilience (M), **Milestone M3: containerised**

| | |
|---|---|
| **Features** | No new business features. Production-grade non-functional behaviour |
| **Services involved** | All |
| **Work items** | Finalise Dockerfiles for all 11 .NET deployables + 2 Angular apps (chiseled, non-root, migration images); `compose.apps.yaml` full stack; image builds in CI (no push yet); **Redis HybridCache** in Catalog and Promotion with invalidation; HTTP caching headers verified; gateway rate limiting; resilience policies reviewed; OpenAPI → `openapi-typescript` types in the frontend; oasdiff in CI; Playwright E2E running against the Compose stack in CI (`e2e.yml`); k6 load baseline (browse + checkout); image re-encoding to WebP; Lighthouse CI on the storefront |
| **Concepts to learn** | Multi-stage builds, layer caching, image hardening; cache-aside, stampede protection, invalidation; rate limiting algorithms; load testing and reading results; contract testing for APIs |
| **Depends on** | P6 (or at least P4, if you want containerisation earlier: P7 can be pulled forward) |
| **Deliverables** | `docker compose -f compose.yaml -f compose.apps.yaml up` runs the whole store; E2E in CI; performance baseline report |
| **Testing** | E2E suite in CI on Compose; k6: 50 rps browse for 10 min (p95 targets of NFR-PERF-01/02), checkout 30 orders/min; cache-down test (stop Redis → site still works, slower) |
| **Completion criteria** | All images < size targets, Trivy clean (no fixable High or Critical) · NFR-PERF-01..03 met on the dev machine · E2E green in CI |

### P8: Kubernetes and Helm (L)

| | |
|---|---|
| **Features** | None. The platform |
| **Services involved** | All deployables; CNPG, RabbitMQ Cluster Operator, Keycloak Operator, SeaweedFS, Redis, cert-manager, Traefik |
| **Work items** | **Local first (k3d):** generic `dotnet-service` and `web-app` charts with values schema; per-service values; probes, resources, HPA, PDB, NetworkPolicies, security contexts; migration Job hook; operators and CRs for PostgreSQL, RabbitMQ (vhosts and users as CRDs), Keycloak (realm import); SOPS + age secrets. **Then the server:** Ubuntu hardening (`server-bootstrap.md`), WireGuard, K3s install with secrets encryption, DNS records, cert-manager + Let's Encrypt, Traefik middlewares (headers, allowlists), deploy with `helm upgrade --install` (manual in this phase). **Spike S5** (1 day): CNPG backup to S3 and restore |
| **Concepts to learn** | Kubernetes objects (Deployment, Service, Ingress, ConfigMap, Secret, Job, HPA, PDB, NetworkPolicy); probes semantics; Helm templating and values layering; operators and CRDs; cert-manager; Pod Security Standards; Linux server hardening |
| **Depends on** | P7 |
| **Deliverables** | Store running on the server under `https://shop.example.com`, deployed by Helm |
| **Testing** | `helm lint` + kubeconform in CI; smoke test suite against the cluster; chaos-lite: delete a pod mid-checkout → order still completes; rolling update under k6 load → zero 5xx |
| **Completion criteria** | Zero-downtime rolling update demonstrated · NetworkPolicies default-deny verified (a pod cannot reach another service's DB) · Valid TLS on all hosts · Restore from backup demonstrated once |

### P9: CI/CD and GitOps (M), **Milestone M4: deployed on server**

| | |
|---|---|
| **Features** | None. Automated delivery |
| **Services involved** | Harbor, Argo CD, GitHub Actions |
| **Work items** | Harbor install (projects, robot accounts, proxy caches, immutability, retention, scan on push); CI pushes images and bumps staging values; Argo CD install, app-of-apps, ApplicationSets, sync waves, SOPS plugin; staging namespace and environment (separate PG cluster, vhost, realm); `promote.yml` promotion PRs; post-deploy smoke tests and E2E against staging; Argo CD notifications |
| **Concepts to learn** | GitOps principles; Argo CD (Applications, ApplicationSets, sync waves, hooks, health); container registry operations; environment promotion; release management |
| **Depends on** | P8 |
| **Deliverables** | Merge to `main` → staging updated automatically in < 15 min; production updated by merging a promotion PR |
| **Testing** | Pipeline tests: a broken migration fails the sync and leaves the old version serving; rollback by `git revert` works; E2E against staging after every deploy |
| **Completion criteria** | No manual `kubectl apply` or `helm upgrade` needed for routine changes · Full redeploy of the cluster from Git + backups documented and rehearsed |

### P10: Production observability and operations (L), **Milestone M5: production-ready**

| | |
|---|---|
| **Features** | None. Operability, reliability, security assurance |
| **Services involved** | Observability stack, all services |
| **Work items** | kube-prometheus-stack, Loki, Tempo, OTel Collector (DaemonSet: OTLP + filelog + k8sattributes + redaction + tail sampling), Grafana with provisioned dashboards (§8 of DEVOPS_AND_MONITORING.md); all alert rules with runbooks; Alertmanager routing (email + ntfy); external Uptime Kuma; SLOs with Sloth/Pyrra; backup off-host copy + quarterly restore drill procedure; Trivy policy in Harbor; ZAP baseline nightly against staging; OWASP ASVS L2 checklist walkthrough; Keycloak SSO for Grafana and Argo CD (optional); split DB roles into migrator and app (optional); load test on the server and capacity notes |
| **Concepts to learn** | RED/USE methods, SLOs and error budgets, burn-rate alerting, log/trace/metric correlation, tail sampling, incident response, DR planning, DAST |
| **Depends on** | P9 |
| **Deliverables** | A store you could responsibly run for real customers (except the mock payment) |
| **Testing** | Fire-drill: trigger each critical alert deliberately and follow its runbook; restore drill with recorded RTO and RPO; ZAP report with no High findings; load test at target capacity (NFR-SCAL-01) |
| **Completion criteria** | Every critical alert has a tested runbook · RPO ≤ 15 min and RTO ≤ 4 h demonstrated · Dashboards answer "is it up, is it fast, is it selling, what broke" within 1 minute |

### P11: Advanced backlog (optional, pick by interest)

| Item | Value | Notes |
|---|---|---|
| Angular **SSR** + hydration for the storefront | SEO, first paint | FRONTEND_ARCHITECTURE.md §15 |
| **BFF** authentication in the gateway | Tokens out of the browser | SECURITY_DESIGN.md §12 |
| Guest cart + merge on login (FR-CART-05) | Conversion | Anonymous cart ID cookie |
| Wishlist price-drop and back-in-stock alerts (FR-WISH-03) | Engagement | New Basket events |
| Search engine (OpenSearch or Meilisearch) | Relevance, facets at scale | New Search service fed by Catalog events |
| Authorize-then-capture-on-dispatch payment flow | Realism | Extends Payment + saga |
| Real payment provider sandbox adapter | Realism | New adapter behind `IPaymentProvider` |
| **KEDA** queue-based autoscaling | Efficient consumers | RabbitMQ scaler |
| Multi-node K3s + CNPG replicas + Longhorn | True HA | DOCKER_KUBERNETES_DESIGN.md §17 |
| Linkerd mTLS | Zero-trust networking | Multi-node prerequisite |
| cosign image signing + admission verification | Supply-chain security | Harbor + Kyverno/Policy Controller |
| Consumer-driven contract tests (Pact) | Safer API evolution | Complements oasdiff |
| Chaos experiments (Chaos Mesh) | Resilience confidence | |
| OpenBao + External Secrets Operator | Dynamic secrets | |
| Gateway API instead of Ingress | Future-proof routing | Traefik supports it |
| Social login, returns/RMA, automatic promotions, helpful votes | Features | |

---

## 4. Risk-driven spikes

| ID | Spike | Phase | Time-box | Question answered | Fallback if "no" |
|---|---|---|---|---|---|
| S1 | Keycloak + `angular-auth-oidc-client` with refresh rotation | P1 | 2 days | Does login survive reloads and token expiry smoothly, with sessionStorage and rotation? | keycloak-angular library, or BFF earlier |
| S2 | SeaweedFS S3 + public-read serving via Traefik | P2 | 1 day | Uploads, deletes, public URLs and cache headers work with the AWS SDK? | Garage, or a filesystem-backed store behind the same port |
| S3 | PostgreSQL FTS relevance | P2 | 1 day | Are search results acceptable on realistic data? | Tune weights and dictionary; plan the search engine earlier |
| **S4** | **Wolverine: outbox, inbox, RabbitMQ topology, DLQ, saga, OpenTelemetry** | P3 | 4 days | Does it support every pattern in SYSTEM_ARCHITECTURE.md §8 with an understandable configuration? | MassTransit v8 (EOL) / OpenTransit fork / Rebus; the ports limit the change to Infrastructure |
| S5 | CNPG backup to S3 + PITR restore | P8 | 1 day | Can we meet RPO 15 min and restore reliably? | `pg_dump`-only strategy with a higher RPO |

Each spike ends with a short ADR (accepted or rejected, with evidence).

## 5. Testing strategy

### 5.1 Test pyramid

```mermaid
flowchart TB
    e2e["E2E - Playwright<br/>critical journeys J1-J7, few, slow"]
    contract["Contract - Verify snapshots of events,<br/>oasdiff on OpenAPI"]
    integ["Integration - per service, real PostgreSQL / RabbitMQ / Redis<br/>via Testcontainers + WebApplicationFactory"]
    unit["Unit - domain + application logic, many, fast"]
    e2e --- contract --- integ --- unit
```

| Level | Scope | Tools | Runs | Target |
|---|---|---|---|---|
| **Unit** | Aggregates, value objects, domain services, handlers (with fakes), saga transitions, Angular stores, pipes, utils | xUnit v3, Shouldly, NSubstitute, Bogus; Vitest | Every PR | ≥ 80% line coverage on Domain + Application |
| **Integration** | One service with its real dependencies: endpoints end to end (auth, validation, DB), message handlers (publish → consume), migrations apply cleanly | WebApplicationFactory, Testcontainers (PostgreSQL, RabbitMQ, Redis), Respawn (DB reset), fake JWT issuer, Wolverine test helpers | Every PR | Every endpoint: success + 400 + 401 + 403 + owner-404; every consumer: happy path + duplicate + out-of-order where relevant |
| **Architecture** | Layer and boundary rules | NetArchTest | Every PR | All rules |
| **Contract** | Message schemas (snapshot), OpenAPI breaking changes | Verify, oasdiff | Every PR | No unapproved breaking change |
| **Component (UI)** | Angular components and pages with mocked services | Vitest + Angular Testing Library | Every PR | Key components |
| **End-to-end** | User journeys through the real UI, gateway, services, Keycloak | Playwright (+ axe for a11y), Mailpit API for emails | Nightly + label + after staging deploy | J1–J7 green |
| **Performance** | Throughput and latency targets | k6 | P7 baseline, before milestones | NFR-PERF targets |
| **Resilience** | Pod kill, broker restart, Redis down, slow dependency | Scripts + k6; Chaos Mesh (P11) | Before M4, M5 | No lost orders; graceful degradation |
| **Security** | AuthZ tests, SAST, dependency, image, secret scans, DAST | See SECURITY_DESIGN.md §15 | PR / weekly / nightly | No High findings |

### 5.2 Rules

- **No mocks for the database in integration tests:** a real PostgreSQL in a container, with real migrations.
- **Deterministic time:** `TimeProvider` injected; `FakeTimeProvider` in tests (saga timeouts, reservation expiry).
- **Test data builders** per aggregate (Bogus-based) in `BuildingBlocks.Testing` and per service.
- **Flaky tests are bugs:** quarantined with an issue within 24 h, never ignored silently.
- **Each bug fix adds a regression test** at the lowest level that reproduces it.

## 6. Definition of Done (every feature)

- [ ] Code follows the service template and passes analyzers with no warnings
- [ ] Unit + integration tests written and green; E2E updated if a journey changed
- [ ] Endpoints have explicit authorization, validation, OpenAPI metadata; ownership tested
- [ ] Migrations reviewed (SQL artifact), backward-compatible (expand/contract)
- [ ] Events and commands documented in `docs/events/`; contract snapshots updated intentionally
- [ ] Logs, traces and metrics present for the new flow; no PII in logs
- [ ] Frontend: responsive, keyboard-accessible, loading and error states handled
- [ ] Docs updated (README, design docs if behaviour changed, ADR if a decision was made)
- [ ] CI green; feature demo-able locally

## 7. Milestones

| Milestone | After | Definition | Demo |
|---|---|---|---|
| **M1: Purchasable store** | P4 | Browse → cart → checkout → mock pay → confirmed order, with correct failure handling | Run J1–J3 live |
| **M2: Feature complete** | P6 | All Must and Should requirements; admin back office complete | Run J1–J7 |
| **M3: Containerised** | P7 | Entire system in Compose, E2E and load baseline in CI | `docker compose up` on a clean machine |
| **M4: Deployed** | P9 | Running on the server via GitOps with staging and production | Merge a change → watch it reach staging → promote |
| **M5: Production-ready** | P10 | Observability, alerting, backups with tested restore, security review done | Fire drill + restore drill |
