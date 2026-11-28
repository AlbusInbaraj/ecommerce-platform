# Project Overview — Open-Source E-Commerce Platform

| | |
|---|---|
| **Status** | Draft v0.1. Phase 1 (Architecture & Design) is **awaiting review and approval** |
| **Date** | 2026-11-10 |
| **Purpose of this document** | Entry point to the design package: goals, scope, architecture at a glance, technology stack, repository structure, and the decisions you still need to make |

---

## 1. Goals

The project has two goals, in priority order:

1. **Learning goal.** Get hands-on experience with enterprise .NET and Angular development, microservices, distributed-systems patterns (messaging, outbox, sagas, idempotency), containers, Kubernetes, GitOps and observability. The practices should match what a real product team uses.
2. **Product goal.** Build a working, production-shaped B2C online store. Customers browse, add to cart, check out, pay (mock), get shipments and write reviews. Staff run the store from an admin back office.

When the two goals conflict, we choose the **realistic and maintainable** option over the **most complex** one. Every piece of infrastructure must justify itself (see [TECHNOLOGY_DECISIONS.md](TECHNOLOGY_DECISIONS.md)).

## 2. Constraints

| Constraint | Consequence for the design |
|---|---|
| Fixed stack: Angular, ASP.NET Core, EF Core, PostgreSQL, RabbitMQ, Redis, Docker, Kubernetes, Helm, GitHub Actions | No other languages or runtimes for business code. Supporting tools are added only with a written justification |
| Open source only: no paid cloud services and no commercial licenses | This applies to **.NET libraries** too. Several popular ones became commercial in 2025–2026 (MassTransit, MediatR, AutoMapper, FluentAssertions), and MinIO's community edition was archived. See the license watch-list in TECHNOLOGY_DECISIONS.md |
| Self-managed Ubuntu server running K3s | One node at first. HA is limited to the process level. Backups **must** leave the server. There is a documented path to three nodes |
| One developer (or a small team), part-time | Templates, automation and a phased roadmap matter more than patterns built for large organisations |

## 3. Scope (v1)

| Capability | Owning component | Roadmap phase |
|---|---|---|
| Registration, login, password reset, MFA for staff | Keycloak | P1 |
| Customer profile and address book | Customer service | P1 |
| Product catalog, categories, brands, images | Catalog service | P2 |
| Search, filtering, sorting | Catalog service (PostgreSQL full-text search) | P2 |
| Shopping cart, wishlist | Basket service | P3 |
| Checkout, orders, order history | Ordering service | P4 |
| Mock payment provider, refunds | Payment service | P4 / P5 |
| Inventory, stock reservations | Inventory service | P4 |
| Shipping methods, shipments, tracking | Shipping service | P4 / P5 |
| Email and in-app notifications | Notification service | P5 |
| Discounts and coupons | Promotion service | P6 |
| Reviews and ratings, moderation | Review service | P6 |
| Admin dashboard and back office | Admin Angular app plus admin endpoints in each service | P2 → P6 |

**Explicitly out of scope for v1** (several are listed as optional in P11): multi-vendor marketplace, multi-currency and multi-language, a real payment provider, a tax engine (tax is a configurable flat rate or zero), returns/RMA, recommendations/ML, native mobile apps, guest checkout, and B2B pricing.

## 4. Architecture at a glance

```mermaid
flowchart LR
    user(["Customer / Staff<br/>browser"]) --> edge["Traefik ingress<br/>TLS"]
    edge --> spa["Angular apps<br/>storefront + admin"]
    edge --> kc["Keycloak<br/>OIDC identity"]
    edge --> gw["API Gateway<br/>YARP"]
    gw --> svcs["10 microservices<br/>ASP.NET Core, Clean Architecture"]
    svcs --> pg[("PostgreSQL<br/>database per service")]
    svcs <--> mq{{"RabbitMQ<br/>events + commands"}}
    svcs --> rd[("Redis<br/>cache")]
    svcs --> s3[("SeaweedFS<br/>S3 object storage")]
    svcs -. "OTLP" .-> obs["OpenTelemetry → Prometheus,<br/>Loki, Tempo, Grafana"]
```

