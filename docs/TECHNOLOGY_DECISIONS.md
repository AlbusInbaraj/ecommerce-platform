# Technology Decisions

| | |
|---|---|
| **Status** | Draft v0.2 (laptop-scale edition), awaiting review |
| **Date** | 2026-11-17 |
| **Related** | All design documents. Each decision becomes an ADR in `docs/adr/` during P0 |

---

## 1. How decisions are made

A technology is adopted only if it:

1. Solves a stated requirement (learning value is a tie-breaker, not a justification).
2. Has an OSI-approved open-source license, free for production use.
3. Is actively maintained.
4. Is self-hostable, and **in v0.2, fits the laptop budget** (≤ 5 GB RAM for the whole platform).
5. Replaces more complexity than it adds.

ADR template: *Context → Decision → Alternatives → Consequences → Revisit when*. ADRs are superseded, never edited away.

## 2. Decision summary

| ID | Area | v0.2 decision | License | Changed from v0.1? |
|---|---|---|---|---|
| **TD-00** | **Design target** | **The developer laptop (2C/4T, 15 GB RAM) is the only machine** | n/a | **New** |
| TD-01 | Backend runtime | .NET 10 LTS, C# | MIT | n/a |
| TD-02 | API style | ASP.NET Core Minimal APIs | MIT | n/a |
| TD-03 | Service internals | Clean Architecture + CQRS-lite, **modules inside services**, no mediator library | n/a | Modules added |
| TD-04 | Data access | EF Core 10 + Npgsql | MIT / PostgreSQL | n/a |
| TD-05 | Database | PostgreSQL 18, **one instance**, DB per service, **schema per module** | PostgreSQL | Schema per module |
| TD-06 | Broker | RabbitMQ 4, quorum queues, single node | MPL 2.0 | n/a |
| TD-07 | Messaging framework | Wolverine | MIT | n/a |
| TD-08 | Cache | Redis 8 (or Valkey) via HybridCache, **capped at 64 MB** | AGPLv3 / BSD | Capped |
| TD-09 | Identity | Keycloak 26 (tuned: local cache, memory cap, optimised image in k3d) | Apache 2.0 | Tuned |
| TD-10 | Gateway / ingress | YARP gateway; Traefik ingress in k3d | MIT / MIT | n/a |
| TD-11 | Frontend | Angular 22, Material 3, **one app with `/admin` area** | MIT | **1 app instead of 2** |
| TD-12 | SPA auth | angular-auth-oidc-client | MIT | n/a |
| TD-13 | Frontend state | Signals + NgRx SignalStore | MIT | n/a |
| TD-14 | Search | PostgreSQL FTS + pg_trgm | PostgreSQL | n/a |
| TD-15 | Image storage | **Filesystem volume behind `IImageStorage`** (S3 adapter later) | n/a | **SeaweedFS dropped** |
| TD-16 | Kubernetes | **K3s via k3d on the laptop** + ephemeral k3d in CI | MIT / Apache 2.0 | **No server** |
| TD-17 | Packaging | Helm, generic charts | Apache 2.0 | n/a |
| TD-18 | Stateful infra on K8s | **CloudNativePG only**; RabbitMQ, Redis, Keycloak from our own small chart | Apache 2.0 | **Fewer operators** |
| TD-19 | Registry | **GHCR (CI) + k3d local registry** | n/a / Apache 2.0 | **Harbor dropped** |
| TD-20 | CI / CD | GitHub Actions; **Helm deploy script** locally; **k3d smoke deploy in CI**; Argo CD as optional lab | n/a / Apache 2.0 | **CD simplified** |
| TD-21 | Secrets | SOPS + age | MPL 2.0 / BSD-3 | n/a |
| TD-22 | TLS | **mkcert** local CA | BSD-3 | **cert-manager dropped** |
| TD-23 | Observability | **Aspire Dashboard always on; Prometheus + Grafana + Loki as an on-demand lab** | MIT / Apache 2.0 / AGPLv3 | **Tiered** |
| TD-24 | Testing | xUnit v3, Shouldly, NSubstitute, Testcontainers (reuse), Verify, NetArchTest, Vitest, Playwright (Chromium), k6 | Permissive / AGPL (k6) | Reuse, Chromium only |
| TD-25 | Email | MailKit + Fluid; Mailpit everywhere locally | MIT | n/a |
| TD-26 | Repository | Monorepo, **≈ 32 projects**, solution filters | n/a | Fewer projects |
| TD-27 | API docs | Microsoft.AspNetCore.OpenApi + Scalar | MIT | n/a |
| TD-28 | Mapping | Hand-written (Mapperly allowed) | n/a | n/a |
| TD-29 | Validation | FluentValidation | Apache 2.0 | n/a |
| TD-30 | Base images | Chiseled .NET, nginx-unprivileged | MIT / BSD-2 | n/a |
| TD-31 | Contracts packaging | **One shared `ECommerce.Contracts` project**, folder per owner | n/a | **New** (was per service) |
| TD-32 | .NET runtime tuning | **Workstation GC + GCConserveMemory**, container memory limits | n/a | **New** |

