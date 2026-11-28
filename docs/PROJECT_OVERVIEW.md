# Project Overview: Open-Source E-Commerce Platform (Laptop-Scale Edition)

| | |
|---|---|
| **Status** | Draft **v0.2, laptop-scale edition**. Phase 1 (Architecture & Design) is **awaiting review and approval** |
| **Date** | 2026-11-17 |
| **Supersedes** | v0.1 full-scale design (archived in [archive/v0.1-full-scale/](archive/v0.1-full-scale/)), kept as the **scale-up target** for when a server is available |
| **Purpose of this document** | Entry point to the design package: goals, hardware budget, scope, architecture at a glance, stack, repository structure, open decisions |

---

## 1. Goals

1. **Learning goal.** Hands-on experience with enterprise .NET and Angular, microservices, distributed-systems patterns (messaging, outbox, saga, idempotency), Docker, Kubernetes, CI/CD and observability, using practices a real product team would recognise.
2. **Product goal.** A working B2C online store (browse → cart → checkout → mock payment → shipment → review) with an admin back office.
3. **New in v0.2.** Everything must **develop, run and be tested on the developer's own laptop.** No separate server is assumed.

## 2. Hardware budget: the design target

Measured on 2026-11-17:

| Resource | Available | Implication |
|---|---|---|
| CPU | Intel i3-5005U: **2 cores / 4 threads**, 2.0 GHz | Builds and container start-up are slow, so we keep the number of .NET processes and projects low |
| RAM | **15 GB** (≈ 10 GB free with the desktop running) | The running platform must fit in **≤ 5 GB**, leaving room for VS Code, browser and OS |
| Swap | 2 GB (raise to 8 GB recommended) | A safety net, not a budget |
| Disk | System ext4 partition: **38 GB free** (Docker data lives here); NTFS data partition: 145 GB free | Images, build cache and volumes must stay under ~15 GB; prune regularly |
| OS | Ubuntu 24.04.5 LTS | Native Docker Engine; no VM overhead |

**Memory budget for the running platform (dev mode):**

| Consumer | Budget |
|---|---|
| OS + desktop | ~2.5 GB |
| VS Code + C# Dev Kit | ~1.5–2 GB |
| Browser (app + dev tools) | ~1–1.5 GB |
| **E-commerce platform (containers + services + Angular dev server)** | **≤ 5 GB (target ≈ 3.5–4 GB)** |
| Free / page cache | the rest |

## 3. What changed from v0.1 (and why)

| Area | v0.1 (full scale, server) | **v0.2 (laptop scale)** | Saving |
|---|---|---|---|
| Business services | 10 | **5**: Catalog, Customer, Ordering, Payment, Notification. Merged contexts become **internal modules** with their own DB schema, so they can be split again later | ~1 GB RAM, ~45 fewer projects to build |
| Angular | 2 apps (storefront + admin) | **1 app** with a lazy-loaded, role-guarded `/admin` area | One dev server (~0.5 GB), one image |
| Object storage | SeaweedFS (S3) | **Local filesystem volume** behind an `IImageStorage` port (S3 adapter is a later option) | One container fewer |
| Observability (dev) | Grafana LGTM container (~1.5 GB) | **.NET Aspire Dashboard** container (~0.2 GB): traces, metrics, structured logs | ~1.3 GB |
| Observability (K8s) | Prometheus, Loki, Tempo, Grafana always on | **On-demand "observability lab"** (Prometheus, Grafana, Loki, Collector) switched on only while studying it | ~1.5 GB when off |
| Kubernetes | K3s on a 32 GB server, staging + prod | **K3s inside Docker via k3d**, one local environment; **never run at the same time as Compose** | No server needed |
| Registry | Harbor | **k3d local registry** (+ GHCR from CI, optional) | ~2 GB |
| CD | Argo CD (GitOps) always on | **Helm deploy script** locally + **Kubernetes smoke deploy inside GitHub Actions**; Argo CD as an optional lab | ~0.5–1 GB |
| TLS | cert-manager + Let's Encrypt | **mkcert** local CA for `*.localhost` hosts | No public domain needed |
| Stateful infra in K8s | Operators for PostgreSQL, RabbitMQ, Keycloak | **CloudNativePG only**; RabbitMQ, Redis, Keycloak as simple StatefulSets/Deployments from our charts | ~0.5 GB |
| Heavy test runs | Local | **Full-stack E2E and the K8s smoke deploy run on GitHub-hosted runners**; locally on demand | CPU time |
| NFR targets | Server-class | **Recalibrated to the laptop** (BUSINESS_REQUIREMENTS.md §6) | (none) |

