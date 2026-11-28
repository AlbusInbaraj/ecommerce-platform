# Technology Decisions

| | |
|---|---|
| **Status** | Draft v0.1, awaiting review |
| **Date** | 2026-11-10 |
| **Related** | All design documents. Each decision below becomes an ADR in `docs/adr/` during P0 |

---

## 1. How decisions are made and recorded

A technology is adopted only if it meets **all** of these criteria:

1. **It solves a stated requirement**, not "it would be nice to learn". (Learning value is a tie-breaker, not a justification.)
2. **OSI-approved open-source license**, free for production use, with no feature gating that we depend on.
3. **Actively maintained** (recent releases, responsive maintainers, no announced end-of-life within the project horizon).
4. **Self-hostable** on a single Linux server with reasonable resources.
5. **It replaces more complexity than it adds.**

ADR template (`docs/adr/NNNN-title.md`): *Context → Decision → Alternatives considered → Consequences → Revisit when*. ADRs are immutable once accepted; changes create a new ADR that supersedes the old one.

## 2. Decision summary

| ID | Area | Decision | License | Main alternatives |
|---|---|---|---|---|
| TD-01 | Backend runtime | **.NET 10 LTS**, C# | MIT | .NET 11 (STS) |
| TD-02 | API style | **ASP.NET Core Minimal APIs** + endpoint groups | MIT | MVC controllers |
| TD-03 | Service internals | **Clean Architecture + CQRS-lite, no mediator library** | (none) | MediatR, Wolverine-as-mediator |
| TD-04 | Data access | **EF Core 10 + Npgsql** | MIT / PostgreSQL | Dapper, Marten |
| TD-05 | Database | **PostgreSQL 18**, DB-per-service on a shared cluster | PostgreSQL | One cluster per service |
| TD-06 | Message broker | **RabbitMQ 4** with quorum queues | MPL 2.0 | Kafka, NATS |
| TD-07 | Messaging framework | **Wolverine** | MIT | MassTransit v8/v9, Rebus, raw client |
| TD-08 | Cache | **Redis 8** via .NET **HybridCache** | AGPLv3 (tri-licensed) | Valkey (BSD), in-memory only |
| TD-09 | Identity | **Keycloak 26** | Apache 2.0 | Duende IdentityServer, Authentik, Zitadel |
| TD-10 | Gateway / ingress | **YARP** gateway + **Traefik** ingress | MIT / MIT | Traefik only, Ocelot, Kong, APISIX |
| TD-11 | Frontend | **Angular 22** standalone + signals + zoneless, **Angular Material 3** | MIT | PrimeNG, Tailwind-only |
| TD-12 | SPA auth library | **angular-auth-oidc-client** | MIT | keycloak-angular, angular-oauth2-oidc |
| TD-13 | Frontend state | **Signals + NgRx SignalStore** | MIT | NgRx Store, services only |
| TD-14 | Search | **PostgreSQL full-text search + pg_trgm** | PostgreSQL | OpenSearch, Meilisearch |
| TD-15 | Object storage | **SeaweedFS** (S3 API) | Apache 2.0 | MinIO (archived), Garage, RustFS, Ceph RGW |
| TD-16 | Kubernetes | **K3s** | Apache 2.0 | kubeadm, MicroK8s, RKE2 |
| TD-17 | Packaging | **Helm**, one generic chart | Apache 2.0 | Kustomize, per-service charts |
| TD-18 | Stateful infra on K8s | **Operators**: CloudNativePG, RabbitMQ Cluster Operator, Keycloak Operator | Apache 2.0 / MPL 2.0 / Apache 2.0 | Bitnami charts (now paid) |
| TD-19 | Container registry | **Harbor** | Apache 2.0 | Zot, CNCF Distribution, GHCR |
| TD-20 | CI / CD | **GitHub Actions** (CI) + **Argo CD** (GitOps CD) | n/a / Apache 2.0 | Flux, push-based Helm from CI |
| TD-21 | Secrets | **SOPS + age** → K8s Secrets (encrypted at rest) | MPL 2.0 / BSD-3 | Sealed Secrets, OpenBao + ESO, Vault (BSL) |
| TD-22 | TLS | **cert-manager + Let's Encrypt** | Apache 2.0 | Traefik built-in ACME |
| TD-23 | Observability | **OpenTelemetry → Prometheus, Loki, Tempo → Grafana** | Apache 2.0 / AGPLv3 | ELK/OpenSearch, Jaeger |
| TD-24 | Testing | **xUnit v3, Shouldly, NSubstitute, Testcontainers, Verify, NetArchTest, Vitest, Playwright, k6** | MIT / Apache / BSD / AGPL (k6) | FluentAssertions v8 (commercial), Moq, Karma |
| TD-25 | Email | **MailKit** + **Fluid** templates; **Mailpit** in dev | MIT | SmtpClient (obsolete), Razor templates |
| TD-26 | Repository | **Monorepo** | n/a | Polyrepo |
| TD-27 | API docs | **Microsoft.AspNetCore.OpenApi** + **Scalar** UI | MIT | Swashbuckle, NSwag |
| TD-28 | Object mapping | **Hand-written mapping** (Mapperly allowed) | n/a / Apache 2.0 | AutoMapper (commercial) |
| TD-29 | Validation | **FluentValidation** | Apache 2.0 | DataAnnotations / .NET 10 minimal-API validation |
| TD-30 | Base images | **Ubuntu chiseled .NET images**, nginx-unprivileged | MIT / BSD-2 | Alpine, distroless |