| Service | One-line responsibility |
|---|---|
| **Catalog** | Products, variants (SKUs), categories, brands, images, search and filtering |
| **Inventory** | Stock levels per SKU, reservations, stock movements, low-stock detection |
| **Basket** | Shopping cart and wishlist |
| **Ordering** | Checkout, the order lifecycle, and orchestration of the checkout saga |
| **Payment** | Payments and refunds through a provider abstraction (mock provider in v1) |
| **Shipping** | Shipping methods and rates, shipments, tracking (mock carrier) |
| **Promotion** | Promotions, coupon codes, redemption limits |
| **Review** | Product reviews, ratings, moderation, verified-purchase eligibility |
| **Customer** | Commerce profile (phone, addresses) linked to the Keycloak identity |
| **Notification** | Transactional email, in-app notifications, real-time push (SignalR) |
| *API Gateway* | Single entry point: routing, early JWT rejection, rate limiting, header hygiene |
| *Keycloak* | Identity provider (not a custom service): OIDC, users, roles, MFA |

Details: [SYSTEM_ARCHITECTURE.md](SYSTEM_ARCHITECTURE.md), [MICROSERVICES_DESIGN.md](MICROSERVICES_DESIGN.md).

## 5. Technology stack summary

| Layer | Choice | Notes |
|---|---|---|
| Frontend | Angular 22 (standalone, signals, zoneless), TypeScript, SCSS, Angular Material 3, NgRx SignalStore | Two apps, `storefront` and `admin`, in one Angular CLI workspace |
| Backend | .NET 10 LTS, ASP.NET Core Minimal APIs, C#, EF Core 10 + Npgsql | Clean Architecture per service, CQRS-lite, no mediator library |
| Messaging | RabbitMQ 4 (quorum queues) + **Wolverine** (MIT) | Transactional outbox and inbox, retries, DLQ, sagas |
| Data | PostgreSQL 18, one database and one role per service | EF Core migrations, run as Kubernetes Jobs |
| Cache | Redis 8 (AGPLv3) through .NET HybridCache | Valkey is a drop-in BSD-licensed alternative |
| Identity | Keycloak 26 (OIDC, Authorization Code + PKCE, client credentials) | Realm configuration stored as code |
| Gateway / ingress | YARP (API gateway) behind Traefik (Kubernetes ingress, bundled with K3s) | cert-manager + Let's Encrypt for TLS |
| Object storage | SeaweedFS (S3 API) | Replaces MinIO, whose community edition was archived in 2026 |
| Containers / orchestration | Docker, Docker Compose, K3s, Helm | CloudNativePG and RabbitMQ Cluster Operator for stateful infrastructure |
| CI/CD | GitHub Actions (CI), Harbor (registry), Argo CD (GitOps CD), SOPS + age (secrets) | |
| Observability | OpenTelemetry SDK + Collector → Prometheus, Loki, Tempo → Grafana; Alertmanager | `grafana/otel-lgtm` all-in-one container for local development |
| Testing | xUnit v3, Shouldly, NSubstitute, Testcontainers, Verify, NetArchTest, Vitest, Playwright, k6 | |

## 6. Architectural principles