**Unchanged:** the technology stack (Angular, ASP.NET Core, EF Core, PostgreSQL, RabbitMQ, Redis, Keycloak, Docker, Compose, Kubernetes/K3s, Helm, GitHub Actions); all Must and Should business features; Clean Architecture; database-per-service; transactional outbox and inbox; the checkout saga across services; Keycloak OIDC; OpenTelemetry instrumentation.

## 4. Scope (v1)

| Capability | Owning service (module) | Phase |
|---|---|---|
| Registration, login, password reset, MFA for staff | Keycloak | P1 |
| Customer profile and address book | Customer (Profiles) | P1 |
| Product catalog, categories, brands, images, search and filtering | Catalog (Products) | P2 |
| Shopping cart, wishlist | Customer (Basket) | P3 |
| Checkout, orders, order history | Ordering (Orders) | P4 |
| Inventory and stock reservations | Catalog (Inventory) | P4 |
| Mock payment provider, refunds | Payment | P4–P5 |
| Shipping methods, shipments, tracking | Ordering (Shipping) | P4–P5 |
| Email and in-app notifications | Notification | P5 |
| Discounts and coupons | Ordering (Promotions) | P6 |
| Reviews and ratings, moderation | Catalog (Reviews) | P6 |
| Admin dashboard and back office | `/admin` area of the Angular app + admin endpoints | P2 → P6 |

**Out of scope for v1:** multi-vendor, multi-currency and multi-language, real payment provider, tax engine (flat configurable rate), returns/RMA, recommendations, mobile apps, guest checkout, SSR, public internet hosting.

## 5. Architecture at a glance

```mermaid
flowchart LR
    user(["Browser"]) --> web["Angular app<br/>storefront + /admin"]
    user --> kc["Keycloak<br/>OIDC"]
    web --> gw["API Gateway<br/>YARP"]
    gw --> cat["Catalog<br/>products, inventory, reviews"]
    gw --> cus["Customer<br/>profile, addresses, cart, wishlist"]
    gw --> ord["Ordering<br/>checkout, orders, promotions, shipping"]
    gw --> pay["Payment<br/>mock provider"]
    gw --> ntf["Notification<br/>email, in-app, SignalR"]
    cat & cus & ord & pay & ntf --> pg[("PostgreSQL<br/>1 DB per service")]
    cat & cus & ord & pay & ntf <--> mq{{"RabbitMQ"}}
    cat --> rd[("Redis cache")]
    ntf --> mail["Mailpit<br/>dev SMTP"]
    cat & cus & ord & pay & ntf -. "OTLP" .-> dash["Aspire Dashboard<br/>traces, metrics, logs"]
```

| Service | Responsibility | Internal modules (own DB schema each) |
|---|---|---|
| **Catalog** | What we sell and what we have | Products (catalog, search, images), Inventory (stock, reservations), Reviews (reviews, ratings, moderation) |
| **Customer** | Everything belonging to a shopper's account | Profiles (profile, addresses), Basket (cart, wishlist, product snapshots) |
| **Ordering** | What was bought, and getting it to the customer | Orders (checkout, orders, saga), Promotions (coupons), Shipping (methods, shipments, tracking) |
| **Payment** | Money movement through a provider port (mock provider) | n/a |
| **Notification** | Email, in-app notifications, real-time push | n/a |
| *API Gateway* | Single entry point: routing, JWT pre-check, rate limiting | n/a |
| *Keycloak* | Identity provider | n/a |

## 6. Technology stack summary

| Layer | Choice |
|---|---|
| Frontend | Angular 22 (standalone, signals, zoneless), TypeScript, SCSS, Angular Material 3, NgRx SignalStore; **one app** |
| Backend | .NET 10 LTS, ASP.NET Core Minimal APIs, EF Core 10 + Npgsql; Clean Architecture; CQRS-lite; no mediator library |
| Messaging | RabbitMQ 4 + Wolverine (MIT): outbox, inbox, retries, DLQ, saga |
| Data | PostgreSQL 18: one database + role per service, one schema per module |
| Cache | Redis 8 (or Valkey) via HybridCache, capped at 64 MB |
| Identity | Keycloak 26 (OIDC Code + PKCE, client credentials), realm as code |
| Gateway / ingress | YARP gateway; Traefik ingress inside k3d |
| Storage | Filesystem volume via `IImageStorage` port |
| Containers / K8s | Docker, Docker Compose, **k3d (K3s in Docker)**, Helm, CloudNativePG |
| CI / CD | GitHub Actions (build, test, scan, images to GHCR, k3d smoke deploy); local Helm deploy script; SOPS + age |
| Observability | OpenTelemetry → Aspire Dashboard (dev); on-demand Prometheus, Grafana, Loki lab (K8s) |
| Testing | xUnit v3, Shouldly, NSubstitute, Testcontainers (with reuse), Verify, NetArchTest, Vitest, Playwright (Chromium only), k6 (light) |

