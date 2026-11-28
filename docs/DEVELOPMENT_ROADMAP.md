# Development Roadmap

| | |
|---|---|
| **Status** | Draft v0.2 (laptop-scale edition), awaiting review |
| **Date** | 2026-11-17 |
| **Related** | [BUSINESS_REQUIREMENTS.md](BUSINESS_REQUIREMENTS.md) (requirement IDs and phases), all design documents |

---

## 1. Approach

1. **Walking skeleton first**: Angular → gateway → service → PostgreSQL, built by CI, in P0.
2. **Vertical slices**: every phase delivers backend + frontend + tests + docs.
3. **Working store first** (M1 after P4), then containers, Kubernetes (k3d), CI/CD and observability.
4. **Security and observability from day one**: auth in P1; OpenTelemetry → Aspire Dashboard in the service template.
5. **Spikes before commitments** for risky technology.
6. **Respect the laptop**: run only what the phase needs; heavy suites run in CI; every phase checks the memory budget (`scripts/mem-report.sh`).

Effort sizes are **relative** (S ≈ 1 week, M ≈ 2 weeks, L ≈ 3–4 weeks of part-time work), already adjusted for the slower machine. Recalibrate after P0.

## 2. Phase overview

```mermaid
flowchart LR
    P0["P0<br/>Foundations"] --> P1["P1<br/>Identity &<br/>accounts"]
    P1 --> P2["P2<br/>Catalog &<br/>browse"]
    P2 --> P3["P3<br/>Cart, wishlist,<br/>messaging"]
    P3 --> P4["P4<br/>Checkout MVP<br/>M1"]
    P4 --> P5["P5<br/>Fulfilment &<br/>notifications"]
    P5 --> P6["P6<br/>Promotions, reviews,<br/>dashboard - M2"]
    P6 --> P7["P7<br/>Containers, caching,<br/>resilience - M3"]
    P7 --> P8["P8<br/>Kubernetes on k3d<br/>& Helm"]
    P8 --> P9["P9<br/>CI/CD - M4"]
    P9 --> P10["P10<br/>Observability lab<br/>& ops - M5"]
    P10 --> P11["P11<br/>Backlog &<br/>scale-up"]
```

| Phase | Theme | Services / modules introduced | Peak local RAM (platform) | Size | Milestone |
|---|---|---|---|---|---|
| P0 | Foundations | Repo, BuildingBlocks, gateway, Catalog skeleton, Angular app, Compose (PostgreSQL, Aspire Dashboard), CI | ~1.5 GB | L | |
| P1 | Identity and accounts | Keycloak, Mailpit, **Customer › Profiles** | ~2.5 GB | M | |
| P2 | Catalog and browsing | **Catalog › Products**, media volume, admin catalog UI | ~2.8 GB | L | |
| P3 | Cart, wishlist, messaging | RabbitMQ, Redis, Wolverine, **Customer › Basket** | ~3.5 GB | M | |
| P4 | Checkout MVP | **Ordering › Orders + Shipping (methods)**, **Catalog › Inventory**, **Payment** | ~4 GB | L | **M1: purchasable store** |
| P5 | Fulfilment and notifications | **Ordering › Shipping (shipments)**, **Notification** | ~4.3 GB | M | |
| P6 | Promotions, reviews, dashboard | **Ordering › Promotions**, **Catalog › Reviews** | ~4.3 GB | M | **M2: feature complete** |
| P7 | Containers, caching, resilience | All images, full Compose, HybridCache, E2E + ZAP in CI | ~3.3 GB (container mode) | M | **M3: containerised** |
| P8 | Kubernetes on k3d | k3d, Helm charts, CNPG, Traefik + mkcert, NetworkPolicies, HPA | ~4.3 GB (Compose stopped) | M | |
| P9 | CI/CD | GHCR, k3d smoke deploy in CI, deploy script, optional Argo CD lab | ~4.8 GB with Argo CD | S–M | **M4: automated delivery** |
| P10 | Observability lab and operations | Prometheus, Grafana, Loki, Collector, alerts, backups, security scans | ~5.5 GB (lab on) | M | **M5: operations-ready** |
| P11 | Backlog and scale-up | Optional items; v0.1 scale-up when a server exists | n/a | open | |