## 3. Decision records

### TD-00: The laptop is the design target (new)
- **Context:** the only machine is an Intel i3-5005U (2 cores / 4 threads), 15 GB RAM, about 38 GB free on the system partition, Ubuntu 24.04. No server.
- **Decision:** the whole platform must develop, run and be tested on this laptop within **≤ 5 GB RAM** and **≤ 15 GB disk** for Docker artefacts. The v0.1 server design is archived as the scale-up target.
- **Consequences:** 5 services with internal modules; one Angular app; lightweight dev observability; k3d instead of a server; heavy suites in CI; laptop-calibrated NFRs.
- **Revisit when:** more RAM (≥ 32 GB) or a server becomes available. Then split modules and restore v0.1 infrastructure step by step.

### TD-01: .NET 10 LTS
LTS (supported to November 2028), already installed (SDK 10.0.115). `global.json` pins the SDK feature band.

### TD-02: Minimal APIs
Less ceremony, good performance, first-class OpenAPI and validation in .NET 10, a natural fit for vertical slices.

### TD-03: Clean Architecture + CQRS-lite + modules, no mediator library
- **Decision:** 4 projects per service; use cases as vertical slices **per module**; handlers called through small DI interfaces; validation via endpoint filters. Modules communicate through facades and in-process events and own their DB schema.
- **Why:** keeps the domain testable and framework-free; modules preserve bounded contexts inside fewer processes. **MediatR became commercial/dual-licensed in 2025.**

### TD-04: EF Core + Npgsql
Migrations, owned types, `xmin` concurrency, PostgreSQL features; Wolverine integrates its outbox with EF Core transactions. `dotnet-ef` is pinned via a local tool manifest (the global 8.0.10 on the laptop is outdated).

### TD-05: PostgreSQL 18, one instance, schema per module
One container (Compose) or one CNPG instance (k3d) hosts 5 service databases + Keycloak's, tuned to a 384–512 MB footprint. Schemas per module make later splits mechanical.

### TD-06: RabbitMQ 4
Single node, quorum queues, memory high-watermark 256 MiB. Commands and events with per-message retries fit our needs; Kafka would be far heavier.

### TD-07: Wolverine (decision D3)
- **Context:** MassTransit v9 is commercial; v8's official maintenance ends at the end of 2026.
- **Decision:** Wolverine (MIT) for transport, EF Core outbox and inbox on PostgreSQL, retries and DLQ, scheduled messages, sagas, OpenTelemetry. Wrapped by our ports.
- **Alternatives:** MassTransit v8 (EOL), Rebus (MIT), raw `RabbitMQ.Client`.
- **Risk control:** P3 spike S3.

### TD-08: Redis 8 via HybridCache, capped
Mandated by the stack and useful for the Catalog read path. `maxmemory 64mb`, no persistence. Redis 8 offers AGPLv3; **Valkey** (BSD-3) is a drop-in alternative.

### TD-09: Keycloak, tuned for the laptop
Kept: OIDC, MFA, brute-force protection and realm-as-code are core learning goals. Tuning: `KC_CACHE=local`, 768 MB container limit, `start-dev` in Compose; in k3d a **pre-built optimised image** (`kc.sh build`) for faster starts. The Keycloak Operator is skipped to save memory.

### TD-10: YARP gateway + Traefik ingress
YARP keeps routing identical in Compose and k3d, with JWT-aware rate limiting and a future BFF home; about 120 MB. Traefik is bundled with K3s and handles TLS and hosts in k3d.