## 7. Repository structure (monorepo)

```text
ecommerce-platform/
├── .github/
│   ├── workflows/                 # _dotnet-service.yml (reusable), svc-*.yml callers, web.yml,
│   │                              # e2e.yml, k8s-smoke.yml, security-scan.yml
│   └── dependabot.yml
├── docs/                          # This design package; adr/, events/, runbooks/, archive/
├── backend/
│   ├── ECommerce.slnx             # Full solution
│   ├── filters/                   # Solution filters (*.slnf), one per service, to load only what you work on
│   ├── global.json  Directory.Build.props  Directory.Packages.props
│   ├── building-blocks/
│   │   ├── BuildingBlocks.Core/            # Entity, AggregateRoot, ValueObject, Result/Error, handler & port interfaces (no deps)
│   │   ├── BuildingBlocks.Infrastructure/  # EF Core conventions, Wolverine/RabbitMQ setup, HybridCache, file storage
│   │   ├── BuildingBlocks.Web/             # Service defaults: auth, ProblemDetails, versioning, OpenAPI, health, OpenTelemetry
│   │   └── BuildingBlocks.Testing/         # Testcontainers fixtures (reusable), fake JWT issuer, builders
│   ├── contracts/
│   │   └── ECommerce.Contracts/            # ALL integration events + commands, one folder per owning service
│   ├── gateway/ApiGateway/                 # YARP
│   ├── services/
│   │   ├── catalog/
│   │   │   ├── src/
│   │   │   │   ├── Catalog.Domain/         # Products/, Inventory/, Reviews/ (module folders)
│   │   │   │   ├── Catalog.Application/    # use cases per module; module facades (IInventoryModule…)
│   │   │   │   ├── Catalog.Infrastructure/ # DbContext (schemas: catalog, inventory, reviews), migrations, adapters
│   │   │   │   └── Catalog.Api/            # endpoints, Program.cs
│   │   │   ├── tests/Catalog.Tests/        # Unit/ and Integration/ folders (filtered by trait)
│   │   │   ├── Dockerfile
│   │   │   └── README.md
│   │   ├── customer/   ordering/   payment/   notification/      # same layout
│   └── tests/ArchitectureTests/            # layer, module and service boundary rules
├── frontend/                       # ONE Angular app (storefront + /admin)
│   ├── angular.json  package.json  tsconfig.json  eslint.config.js
│   ├── src/app/{core, shared, features/storefront, features/admin}
│   ├── nginx/default.conf
│   └── Dockerfile
├── tests/
│   ├── e2e/                        # Playwright (Chromium)
│   └── load/                       # k6 (light profiles)
├── deploy/
│   ├── compose/                    # compose.yaml (infra), compose.apps.yaml, .env.example, postgres/init, keycloak realm
│   ├── helm/
│   │   ├── charts/{dotnet-service, web-app, platform}/   # generic app chart; platform = RabbitMQ, Redis, Keycloak, Mailpit
│   │   └── values/<deployable>/values.yaml
│   ├── k3d/cluster.yaml            # k3d cluster definition (ports, registry, resource caps)
│   ├── observability-lab/          # On-demand Prometheus/Grafana/Loki/Collector values, dashboards, alerts
│   └── secrets/                    # SOPS-encrypted secrets
├── scripts/                        # bootstrap.sh, dev-up.sh, k8s-up.sh, deploy-local.sh, seed-data, backup-db.sh
└── README.md
```

| Folder | Why | Rule |
|---|---|---|
| `building-blocks` | Shared technical plumbing | Technical only; never business terms |
| `services/<name>` | One deployable = one bounded context (+ its modules) | Self-contained; modules talk only through module facades |
| `contracts/ECommerce.Contracts` | One project instead of five (fewer builds); each owner has its own folder | Records only; additive changes; services reference no other service code |
| `filters/*.slnf` | Lets VS Code / C# Dev Kit load one service at a time | Keeps IDE memory low |
| `deploy/k3d` | Reproducible local cluster | `scripts/k8s-up.sh` creates it, `k8s-down.sh` removes it |