---

## 3. Phases in detail

### P0: Foundations and walking skeleton (L)

| | |
|---|---|
| **Features** | None. A "ping" slice: Angular shell → gateway → Catalog `GET /api/v1/categories` (empty) → PostgreSQL |
| **Work items** | **Machine prep** (DOCKER_KUBERNETES_DESIGN.md §2): docker group, inotify, swap, move the repo to ext4, `git init`, GitHub repo (public recommended). Repo layout; `global.json`, `Directory.Build.props`, Central Package Management, `.editorconfig`, local tool manifest (`dotnet-ef` 10.x); **BuildingBlocks** (Core, Infrastructure, Web, Testing); service template applied to Catalog (4 projects + one test project) and a solution filter; YARP gateway; Angular app (core, shared, storefront shell, empty `/admin` shell, Material 3 theme, runtime config, interceptors, `proxy.conf.json`); Compose `compose.yaml` with PostgreSQL + Aspire Dashboard (memory limits, localhost ports); CI: reusable .NET workflow + web workflow (build, test, lint); first ADRs |
| **Concepts** | Clean Architecture, Minimal APIs, EF Core migrations, CPM, Angular standalone and signals, YARP, GitHub Actions, Testcontainers |
| **Depends on** | Approval of this design |
| **Deliverables** | Skeleton running locally; green CI; `backend/services/README.md` describing the template |
| **Testing** | Architecture tests; one unit test; one Testcontainers integration test (reuse enabled); one Vitest test |
| **Done when** | Fresh clone → `scripts/bootstrap.sh` → browser shows API data in ≤ 30 min · CI ≤ 10 min · Trace of the ping visible in the Aspire Dashboard · `scripts/mem-report.sh` ≤ 2 GB (measured 1.9 GB; `ng serve` alone ~1 GB, see ADR-0005) |

### P1: Identity and customer accounts (M)

| | |
|---|---|
| **Features** | FR-IAM-01..04, FR-CUS-01..02: register, verify email (Mailpit), login and logout, password reset, staff MFA, profile, address book; `/admin` reachable only by staff |
| **Work items** | **Spike S1** (2 days): `angular-auth-oidc-client` + Keycloak + refresh rotation. Keycloak in Compose (768 MB cap, `KC_CACHE=local`), realm JSON (clients `web`, `api-docs`, `svc-*`; roles; audience; OTP flow; test users); auth in BuildingBlocks (JWT, role mapping, policies, `ICurrentUser`, fake JWT issuer for tests); **Customer service** with Profiles module (JIT provisioning, addresses); Angular `AuthFacade`, guards, account pages, admin shell with role-filtered menu |
| **Concepts** | OAuth 2.0 / OIDC, PKCE, JWT validation, refresh rotation, RBAC, ownership checks, Keycloak administration |
| **Depends on** | P0 |
| **Testing** | 401 / 403 / owner-404 / success integration tests per endpoint; Playwright smoke: register → verify via the Mailpit API → login → add address |
| **Done when** | No endpoint without explicit auth metadata (test enforced) · Realm reproducible from Git · Staff cannot sign in without OTP |

### P2: Product catalog and storefront browsing (L)