## 3. Decision records

### TD-01: .NET 10 LTS
- **Decision:** target `net10.0` (Long Term Support, released November 2025, supported to November 2028). Pin the SDK in `global.json`.
- **Why:** LTS gives the project a 3-year stable base. .NET 11 (Standard Term Support) is releasing around now and would need an upgrade within 18 months.
- **Revisit when:** .NET 12 LTS ships (November 2027). Upgrading LTS → LTS is a planned P11-style task.

### TD-02: Minimal APIs
- **Decision:** Minimal APIs organised by feature in endpoint-group classes, with endpoint filters for validation.
- **Why:** Microsoft's recommended direction, less ceremony, better performance, first-class OpenAPI and validation support in .NET 10, and a natural fit for vertical slices.
- **Trade-off:** Controllers have more tutorials. Mitigated by a consistent pattern in the service template.

### TD-03: Clean Architecture + CQRS-lite, no mediator library
- **Decision:** four layers per service. Commands go through aggregates and repositories; queries go through read-only projections. Handlers are invoked directly through small DI-registered interfaces; cross-cutting concerns live in endpoint filters and decorators.
- **Why:** keeps the domain independent and testable. A mediator adds indirection without solving a problem we have. **MediatR moved to a commercial/dual license in 2025.**
- **Trade-off:** slightly more explicit wiring; decorators replace pipeline behaviours.

### TD-04: EF Core + Npgsql
- **Decision:** EF Core 10 for writes and most reads; raw SQL through EF (`SqlQuery`/`FromSql`) for complex search. `EFCore.NamingConventions` for snake_case.
- **Why:** migrations, change tracking, owned types, `xmin` concurrency and first-class PostgreSQL support (Npgsql provider). Wolverine's outbox integrates with EF Core transactions.
- **Alternatives:** Dapper (no migrations, more hand-written SQL; can be added for hot read paths if profiling demands it); Marten (document store, changes the data model).

### TD-05: PostgreSQL 18, database-per-service on a shared cluster
- **Decision:** one CNPG cluster per environment hosting one database and one role per service; staging separate.
- **Why:** true data ownership via credentials, at a fraction of the resource cost of 11 clusters. Moving a service to its own cluster later changes only its connection string.
- **Revisit when:** one service's load or maintenance needs differ (e.g. Ordering needs dedicated I/O).

### TD-06: RabbitMQ 4
- **Decision:** RabbitMQ with quorum queues, topic exchanges for events, direct exchanges for commands, DLX per queue, vhosts per environment.
- **Why:** mandated by the stack, and the right fit: routing flexibility, per-message acks, mature tooling, low resource usage.
- **Not Kafka:** we need task and command semantics with per-message retries, not a replayable event log. Kafka would add operational weight without benefit at this scale.