Project count: **≈ 32** (v0.1: ≈ 78). Fewer projects mean faster restores and builds and a lighter IDE.

## 8. Document map

| # | Document | Contents |
|---|---|---|
| 1 | [PROJECT_OVERVIEW.md](PROJECT_OVERVIEW.md) | This document |
| 2 | [BUSINESS_REQUIREMENTS.md](BUSINESS_REQUIREMENTS.md) | Actors, functional requirements, business rules, **laptop-calibrated NFRs** |
| 3 | [SYSTEM_ARCHITECTURE.md](SYSTEM_ARCHITECTURE.md) | Views, communication rules, flows, event-driven architecture, caching, challenges |
| 4 | [MICROSERVICES_DESIGN.md](MICROSERVICES_DESIGN.md) | 5 services, their modules, endpoints, entities, events; gateway |
| 5 | [DATABASE_DESIGN.md](DATABASE_DESIGN.md) | Schemas per service/module, indexing, migrations, consistency, backups |
| 6 | [API_DESIGN.md](API_DESIGN.md) | REST conventions, errors, pagination, versioning, idempotency, OpenAPI |
| 7 | [SECURITY_DESIGN.md](SECURITY_DESIGN.md) | Keycloak, OIDC, RBAC, service auth, CORS, secrets, local TLS |
| 8 | [FRONTEND_ARCHITECTURE.md](FRONTEND_ARCHITECTURE.md) | Single Angular app with admin area |
| 9 | [DOCKER_KUBERNETES_DESIGN.md](DOCKER_KUBERNETES_DESIGN.md) | Images, Compose with memory caps, k3d cluster, Helm, sizing, dev machine setup |
| 10 | [DEVOPS_AND_MONITORING.md](DEVOPS_AND_MONITORING.md) | GitHub Actions (heavy work in CI), local deploys, observability tiers, backups |
| 11 | [DEVELOPMENT_ROADMAP.md](DEVELOPMENT_ROADMAP.md) | Phases P0–P11 re-planned for the laptop |
| 12 | [TECHNOLOGY_DECISIONS.md](TECHNOLOGY_DECISIONS.md) | Decisions, hardware ADR, license watch-list, scale-up path |

## 9. Top challenges (laptop edition)

1. **Limited CPU.** Builds, Keycloak start-up and Testcontainers runs are slow. Mitigations: fewer projects, solution filters, Testcontainers reuse, heavy suites in CI.
2. **Limited RAM.** Hard memory limits on every container. Compose and k3d are never run together. The observability lab is switched on only when needed.
3. **Fewer services means bigger services.** Merged contexts stay separate *inside* each service (modules with their own schema), so splitting them later is mechanical.
4. **No real production environment.** Kubernetes, GitOps and monitoring are practised on k3d and in CI. The archived v0.1 design is the plan for a future server.
5. **Backups on the same physical disk.** Both partitions are on `/dev/sda`. Copy database dumps to an external drive.

## 10. Decisions awaiting your approval

| # | Question | Recommendation |
|---|---|---|
| D1 | Store currency and locale | Single, configurable; default **USD / en-US** |
| D2 | ~~Two Angular apps or one?~~ | **Resolved by the hardware: one app** with `/admin` area |
| D3 | Messaging library | **Wolverine** (MIT). Alternatives: MassTransit v8 (support ends 2026), raw `RabbitMQ.Client` |
| D4 | Guest checkout in v1? | **No**; guests browse, an account is needed for cart and checkout |
| D5 | ~~Server hardware~~ | **Resolved: this laptop is the only machine.** The server plan is archived as the scale-up path |
| D6 | ~~Public domain~~ | **Resolved: local only** (`*.localhost` + mkcert TLS) |
| D7 | Auth-first roadmap (Identity in P1) | **Yes** |
| D8 | Service consolidation 10 → 5 (modules inside services) | **Yes**: best balance of learning value and resource use |
| D9 | Move the repository from the NTFS partition to ext4 (e.g. `~/projects/ecommerce-platform`) | **Yes, before P0**: faster builds, Linux-native filesystem, no spaces in the path |
| D10 | Make the GitHub repository public | **Recommended**: unlimited free Actions minutes and larger runners, which matters because heavy tests run in CI. Private repos get 2,000 min/month |