1. **Bounded contexts first.** Services follow business capabilities and data ownership, not technical layers. Every service owns its data, and **no service reads another service's database**.
2. **Asynchronous by default for state changes**, synchronous only for queries that need fresh data during a user request (see the rules in SYSTEM_ARCHITECTURE.md §6).
3. **Never lose an order or a payment.** Transactional outbox, idempotent consumers, sagas with compensation, and at-least-once delivery.
4. **Clean Architecture inside each service.** Domain logic is free of frameworks, and the dependency rule is enforced by architecture tests.
5. **Secure by default.** Every endpoint is authenticated unless it is explicitly public. Authorization is checked in the service, not only at the gateway.
6. **Everything as code.** Infrastructure, Keycloak realm, dashboards, alerts and secrets (encrypted) all live in Git and are deployed through GitOps.
7. **Observable from day one.** Traces, metrics and structured logs are part of the service template, not a later phase.
8. **Independently deployable.** Each service has its own pipeline, image, Helm release and database migrations.
9. **Simple until proven otherwise.** PostgreSQL full-text search before a search engine. One shared PostgreSQL cluster with isolated databases before one cluster per service. A modest number of services.

## 7. Repository structure (monorepo)

A **monorepo** is recommended: one person can make atomic changes across contracts, services and frontend. Independent deployability is kept through path-filtered pipelines, per-service images and per-service Helm values. The trade-off is in TECHNOLOGY_DECISIONS.md (TD-26).

```text
ecommerce-platform/
├── .github/
│   ├── workflows/                  # Reusable workflows (_dotnet-service.yml, _angular-app.yml) + thin per-deployable callers,
│   │                               # e2e.yml, security-scan.yml, promote.yml
│   ├── dependabot.yml              # NuGet, npm, GitHub Actions, Docker update PRs
│   ├── CODEOWNERS
│   └── pull_request_template.md
├── docs/
│   ├── *.md                        # This design package
│   ├── adr/                        # Architecture Decision Records (ADR-0001-*.md …), one decision per file
│   ├── events/                     # Event catalog: one page per integration event/command (schema, producer, consumers)
│   └── runbooks/                   # Operational procedures (restore DB, replay DLQ, rotate secrets, rebuild a replica)
├── backend/
│   ├── ECommerce.slnx              # Solution file (XML .slnx format) including all backend projects
│   ├── global.json                 # Pins the .NET SDK version
│   ├── Directory.Build.props       # Shared MSBuild settings: net10.0, nullable, analyzers, TreatWarningsAsErrors
│   ├── Directory.Packages.props    # Central Package Management: one version per NuGet package, repo-wide
│   ├── building-blocks/            # Technical shared code ONLY (never business logic)
│   │   ├── BuildingBlocks.Domain/          # Entity, AggregateRoot, ValueObject, IDomainEvent, Result/Error, guard clauses
│   │   ├── BuildingBlocks.Application/     # Handler interfaces, validation pipeline, paging types, IClock, ICurrentUser
│   │   ├── BuildingBlocks.Infrastructure/  # EF Core conventions, Wolverine/RabbitMQ setup, HybridCache, S3 client
│   │   ├── BuildingBlocks.Web/             # "Service defaults": auth, ProblemDetails, versioning, OpenAPI, health, OpenTelemetry
│   │   └── BuildingBlocks.Testing/         # Testcontainers fixtures, fake JWT issuer, test-data builders
│   ├── gateway/
│   │   ├── src/ApiGateway/         # YARP reverse proxy: routes, rate limiting, auth pre-checks, header hygiene
│   │   ├── tests/ApiGateway.Tests/
│   │   └── Dockerfile
│   ├── services/
│   │   ├── catalog/
│   │   │   ├── src/
│   │   │   │   ├── Catalog.Domain/          # Aggregates, value objects, domain events, invariants (no framework refs)
│   │   │   │   ├── Catalog.Application/     # Use cases (commands/queries + handlers), DTOs, validators, ports
│   │   │   │   ├── Catalog.Infrastructure/  # EF Core DbContext + migrations, repositories, messaging, cache, storage adapters
│   │   │   │   ├── Catalog.Api/             # Composition root: Minimal API endpoints, auth policies, Program.cs
│   │   │   │   └── Catalog.Contracts/       # Integration events this service PUBLISHES and commands it ACCEPTS
│   │   │   ├── tests/
│   │   │   │   ├── Catalog.UnitTests/
│   │   │   │   └── Catalog.IntegrationTests/
│   │   │   ├── Dockerfile
│   │   │   └── README.md           # Service purpose, run instructions, owned endpoints/events
│   │   ├── inventory/   basket/   ordering/   payment/   shipping/
│   │   └── promotion/   review/   customer/   notification/          # same layout as catalog/
│   └── tests/
│       └── ArchitectureTests/      # Layer rules + "services only reference other services' *.Contracts"
├── frontend/
│   ├── angular.json  package.json  tsconfig.json  eslint.config.js
│   ├── projects/
│   │   ├── storefront/             # Customer-facing application (SSR-ready)
│   │   ├── admin/                  # Back-office application
│   │   └── shared/                 # Libraries used by both apps (via TS path aliases)
│   │       ├── core/               # Auth, interceptors, runtime config, error handling, logging
│   │       ├── data-access/        # Typed API clients + models per backend domain
│   │       ├── ui/                 # Reusable presentational components (design system)
│   │       └── util/               # Pipes, validators, pure helpers
│   ├── nginx/                      # nginx config for serving the built apps
│   └── Dockerfile                  # Multi-stage, parameterised by app name
├── tests/
│   ├── e2e/                        # Playwright end-to-end tests against the full stack
│   └── load/                       # k6 load-test scripts
├── deploy/
│   ├── compose/                    # Docker Compose: infra, apps, observability profiles; Postgres init; Keycloak realm
│   ├── helm/
│   │   ├── charts/dotnet-service/  # One generic chart reused by every .NET service
│   │   ├── charts/web-app/         # Generic chart for Angular apps
│   │   └── values/<deployable>/    # values.yaml + staging.yaml + production.yaml per service
│   ├── platform/                   # Cluster add-ons & stateful infra manifests (CNPG, RabbitMQ, Keycloak, cert-manager…)
│   ├── observability/              # Collector config, Grafana dashboards (JSON), Prometheus alert rules
│   ├── argocd/                     # Argo CD Projects, Applications, ApplicationSets (GitOps entry point)
│   └── secrets/                    # SOPS-encrypted secrets only (plaintext secrets never committed)
├── scripts/                        # Dev helpers: bootstrap.sh, seed-data, add-migration, reset-local-env
├── .editorconfig  .gitignore  .gitattributes  .sops.yaml
└── README.md                       # Quick start: clone → running locally
```