### TD-11: Angular 22, one app with an `/admin` area
- **Decision:** a single application; admin features in one lazy, role-guarded route branch.
- **Why:** one dev server (~0.5 GB saved), one build, one image, one pipeline. Lazy loading keeps admin code out of customers' downloads; the API enforces authorisation.
- **Revisit when:** admin needs a separate deployment or security posture (e.g. IP-restricted host on a server).

### TD-12 / TD-13: angular-auth-oidc-client; Signals + SignalStore
Unchanged from v0.1.

### TD-14: PostgreSQL full-text search
No extra process. A search engine (OpenSearch needs ≥ 1–2 GB) is out of scope on this hardware.

### TD-15: Filesystem image storage (SeaweedFS dropped)
- **Context:** v0.1 used SeaweedFS (MinIO's community edition was archived in 2026). On the laptop, another stateful component adds RAM, configuration and failure modes for little benefit.
- **Decision:** `IImageStorage` port with a filesystem adapter (Docker volume / PVC); Catalog serves `/media/**` with immutable caching.
- **Revisit when:** multiple Catalog replicas need shared storage or CNPG Barman backups are wanted. Then add an S3 adapter (SeaweedFS or Garage) by configuration.

### TD-16: K3s via k3d
- **Decision:** k3d (K3s inside Docker) for local Kubernetes; the same k3d tooling creates ephemeral clusters in CI.
- **Why:** reuses the installed Docker Engine, memory-capped, create and destroy in minutes, same K3s distribution as the v0.1 server plan.
- **Rule:** never run Compose and k3d together.

### TD-17: Helm with generic charts
`dotnet-service`, `web-app`, `platform` charts; values per deployable.

### TD-18: CloudNativePG as the only operator
CNPG teaches declarative database operations (databases, roles, failover concepts, backups). RabbitMQ, Redis and Keycloak run from our small `platform` chart with official images (operators cost memory; Bitnami charts are no longer free).

### TD-19: GHCR + k3d local registry (Harbor dropped)
Harbor needs ~2 GB RAM and an always-on host. GHCR is part of GitHub (already required): free for public packages. The k3d registry serves locally built images. Harbor returns with a server (scale-up path).

### TD-20: GitHub Actions; local Helm deploy; k3d smoke in CI; Argo CD optional
- **Decision:** CI builds, tests, scans and pushes images; a `k8s-smoke` job deploys to an ephemeral k3d cluster on the runner. Locally, `deploy-local.sh` runs `helm upgrade --install --atomic`.
- **Argo CD:** optional P9 lab (minimal install, ~0.5 GB). GitOps pull from GitHub works from a laptop because it is outbound-only. Uninstall after the exercise.
- **Why not always-on GitOps:** RAM, and with one local environment there is no promotion flow to manage.

### TD-21: SOPS + age
Encrypted secrets in Git; decrypted by the deploy script. Vault avoided (BSL); OpenBao later if needed.

### TD-22: mkcert for local TLS (cert-manager dropped)
No public domain means no Let's Encrypt. mkcert's local CA gives real HTTPS on `*.localhost` names. cert-manager returns with a server.

### TD-23: Tiered observability
- **Tier 1 (always):** OpenTelemetry SDK → **.NET Aspire Dashboard** container (MIT, ~200 MB): traces, metrics, structured logs; in-memory.
- **Tier 2 (lab, P10):** OTel Collector + Prometheus/Alertmanager + Grafana + Loki in k3d (~1.2 GB), switched on to learn dashboards, alerting and SLOs, then off.
- **Why:** the always-on LGTM stack (~1.5–2.5 GB) does not fit next to the IDE and the platform. Instrumentation is identical, so moving to the full stack on a server is a configuration change.

### TD-24: Testing stack
xUnit v3, **Shouldly** (FluentAssertions v8+ is commercial), NSubstitute (Moq avoided), **Testcontainers with reuse** (fast local reruns), Respawn, Bogus, Verify, NetArchTest (including **module** rules), Vitest, Playwright (**Chromium only** locally), k6 (light profiles). Full E2E runs in CI.

### TD-25: Email
MailKit + Fluid templates; Mailpit captures all mail in every local environment, and its API lets E2E tests assert emails.

### TD-26: Monorepo, ≈ 32 projects, solution filters
One repo; per-service pipelines; `backend/filters/*.slnf` lets the IDE load one service (~6 projects), keeping C# Dev Kit memory and indexing time low.

### TD-27 – TD-30
Unchanged: built-in OpenAPI generator + Scalar; hand-written mapping (AutoMapper is commercial); FluentValidation; chiseled base images.

### TD-31: One shared contracts project (new)
- **Decision:** `ECommerce.Contracts` with folders `Catalog/`, `Customer/`, `Ordering/`, `Payment/`; only records and enums.
- **Why:** saves 4 projects (build time on 2 cores). Ownership is kept by folder, CODEOWNERS, message aliases and Verify snapshots.
- **Trade-off:** any contract change triggers builds of all consumers (acceptable with 5 services).
- **Revisit when:** services split or separate teams own them.

### TD-32: .NET runtime tuning (new)
`DOTNET_gcServer=0` (Workstation GC), `DOTNET_GCConserveMemory=5`, container memory limits (.NET respects cgroup limits). Expected footprint ~120–220 MB per service instead of ~250–400 MB with Server GC.

## 4. Not adopted (and when to reconsider)

| Tool | Why not now | Reconsider when |
|---|---|---|
| **Harbor** | ~2 GB RAM, always-on host | A server exists |
| **Argo CD (always on)** | ~0.5–1 GB; one environment only | Server with staging + prod (optional lab meanwhile) |
| **cert-manager** | No public domain | Server with a domain |
| **SeaweedFS / S3** | Extra stateful component | Shared media across replicas; CNPG Barman backups |
| **Prometheus / Loki / Tempo / Grafana always on** | ~1.5–2.5 GB | Server (lab meanwhile) |
| **kube-prometheus-stack** | Heavy (operator + many components) | Server |
| **RabbitMQ / Keycloak operators** | Memory; simple charts suffice | Server, multi-node |
| **Second Angular app** | Extra dev server and pipeline | Separate admin deployment needed |
| **Staging environment** | No capacity | Server |
| Service mesh, Kafka, Dapr, Elasticsearch/OpenSearch, KEDA | Heavy / unnecessary at this scale | Server + real need |
| .NET Aspire AppHost (orchestration) | Overlaps with Docker Compose (mandated). We use only the **dashboard** | If local orchestration becomes painful |
| GraphQL, gRPC, Nx, Terraform/OpenTofu, Ansible, Longhorn, Vault | Not needed | See v0.1 |

## 5. License watch-list

| Component | What changed | Our response |
|---|---|---|
| MassTransit | v9 commercial; v8 maintenance ends end of 2026 | Wolverine |
| MediatR, AutoMapper | Commercial/dual license (2025) | No mediator; manual mapping |
| FluentAssertions | v8 commercial (2025) | Shouldly / AwesomeAssertions |
| MinIO | Community edition archived (2026) | Filesystem now; SeaweedFS/Garage later |
| Bitnami images and charts | Behind a paid subscription (2025) | Official images + our small charts; CNPG |
| Redis | 7.4 RSAL/SSPL; 8.0 added AGPLv3 | Redis 8 (AGPLv3) or Valkey |
| HashiCorp Vault / Terraform | BSL (2023) | SOPS; OpenBao / OpenTofu if needed |
| Duende IdentityServer | Commercial | Keycloak |
| SixLabors ImageSharp | Split license | NetVips / SkiaSharp if needed |
| Moq | SponsorLink (2023) | NSubstitute |

Every new dependency: OSI license, recent maintenance, noted in the PR; infrastructure-level ones need an ADR.

## 6. Version baseline (as of 2026-11-17)

| Component | Baseline | On the laptop now |
|---|---|---|
| .NET SDK / runtime | 10.0.x (LTS) | 10.0.115 ✅ |
| Angular / CLI | 22.x | CLI 22.1.5 ✅ |
| Node.js | 24 LTS | 24.19.0 ✅ |
| Docker Engine / Compose | Current | 29.9.3 / v5.7.1 ✅ |
| PostgreSQL | 18.x | (container) |
| RabbitMQ | 4.x | (container) |
| Redis / Valkey | 8.x | (container) |
| Keycloak | 26.x | (container) |
| k3d / K3s | Latest stable | Install in P7/P8 |
| Helm, kubectl, sops, age, mkcert, trivy, k6 | Latest stable | Install in P7/P8 |
| Ubuntu | 24.04 LTS | 24.04.5 ✅ |

Library versions are pinned centrally (`Directory.Packages.props`, `package-lock.json`) and updated by Dependabot.