| | |
|---|---|
| **Features** | FR-CAT-01..08, FR-SRCH-01..05, FR-ADM-04 |
| **Work items** | **Spike S2** (1 day): PostgreSQL FTS + trigram relevance on 200 seed products. **Catalog › Products** module: aggregates, admin endpoints with `If-Match`, image upload to the **media volume** (filesystem `IImageStorage`, magic-byte validation), `/media` static serving, search with indexes, ETag and Cache-Control; seed script; Angular storefront (category page, search + autocomplete, product detail); admin (product list, editor with variants and images, categories, brands) |
| **Concepts** | Aggregates and invariants, CQRS-lite reads, FTS and GIN/trigram indexes, `EXPLAIN ANALYZE`, ETags, Angular resources, Material tables and forms |
| **Depends on** | P1 |
| **Testing** | Domain unit tests; search integration tests; concurrency 412 test; upload validation tests; Playwright: search → filter → product → variant |
| **Done when** | Search p95 ≤ 500 ms on seed data · `EXPLAIN` shows index use · Lighthouse ≥ 80 on product page (production build) |

### P3: Cart, wishlist and messaging foundation (M)

| | |
|---|---|
| **Features** | FR-CART-01..04, FR-WISH-01..02 |
| **Work items** | **Spike S3** (3–4 days, critical): Wolverine + RabbitMQ: EF Core outbox and inbox on PostgreSQL, explicit topology, retries and DLQ, message aliases, tracing into the Aspire Dashboard, test helpers, schema management decision. Then: RabbitMQ (384 MB) + Redis (96 MB) in Compose; messaging ports in BuildingBlocks; Catalog publishes `catalog.product.*`; **Customer › Basket** module consumes them into `product_snapshots` (version guards); cart and wishlist endpoints; `CartStore`, mini-cart, cart and wishlist pages; first `docs/events/*.md`; replica rebuild endpoint + runbook |
| **Concepts** | Event-driven architecture, exchanges and queues, quorum queues, DLX, outbox and inbox, idempotency, eventual consistency, trace propagation |
| **Depends on** | P2 |
| **Testing** | Price change → snapshot updated (Testcontainers RabbitMQ + PostgreSQL); duplicate delivery → one effect; out-of-order → ignored; poison → DLQ; Verify contract snapshots |
| **Done when** | Stopping RabbitMQ during a price change loses nothing · One trace shows Catalog → RabbitMQ → Customer · Platform RAM ≤ 3.5 GB in hybrid mode |

### P4: Checkout MVP (L), **M1: purchasable store**

| | |
|---|---|
| **Features** | FR-ORD-01..05, 07..09 (no coupons yet), FR-PAY-01, 02, 05, 06, FR-INV-01..04, 06, FR-SHP-01 |
| **Work items** | Service-to-service auth (client credentials, token cache) + resilience handler; Catalog `/internal/v1/pricing/quote`; **Catalog › Inventory** module (stock items created in-process on publish, conditional reservation SQL, commit and release, expiry sweeper, admin receipts and adjustments with ledger); **Payment** service (provider port + mock provider, idempotent processing); **Ordering** service with **Orders** module (aggregate, preview, `POST /orders` with Idempotency-Key, **CheckoutSaga**: stock → payment, timeout, compensation, late replies, history, admin list) and **Shipping** module (methods + local quote); Customer › Basket removes purchased lines on `OrderConfirmed`; Angular checkout wizard, confirmation with polling, order history; admin orders and inventory screens |
| **Concepts** | Saga orchestration, compensation, timeouts, late replies; reservations and conditional updates; HTTP idempotency; client credentials; resilience; 202 + status pattern |
| **Depends on** | P3 |
| **Testing** | State machine and saga unit tests (every state × message); 50 parallel reservations for 10 units → exactly 10; same Idempotency-Key twice → one order; saga happy and failure paths with real RabbitMQ; late payment → refund command; Playwright J1–J3 (CI full, locally smoke) |
| **Done when** | J1–J3 green in CI · No overselling under a light k6 burst (10 VUs on one SKU) · Placed → Confirmed p95 ≤ 8 s locally · Platform RAM ≤ 4.5 GB in hybrid mode |

### P5: Fulfilment and notifications (M)