Purpose of the major folders:

| Folder | Why it exists | Rules |
|---|---|---|
| `backend/building-blocks` | Avoids copy-pasting cross-cutting plumbing into 11 deployables | Technical concerns only. If code mentions "order", "product" or "price", it does **not** belong here |
| `backend/services/<name>` | One folder = one deployable = one bounded context | Self-contained: its own tests, Dockerfile and README. Pipelines are path-filtered on this folder |
| `<Service>.Contracts` | Explicit, versioned public messaging surface of a service | Records only, no logic, additive changes only. The only project another service may reference |
| `backend/tests/ArchitectureTests` | Turns the dependency rules into failing tests | Runs in every CI build |
| `frontend/projects/shared` | Shared code between storefront and admin without publishing npm packages | Apps depend on shared; shared never depends on apps |
| `tests/e2e`, `tests/load` | Tests that span frontend and backend | Run against Docker Compose (CI) or staging |
| `deploy/` | Everything needed to run the system, as code | Nothing is applied to the cluster by hand in steady state; Argo CD applies `deploy/` |
| `docs/adr` | Records *why* decisions were made | New ADR for each significant decision. ADRs are superseded, never edited away |

## 8. Document map

| # | Document | Contents |
|---|---|---|
| 1 | [PROJECT_OVERVIEW.md](PROJECT_OVERVIEW.md) | This document |
| 2 | [BUSINESS_REQUIREMENTS.md](BUSINESS_REQUIREMENTS.md) | Actors, functional requirements (with IDs and phases), business rules, NFRs, glossary |
| 3 | [SYSTEM_ARCHITECTURE.md](SYSTEM_ARCHITECTURE.md) | Architecture views, communication rules, key flows, **event-driven architecture** (outbox, DLQ, saga), caching, challenges and trade-offs |
| 4 | [MICROSERVICES_DESIGN.md](MICROSERVICES_DESIGN.md) | Decomposition rationale, service anatomy, per-service specification (endpoints, entities, events), gateway |
| 5 | [DATABASE_DESIGN.md](DATABASE_DESIGN.md) | Conventions, per-service schemas (ER diagrams), indexing, migrations, cross-service consistency, backups |
| 6 | [API_DESIGN.md](API_DESIGN.md) | REST conventions, DTOs, validation, pagination, errors, versioning, idempotency, OpenAPI |
| 7 | [SECURITY_DESIGN.md](SECURITY_DESIGN.md) | Keycloak, OIDC flows, tokens, RBAC, service-to-service auth, CORS, secrets, hardening |
| 8 | [FRONTEND_ARCHITECTURE.md](FRONTEND_ARCHITECTURE.md) | Angular workspace, feature structure, routing, auth, state, UI, testing |
| 9 | [DOCKER_KUBERNETES_DESIGN.md](DOCKER_KUBERNETES_DESIGN.md) | Dockerfiles, Compose, K3s topology, Helm, probes, HPA, storage, sizing |
| 10 | [DEVOPS_AND_MONITORING.md](DEVOPS_AND_MONITORING.md) | GitHub Actions, Harbor, Argo CD, observability, dashboards, alerts, SLOs, backups |
| 11 | [DEVELOPMENT_ROADMAP.md](DEVELOPMENT_ROADMAP.md) | Phases P0–P11, deliverables, completion criteria, testing strategy |
| 12 | [TECHNOLOGY_DECISIONS.md](TECHNOLOGY_DECISIONS.md) | Decision records, rejected alternatives, license watch-list, version baseline |