### TD-07: Wolverine for messaging (key decision, see decision D3)
- **Context:** MassTransit, the most common .NET choice, released **v9 under a commercial license**; **v8 (Apache 2.0) receives official maintenance only until the end of 2026**. The project must stay open source and maintained.
- **Decision:** **Wolverine** (MIT, JasperFx) for the RabbitMQ transport, transactional outbox and inbox with EF Core on PostgreSQL, retry and dead-letter policies, scheduled messages, sagas and OpenTelemetry. Application code depends only on our ports (`IIntegrationEventPublisher`, `ICommandSender`).
- **Alternatives:**
  - *MassTransit v8:* best-documented, but nearing end of maintenance. The community fork (OpenTransit) is young.
  - *Rebus* (MIT): solid, smaller feature set for EF Core + PostgreSQL outbox scenarios.
  - *Raw `RabbitMQ.Client` + hand-written outbox, inbox, retries and saga:* maximum learning, but weeks of plumbing and subtle bugs.
- **Risk control:** P3 spike S4 validates every required pattern before rollout. If Wolverine fails, the ports confine the change to Infrastructure.
- **Revisit when:** the spike fails, or Wolverine's licensing or maintenance changes.

### TD-08: Redis 8 via HybridCache
- **Decision:** Redis 8 (whose open-source distribution is available under **AGPLv3**) as the L2 cache through `Microsoft.Extensions.Caching.Hybrid`, and as the SignalR backplane.
- **Why:** mandated by the stack. HybridCache adds L1 + L2, stampede protection and a simple API.
- **License note:** Redis 7.4 moved to RSAL/SSPL (not open source); **Redis 8 added AGPLv3**. Running it unmodified as a service is fine. **Valkey** (Linux Foundation, BSD-3) is a protocol-compatible drop-in if you prefer a permissive license; client code is identical (StackExchange.Redis).

### TD-09: Keycloak
- **Decision:** Keycloak for OIDC/OAuth 2.0, user management, MFA and brute-force protection, with realm configuration as code.
- **Why:** mature, open source (Apache 2.0, CNCF incubating), feature-complete, with an operator for Kubernetes. Writing our own identity service is high-risk and low-value.
- **Alternatives:** Duende IdentityServer (commercial license); Authentik, Zitadel (good, less common in .NET enterprise contexts).
- **Trade-off:** Java service with ~1 GB RAM; theming requires FreeMarker/CSS.

### TD-10: YARP gateway behind Traefik
- **Decision:** Traefik (bundled with K3s) for edge TLS and host routing; YARP for the application gateway.
- **Why YARP too:** identical routing in Compose and Kubernetes, JWT-aware rate limiting and policies, .NET-native extension, and the ready place for a future BFF. Ocelot is less actively maintained; Kong and APISIX add heavier infrastructure.
- **Trade-off:** one extra hop (~1 ms). Acceptable.
- **Revisit when:** the gateway becomes a bottleneck, or the Gateway API + Traefik middlewares make YARP redundant.

### TD-11: Angular 22 + Angular Material 3
- **Decision:** current Angular major (v22, released mid-2026; Angular now ships one major per year), standalone components, signals, zoneless change detection, Signal Forms, `httpResource`; Angular Material 3 + CDK for UI.
- **Why:** mandated framework; Material is the official, accessible component library with M3 theming.
- **Alternatives:** PrimeNG (richer widgets, heavier theming churn); Tailwind (utility CSS, no components).

### TD-12: angular-auth-oidc-client
- **Decision:** standards-based OIDC client with PKCE and refresh-token rotation.
- **Why:** OpenID-certified, provider-agnostic (not tied to keycloak-js), actively maintained, and supports the configuration we need.

### TD-13: Signals + NgRx SignalStore
- **Decision:** component signals and resources for local and server state; SignalStore for shared client state (cart, checkout, notifications, admin tables).
- **Why:** idiomatic in modern Angular, minimal boilerplate. Classic Redux-style NgRx Store would be overkill.