| | |
|---|---|
| **Features** | FR-SHP-02..05, FR-NOT-01..06, FR-ORD-06, FR-PAY-03, FR-INV-05 |
| **Work items** | **Ordering › Shipping**: shipment created in-process on confirmation, admin pack/dispatch/deliver, mock carrier job, `OrderShipped` / `OrderDelivered`; cancellation flow (local cancel of order + shipment, `ReleaseStock` restock, `RefundPayment`, `OrderCancelled`); Payment refunds + HMAC mock webhook; Catalog low-stock event; **Notification** service (Fluid templates, MailKit → Mailpit, idempotent notifications, recipient replica, preferences, delivery log, SignalR hub, 1 replica); gateway WebSocket route; Angular notification bell and centre, live order status, tracking timeline, cancel order; admin shipment queue and notification log |
| **Concepts** | Choreography, templating, SignalR, webhook security, background services |
| **Depends on** | P4 |
| **Testing** | One shipment per confirmed order; duplicate event → one email; cancellation → refund + restock; bad webhook signature rejected; Playwright J4, J6 (emails asserted via the Mailpit API) |
| **Done when** | Each customer-visible state change → exactly one email + one in-app notification · Live status in < 3 s |

### P6: Promotions, reviews and admin dashboard (M), **M2: feature complete**

| | |
|---|---|
| **Features** | FR-PRM-01..05, FR-REV-01..05, FR-ADM-01..03, 05, FR-CUS-03..04, FR-PAY-04, FR-SRCH-06 |
| **Work items** | **Ordering › Promotions**: promotions, coupons, local evaluation in preview, **atomic coupon reservation in the order transaction**, confirm and release in the saga paths, admin screens; **Catalog › Reviews**: eligibility from `OrderDelivered`, CRUD, moderation, rating summary → product (in-process); dashboard (KPIs, chart, work queues); audit log views; account deletion across services |
| **Concepts** | Atomic counters, aggregation queries (BRIN), cross-service data erasure, in-process module events |
| **Depends on** | P5 |
| **Testing** | Coupon `usage_limit` 5 under 30 parallel orders → exactly 5; review eligibility; deletion removes PII in every DB; module-boundary architecture tests; Playwright J5, J7 |
| **Done when** | J1–J7 green in CI · Every Must and Should requirement traced to a test · Event catalog complete |

### P7: Containerisation, caching and resilience (M), **M3: containerised**

| | |
|---|---|
| **Work items** | Final Dockerfiles (6 apps + 5 migration images + web); `compose.apps.yaml` with memory limits; images built and pushed to GHCR by CI; Redis HybridCache in Catalog; gateway rate limits; OpenAPI → `openapi-typescript`; oasdiff; **`e2e.yml` (Compose on the runner) + ZAP baseline**; light k6 profile (10 req/s browse, 5 orders/min); WebP re-encoding; install P8 tools (`scripts/install-k8s-tools.sh`) |
| **Concepts** | Multi-stage builds, image hardening, cache-aside and invalidation, rate limiting, contract testing |
| **Depends on** | P6 (can be pulled earlier after P4) |
| **Done when** | `scripts/dev-up.sh --apps` runs the whole store in ≤ 3.5 GB · Images within size targets, Trivy clean · NFR-PERF-01..03 met locally · E2E green in CI |

### P8: Kubernetes on k3d and Helm (M)