## 9. Top challenges (summary)

The full table is in SYSTEM_ARCHITECTURE.md §16.

1. **Operational load of 10 services for one developer.** Mitigated by a service template, a generic Helm chart, reusable CI workflows, and the phased roadmap.
2. **Checkout correctness across services.** Stock, coupon and payment span four services, so the design uses an orchestrated saga with compensation, timeouts and handling of late replies.
3. **Eventual consistency of replicated data.** Product snapshots in Basket and ratings in Catalog can lag. Events carry versions, replicas have rebuild procedures, and prices are re-validated at checkout.
4. **Single-server deployment.** There is no protection against node failure. Expect rolling deployments and pod restarts, not true HA. Backups are copied off the server, and restore is tested.
5. **Dependency licensing churn.** Messaging, mediator and object-storage choices were made with recent license changes in mind, and new dependencies go through a license check.

## 10. Decisions awaiting your approval

| # | Question | Recommendation in this design |
|---|---|---|
| D1 | Store currency and locale | Single currency, configurable. Proposed default: **USD**, `en-US`. Tell me if you prefer INR, EUR or another |
| D2 | One Angular app with an admin area, or two apps (storefront + admin)? | **Two apps** in one workspace with shared libraries |
| D3 | Messaging library | **Wolverine** (MIT). Alternatives: MassTransit v8 (support ends 2026), or raw `RabbitMQ.Client` (more learning, more code) |
| D4 | Guest checkout in v1? | **No.** Guests can browse; cart and checkout need an account. Guest cart is in the P11 backlog |
| D5 | Server hardware available for production | Reference: **8 vCPU / 32 GB RAM / 500 GB NVMe**, Ubuntu Server LTS |
| D6 | Will the site be reachable from the internet with a real domain? | Assumed **yes** (needed for Let's Encrypt TLS and public Harbor/Keycloak endpoints) |
| D7 | Auth-first roadmap ordering (Identity in P1, Catalog in P2) | **Yes.** Every endpoint is protected from the start instead of retrofitted |