### TD-14: PostgreSQL full-text search
- **Decision:** weighted `tsvector` + GIN, `pg_trgm` for fuzzy and autocomplete, indexed filters, cached facets.
- **Why:** no extra infrastructure, transactional consistency with the catalog, adequate for thousands of products.
- **Revisit when:** relevance tuning or facet performance becomes a product problem → add OpenSearch (Apache 2.0) or Meilisearch (MIT) as a Search service fed by Catalog events.

### TD-15: SeaweedFS (S3 API) instead of MinIO
- **Context:** MinIO was suggested in the brief. Its community edition **stopped publishing binaries and images in late 2025 and was archived in early 2026**. It is no longer a maintained open-source option.
- **Decision:** **SeaweedFS** (Apache 2.0): S3-compatible, actively maintained, single-binary mode for development and a Helm chart for Kubernetes.
- **Portability:** all code uses the S3 API (`AWSSDK.S3`, path-style). **Garage** (AGPLv3, very lightweight), **RustFS** (Apache 2.0, newer) or **Ceph RGW** (heavy) can replace it through configuration.
- **Validated by:** P2 spike S2.

### TD-16: K3s
- **Decision:** K3s for single-node production and k3d for local Kubernetes learning.
- **Why:** CNCF-conformant, minimal footprint, batteries included (Traefik, local-path storage, metrics-server, network-policy controller), with a simple path to a 3-node HA setup.

### TD-17: Helm with one generic chart
- **Decision:** a generic `dotnet-service` chart (plus `web-app`) with a values schema; per-service values per environment.
- **Why:** 11 near-identical charts would drift. Helm is mandated by the stack and integrates with Argo CD.
- **Alternative:** Kustomize (good for overlays, weaker for generating many similar services).

### TD-18: Operators for stateful infrastructure
- **Context:** Bitnami's free container images and Helm charts, previously the default way to run PostgreSQL, RabbitMQ and Redis on Kubernetes, **moved behind a paid subscription in 2025**.
- **Decision:** **CloudNativePG** (PostgreSQL, CNCF), **RabbitMQ Cluster Operator + Messaging Topology Operator** (from the RabbitMQ team), **Keycloak Operator** (official); a minimal own manifest for Redis (pure cache).
- **Why:** upstream-maintained, declarative day-2 operations (backups, failover, upgrades, users as CRDs).

### TD-19: Harbor registry
- **Decision:** self-hosted Harbor: private projects, robot accounts, Trivy scanning, immutable tags, retention, and proxy caches for Docker Hub and MCR.
- **Alternatives:** **Zot** (CNCF sandbox, much lighter, fewer features: a good choice if RAM is tight); CNCF Distribution (bare registry); **GHCR** (part of GitHub, simplest, but not self-hosted; acceptable fallback).
- **Trade-off:** Harbor needs ~2 GB RAM and a public endpoint for CI pushes.