| | |
|---|---|
| **Work items** | **Spike S4** (1 day): k3d with a memory cap + CNPG + Keycloak optimised image within ~4.5 GB. Then: `deploy/k3d/cluster.yaml`; generic `dotnet-service`, `web-app`, `platform` charts with values schema; probes, resources, HPA (catalog, gateway), NetworkPolicies, Pod Security `restricted`, migration hook Jobs; CNPG `Cluster` + Databases + roles; RabbitMQ / Redis / Keycloak / Mailpit / Aspire Dashboard from `platform`; mkcert TLS + Traefik middlewares; SOPS + age secrets; `deploy-local.sh`; pg_dump CronJob to the host backup folder |
| **Concepts** | Kubernetes objects, probes, Helm templating, operators and CRDs, ingress and TLS, Pod Security, NetworkPolicies |
| **Depends on** | P7 |
| **Testing** | `helm lint` + kubeconform; smoke tests against `https://shop.localhost`; delete a pod mid-checkout → order completes; rolling update under light k6 load → no 5xx; NetworkPolicy test (a pod cannot reach another service's DB port) |
| **Done when** | All workloads Ready in ≤ 10 min within ≈ 4.5 GB · Zero-downtime rollout demonstrated · HPA scales catalog 1 → 2 under load · Restore from a CronJob dump demonstrated |

### P9: CI/CD (S–M), **M4: automated delivery**

| | |
|---|---|
| **Work items** | GHCR publishing for all images (`sha-*` tags); **`k8s-smoke.yml`**: ephemeral k3d on the runner, install charts with `ci.yaml`, smoke tests; `deploy-local.sh --from-ghcr <sha>`; release tags and changelog; **optional Argo CD lab** (minimal install, app-of-apps over `deploy/helm/values`, sync from GitHub, then uninstall) |
| **Concepts** | Registries, immutable tags, ephemeral environments, Helm in CI, GitOps (optional) |
| **Depends on** | P8 |
| **Done when** | Every merge to `main` produces scanned images and a passing k8s smoke run · The laptop cluster can be updated to any CI-built SHA with one command, and rolled back with `helm rollback` |

### P10: Observability lab and operations (M), **M5: operations-ready**

| | |
|---|---|
| **Work items** | `scripts/obs-lab.sh` (Collector, Prometheus + Alertmanager, Grafana, Loki, exporters ≈ 1.2 GB); dashboards and alert rules as code (alerts → Mailpit); SLO exercise; runbooks; backup timer + external-drive copy + restore drill; Trivy, Semgrep and ZAP reviewed; OWASP ASVS L2 checklist walkthrough; low-memory runbook |
| **Concepts** | RED/USE, burn-rate alerting, log/metric/trace correlation, incident response, DR, DAST |
| **Depends on** | P9 |
| **Done when** | Each lab alert fired deliberately and handled via its runbook · Restore drill within RTO 1 h · Dashboards answer "is it up, is it fast, is it selling, what broke" · Lab switched off afterwards and RAM returns to baseline |

### P11: Backlog and scale-up (optional)

| Item | Notes |
|---|---|
| **Scale-up to a server** | Follow archived v0.1: K3s server, staging + prod, Harbor, Argo CD, cert-manager, operators, full observability |
| **Split modules into services** | Order: Inventory → Shipping → Basket → Promotion → Review (MICROSERVICES_DESIGN.md §6) |
| S3 image storage | SeaweedFS / Garage adapter behind `IImageStorage`; enables CNPG Barman backups |
| BFF authentication | SECURITY_DESIGN.md §12 |
| Guest cart, wishlist alerts, social login, returns | Features |
| SSR for the storefront | Needs a Node server process |
| Search engine | OpenSearch / Meilisearch (needs more RAM) |
| KEDA, Linkerd, cosign + admission, Chaos Mesh, Pact | Platform depth (server recommended) |

---

## 4. Risk-driven spikes

| ID | Spike | Phase | Time-box | Question | Fallback |
|---|---|---|---|---|---|
| S1 | Keycloak + `angular-auth-oidc-client` + rotation | P1 | 2 days | Smooth login across reloads and expiry? | keycloak-angular; BFF earlier |
| S2 | PostgreSQL FTS relevance | P2 | 1 day | Acceptable results on realistic data? | Tune weights and dictionary |
| **S3** | **Wolverine: outbox, inbox, topology, DLQ, saga, tracing** | P3 | 4 days | All patterns of SYSTEM_ARCHITECTURE.md §8 with understandable config? | MassTransit v8 / OpenTransit / Rebus behind the same ports |
| S4 | k3d + CNPG + Keycloak within the memory cap | P8 | 1 day | Does the full workload fit in ≈ 4.5 GB and start in ≤ 10 min? | Drop Aspire Dashboard in k3d (use port-forward from Compose), reduce Keycloak heap, run fewer services at once |

Each spike ends with an ADR.

## 5. Testing strategy

### 5.1 Pyramid

```mermaid
flowchart TB
    e2e["E2E - Playwright Chromium<br/>full suite in CI, smoke subset locally"]
    contract["Contract - Verify snapshots, oasdiff"]
    integ["Integration - per service, Testcontainers with reuse"]
    unit["Unit - domain, application, saga, stores"]
    e2e --- contract --- integ --- unit
```

| Level | Tools | Local (laptop) | CI | Target |
|---|---|---|---|---|
| Unit | xUnit v3, Shouldly, NSubstitute, Bogus; Vitest | **Always**, per service (`--filter Category=Unit`) | Every PR | ≥ 80% on Domain + Application |
| Integration | WebApplicationFactory, Testcontainers (**reuse on**), Respawn, fake JWT, Wolverine test helpers | Per service you changed | Every PR (affected services) | Every endpoint: success, 400, 401, 403, owner-404; every consumer: happy, duplicate, out-of-order |
| Architecture | NetArchTest (layers, **modules**, services) | Before pushing | Every PR | All rules |
| Contract | Verify, oasdiff | Before pushing | Every PR | No unapproved breaking change |
| Component (UI) | Vitest + Angular Testing Library | On demand (`ng test --watch=false`) | Every PR | Key components |
| E2E | Playwright (Chromium), axe, Mailpit API | `@smoke` subset in container mode | Nightly + label + after merges | J1–J7 |
| K8s smoke | k3d + Helm + API smoke tests | P8 only | Every merge to `main` | Green |
| Performance | k6 (light) | Short runs, P7 / P8 | Optional | Laptop NFRs |
| Security | See SECURITY_DESIGN.md §15 | Gitleaks hook (optional) | PR / weekly | No High |

### 5.2 Rules

- Real PostgreSQL and RabbitMQ in integration tests (no DB mocks); containers are reused locally.
- `TimeProvider` + `FakeTimeProvider` for timeouts and expiry.
- Builders per aggregate; flaky tests are fixed or quarantined within 24 h; every bug fix adds a regression test.
- **Laptop etiquette:** never run the full E2E suite, image builds and the IDE debugger at the same time; push and let CI run it.

## 6. Definition of Done

- [ ] Template followed; analyzers clean
- [ ] Unit + integration tests green; E2E updated if a journey changed
- [ ] Explicit authorization, validation, OpenAPI metadata; ownership tested
- [ ] Migrations reviewed and backward compatible
- [ ] Events and commands documented; contract snapshots intentionally updated
- [ ] Module boundaries respected (architecture tests)
- [ ] Logs, traces and metrics for new flows; no PII in logs
- [ ] UI responsive, accessible, loading and error states handled
- [ ] Docs and ADRs updated
- [ ] CI green; platform RAM still within budget (`scripts/mem-report.sh`)

## 7. Milestones

| Milestone | After | Definition |
|---|---|---|
| **M1: Purchasable store** | P4 | Browse → cart → checkout → mock pay → confirmed, with correct failure handling |
| **M2: Feature complete** | P6 | All Must and Should requirements |
| **M3: Containerised** | P7 | Whole store via Compose within ≈ 3.5 GB; E2E in CI |
| **M4: Automated delivery** | P9 | CI images + k8s smoke; one-command deploy and rollback to laptop k3d |
| **M5: Operations-ready** | P10 | Observability lab, alerts with runbooks, tested restore |