### TD-20: GitHub Actions + Argo CD
- **Decision:** GitHub Actions builds, tests, scans and pushes images, and commits image tags to Git. Argo CD in the cluster pulls and applies.
- **Why:** the Kubernetes API is never exposed, no cluster credentials live in GitHub, drift is detected and repaired, and history is visible.
- **Alternative:** Flux (equally valid, CLI-first; Argo CD's UI is more helpful while learning).

### TD-21: SOPS + age for secrets
- **Decision:** secrets encrypted in Git with SOPS + age, decrypted by Argo CD (KSOPS/helm-secrets) into native Secrets; K3s encrypts Secrets at rest.
- **Why:** GitOps-compatible, simple, no extra server.
- **Not Vault:** HashiCorp Vault moved to the BSL license (not open source). **OpenBao** (MPL 2.0 fork) + External Secrets Operator is the upgrade path if dynamic secrets are needed.
- **Alternative:** Sealed Secrets (also fine; SOPS chosen because it is independent of the cluster key and diff-friendly).

### TD-22: cert-manager + Let's Encrypt
- **Decision:** cert-manager issues and renews certificates for all ingress hosts.
- **Why:** standard, observable (certificate metrics), works with the Gateway API too. Traefik's built-in ACME is simpler but harder to observe and scale.

### TD-23: OpenTelemetry + Prometheus, Loki, Tempo + Grafana
- **Decision:** OpenTelemetry SDK in every service → OpenTelemetry Collector → Prometheus (metrics), Loki (logs), Tempo (traces) → Grafana; Alertmanager; `grafana/otel-lgtm` for local development.
- **Why:** vendor-neutral instrumentation (OpenTelemetry), one UI with trace ↔ log ↔ metric correlation, modest resource needs. All open source (Grafana, Loki and Tempo are AGPLv3, which is fine for unmodified self-hosting).
- **Not ELK / OpenSearch for logs:** much heavier on RAM and disk. **Not Jaeger:** fine, but Tempo integrates more tightly with Grafana and Loki.
- **Collector vs Grafana Alloy:** the upstream OTel Collector keeps us vendor-neutral. Alloy is a valid alternative.

### TD-24: Testing stack
- **Decision:** xUnit v3; **Shouldly** for assertions; NSubstitute for test doubles; Testcontainers for real dependencies; Respawn for DB resets; Bogus for data; **Verify** for snapshot (contract) tests; NetArchTest for architecture rules; Vitest + Angular Testing Library for frontend; Playwright for E2E; k6 for load.
- **Avoided:** **FluentAssertions v8+ (commercial license since 2025)**. AwesomeAssertions, a community fork under Apache 2.0, is acceptable if you prefer that API. **Moq** is avoided after its 2023 SponsorLink incident; NSubstitute is equivalent. **Karma** is deprecated by Angular.

### TD-25: Email
- **Decision:** MailKit (SMTP), Fluid (Liquid templates) for HTML and text bodies, Mailpit in development to capture and inspect mail (with an API for E2E assertions).
- **Why:** `System.Net.Mail.SmtpClient` is marked obsolete for new development; MailKit is the recommended replacement. Liquid templates are editable without recompiling.

### TD-26: Monorepo
- **Decision:** single repository with path-filtered pipelines.
- **Why:** one developer; atomic cross-service changes (contract + producer + consumer + frontend); one place for docs and deployment config.
- **Trade-off:** risk of hidden coupling. Mitigated by architecture tests (only `*.Contracts` may be referenced across services), per-service pipelines, images and Helm values.
- **Revisit when:** separate teams own separate services.

### TD-27: OpenAPI with Scalar
- **Decision:** the built-in `Microsoft.AspNetCore.OpenApi` document generator (OpenAPI 3.1), Scalar for the interactive UI (dev and staging), oasdiff in CI.
- **Why:** first-party generator since .NET 9, no extra generator dependency. Scalar is a modern MIT UI. Swagger UI remains a drop-in option if preferred (same document).

### TD-28: No AutoMapper
- **Decision:** explicit `ToDto()` mapping methods. Mapperly (source generator, Apache 2.0) is allowed if mapping volume grows.
- **Why:** explicit code is easier to debug and refactor. **AutoMapper moved to a commercial/dual license in 2025.**

### TD-29: FluentValidation
- **Decision:** FluentValidation validators in the Application layer, executed by an endpoint filter.
- **Why:** expressive rules, testable, works for commands consumed from messages too (not only HTTP).

### TD-30: Chiseled base images
- **Decision:** `aspnet:10.0-noble-chiseled-extra` for services, `runtime-deps:10.0-noble-chiseled` for migration bundles, `nginx-unprivileged` for SPAs.
- **Why:** no shell or package manager (smaller attack surface), non-root by default, small size, Microsoft-maintained.
- **Trade-off:** no shell for debugging. Use `kubectl debug` with an ephemeral debug container instead.

## 4. Tools deliberately not adopted (for now)

| Tool | Why not | Would reconsider when |
|---|---|---|
| Service mesh (Istio, Linkerd) | Single node; mTLS and traffic policies are not yet needed; adds complexity | Multi-node / zero-trust requirements (Linkerd in P11) |
| Kafka | RabbitMQ fits command and event semantics at this scale | Event sourcing / stream processing / very high throughput |
| Dapr | Overlaps with Wolverine + YARP; another runtime to learn | Polyglot services |
| .NET Aspire | Excellent local orchestration, but overlaps with the mandated Docker Compose | If local dev ergonomics become painful (Aspire can coexist) |
| Elasticsearch / OpenSearch | Heavy; PostgreSQL FTS suffices | TD-14 trigger |
| GraphQL | REST mandated; BFF-style aggregation not needed in v1 | Many client-specific aggregations |
| gRPC (internal) | REST mandated; only 3 internal call types | High-volume internal calls |
| Nx | Angular CLI workspace is enough for 2 apps | Many apps or libraries, build caching needs |
| Terraform / OpenTofu | Single pre-provisioned server; Kubernetes state is GitOps | Multiple servers or cloud resources (OpenTofu, MPL 2.0) |
| Ansible | Server bootstrap is a short, documented script | More than one server to configure (then adopt) |
| Longhorn | Single node: local-path is enough | Multi-node (P11) |
| Vault | BSL license | (OpenBao instead) |
| Elsa / workflow engines | One saga does not justify a workflow engine | Many long-running business processes |

## 5. License watch-list

Licensing changed for several popular tools in 2023–2026. Check this list, and the license of any **new** dependency, at every phase start.

| Component | What changed | Our response |
|---|---|---|
| **MassTransit** | v9 commercial (2026); v8 official maintenance ends end of 2026 | Wolverine (TD-07) |
| **MediatR**, **AutoMapper** | Moved to commercial/dual licensing (2025) | No mediator (TD-03); manual mapping (TD-28) |
| **FluentAssertions** | v8 under a commercial license (2025) | Shouldly / AwesomeAssertions (TD-24) |
| **MinIO** | Community edition: no more binaries and images (2025), repository archived (2026) | SeaweedFS behind the S3 API (TD-15) |
| **Bitnami** images and charts | Moved behind a paid subscription (2025) | Upstream operators and official images (TD-18) |
| **Redis** | 7.4: RSAL/SSPL; 8.0: AGPLv3 added | Redis 8 under AGPLv3, or Valkey (TD-08) |
| **HashiCorp Vault / Terraform** | BSL 1.1 (2023) | SOPS now; OpenBao / OpenTofu if needed |
| **Duende IdentityServer** | Commercial | Keycloak (TD-09) |
| **SixLabors ImageSharp** | Split license (commercial above a revenue threshold) | NetVips or SkiaSharp if image processing is needed |
| **Moq** | SponsorLink controversy (2023) | NSubstitute |

**Rule:** any new dependency requires (1) an OSI-approved license allowing production use, (2) recent maintenance activity, and (3) a line in the PR description. Large or infrastructural dependencies require an ADR.

## 6. Version baseline (as of 2026-11-10; verify exact patch versions at P0)

| Component | Baseline |
|---|---|
| .NET SDK / runtime | 10.0.x (LTS) |
| Angular / Angular Material | 22.x |
| Node.js (build and SSR) | 24 LTS |
| PostgreSQL | 18.x |
| RabbitMQ | 4.x |
| Redis | 8.x (or Valkey 8.x+) |
| Keycloak | 26.x |
| K3s | Latest stable channel |
| Traefik | v3 (bundled with K3s) |
| Helm | Latest stable (charts use `apiVersion: v2`) |
| Argo CD | 3.x |
| Harbor | 2.x |
| CloudNativePG | Latest stable (Barman Cloud plugin for backups) |
| OpenTelemetry Collector (contrib) | Latest stable |
| Prometheus / Loki / Tempo / Grafana | Latest stable majors (Prometheus 3.x, Loki 3.x) |
| Ubuntu Server | 24.04 LTS or 26.04 LTS |

Library versions are pinned centrally (`Directory.Packages.props`, `package-lock.json`) and updated through Dependabot PRs.
