# DevOps and Monitoring

| | |
|---|---|
| **Status** | Draft v0.1, awaiting review |
| **Date** | 2026-11-10 |
| **Related** | [DOCKER_KUBERNETES_DESIGN.md](DOCKER_KUBERNETES_DESIGN.md), [SECURITY_DESIGN.md](SECURITY_DESIGN.md), [DEVELOPMENT_ROADMAP.md](DEVELOPMENT_ROADMAP.md) |

---

## 1. Principles

1. **Everything as code:** pipelines, infrastructure, dashboards, alerts and secrets (encrypted) are versioned in Git.
2. **CI builds and verifies; CD is pull-based (GitOps).** GitHub never holds cluster credentials. Argo CD inside the cluster pulls the desired state from Git.
3. **Build once, promote everywhere.** The image that passed staging is byte-for-byte what runs in production.
4. **Shift left:** formatting, analyzers, tests, vulnerability and secret scans run on every PR.
5. **Observable by default:** every service emits traces, metrics and structured logs through OpenTelemetry from its first commit.
6. **Alert on symptoms that matter to customers, with a runbook for each alert.**

## 2. Source control and branching

| Topic | Convention |
|---|---|
| Repository | Monorepo on GitHub (`ecommerce-platform`) |
| Branching | **Trunk-based**: short-lived feature branches (`feat/catalog-search`), PR into `main`, squash merge |
| Protection on `main` | Required status checks (affected pipelines green), linear history, no force-push, signed commits recommended. Solo developer: required checks, but no required approvals |
| Commits | **Conventional Commits** (`feat(ordering): add checkout preview`), which enables automated changelogs |
| PR template | What and why, screenshots for UI, migration SQL reviewed, new endpoints authorised, docs and ADR updated, observability added |
| Versioning | Deployed artifacts identified by **git SHA**. Milestone releases tagged `vX.Y.Z` with a generated changelog (release-please, optional) |
| Ownership | `CODEOWNERS` per folder (useful once there is more than one contributor) |

## 3. Continuous integration (GitHub Actions)

### 3.1 Pipeline overview

```mermaid
flowchart LR
    pr["Pull request"] --> detect["Detect changed paths"]
    detect --> be["Backend service pipelines<br/>(only affected services)"]
    detect --> fe["Frontend pipeline"]
    detect --> charts["Helm lint + kubeconform"]
    be --> gate{"All green?"}
    fe --> gate
    charts --> gate
    gate -->|"merge to main"| img["Build, scan, push images<br/>to Harbor (sha tag)"]
    img --> bump["Commit new image tags<br/>to staging values"]
    bump --> argo["Argo CD syncs staging"]
    argo --> e2e["Post-deploy smoke + E2E<br/>against staging"]
    e2e --> promote["Promotion PR to production<br/>(manual merge)"]
```

### 3.2 Workflows

| Workflow | Trigger | Responsibility |
|---|---|---|
| `_dotnet-service.yml` (reusable, `workflow_call`) | Called by per-service callers | Build, test, analyze, image, scan, push, bump |
| `svc-<name>.yml` (×11, thin callers) | `push`/`pull_request` with **path filters**: `backend/services/<name>/**`, `backend/building-blocks/**`, `backend/Directory.*.props`, `backend/services/*/src/*.Contracts/**` | Calls the reusable workflow with service inputs |
| `_angular-app.yml` (reusable) + `web-storefront.yml`, `web-admin.yml` | Path filter `frontend/**` | Lint, test, build, image |
| `architecture.yml` | Any backend change | Architecture tests + OpenAPI diff (oasdiff) + contract snapshot tests |
| `helm.yml` | `deploy/helm/**` | `helm lint`, `helm template` → `kubeconform` (schema validation), values schema check |
| `e2e.yml` | Nightly + PR label `e2e` + after staging deploy | Full-stack Playwright run (Compose in CI, or against staging) |
| `security-scan.yml` | Weekly + manual | Trivy filesystem scan, dependency audits, Semgrep/CodeQL, ZAP baseline against staging |
| `promote.yml` | Manual (`workflow_dispatch`) | Opens a PR that copies staging image tags (all or selected services) into production values |

### 3.3 Backend job stages (`_dotnet-service.yml`)

| Stage | Steps | Gate |
|---|---|---|
| Setup | Checkout, `actions/setup-dotnet` (from `global.json`), NuGet cache keyed on `packages.lock.json` | |
| Static checks | `dotnet format --verify-no-changes`; `dotnet build -c Release -warnaserror` (analyzers incl. security rules); Gitleaks | Fail on any warning or format issue |
| Unit tests | `dotnet test` (unit projects), coverlet coverage → ReportGenerator summary in the job summary | Fail on test failure; Domain + Application coverage ≥ 80% |
| Integration tests | `dotnet test` (integration projects) with **Testcontainers** (Docker is available on `ubuntu-latest` runners): real PostgreSQL, RabbitMQ, Redis | Fail on failure |
| Vulnerabilities | `dotnet list package --vulnerable --include-transitive` | Fail on High or Critical |
| Migration script | `dotnet ef migrations script --idempotent` → uploaded as an artifact for PR review | Informational |
| Image (main only) | Docker Buildx, GitHub Actions cache, build `api` and `migrations` targets, OCI labels | |
| Image scan | **Trivy** image scan; SBOM (CycloneDX) attached as an artifact | Fail on **fixable** High or Critical |
| Push (main only) | Log in to Harbor with a **robot account** (secret), push `sha-<sha>` and `main` tags | |
| Bump (main only) | Update `deploy/helm/values/<svc>/staging.yaml` `image.tag` with `yq`, commit as a bot (`[skip ci]`; `deploy/**` is excluded from service path filters) | |

Typical duration target: **< 8 minutes** per service on a PR (parallel jobs, caching, only affected services).

### 3.4 Frontend job stages (`_angular-app.yml`)

`npm ci` (cache) → `ng lint` → `ng test` (Vitest, coverage) → `ng build <app> --configuration production` (bundle budgets enforced) → `npm audit --omit=dev --audit-level=high` → (main) Docker build → Trivy → push → bump.

### 3.5 Dependency management

- **Dependabot** (`.github/dependabot.yml`): NuGet, npm, GitHub Actions, Docker base images; weekly; grouped (e.g. all OpenTelemetry packages together); auto-merge for patch updates when CI is green (optional).
- Central Package Management (`Directory.Packages.props`) means one version bump updates all services.
- New dependencies require a license check (TECHNOLOGY_DECISIONS.md §5) and are noted in the PR.

## 4. Container image management (Harbor)

| Topic | Configuration |
|---|---|
| Registry | **Harbor** (CNCF graduated, Apache 2.0), self-hosted at `registry.example.com` |
| Projects | `ecommerce` (private): all app images. `proxy-dockerhub`, `proxy-mcr` (**proxy-cache** projects): pull-through caches for base images, which avoid Docker Hub rate limits and keep builds reproducible |
| Accounts | Robot account `ci-push` (push to `ecommerce`); robot account `k3s-pull` (pull only, used by an `imagePullSecret` or K3s `registries.yaml`) |
| Tag immutability | Rule: `sha-*` tags are immutable |
| Retention | Keep the last 20 `sha-*` tags per repository plus everything referenced by production values; untagged artifacts garbage-collected weekly |
| Scanning | Trivy **scan on push**; project policy prevents pulling images with Critical vulnerabilities (optional, enabled in P10) |
| Signing | cosign signatures stored as OCI artifacts in Harbor (P11), verified by an admission policy |
| Fallback | If server resources are tight, **GHCR** (GitHub Container Registry) can be used. It is part of GitHub, which is already in the stack, but it is not self-hosted. Switching means changing only the registry URL in CI and values |

## 5. Continuous delivery (Argo CD, GitOps)

```mermaid
flowchart LR
    dev["Developer"] -->|"PR + merge"| gh["GitHub: main"]
    gh --> ci["GitHub Actions CI"]
    ci -->|"push sha-tag"| harbor[("Harbor")]
    ci -->|"commit image tag<br/>staging values"| gh
    argo["Argo CD<br/>(in cluster)"] -->|"poll / webhook"| gh
    argo -->|"apply Helm release"| k3s["K3s: ecommerce-staging"]
    k3s -->|"pull image"| harbor
    human["You"] -->|"merge promotion PR"| gh
    argo -->|"apply"| prod["K3s: ecommerce-prod"]
```

| Topic | Design |
|---|---|
| Structure | `deploy/argocd/`: an **app-of-apps** root Application → `platform` AppProject (operators, observability, cert-manager, Harbor, Keycloak) and `ecommerce` AppProject |
| App generation | **ApplicationSet** with a Git directory generator over `deploy/helm/values/*`: one Application per deployable per environment, using the generic chart + the env values file |
| Sync policy | Staging: automated sync + self-heal + prune. Production: automated sync **from the production values only** (which change only through reviewed promotion PRs). Self-heal on |
| Ordering | Sync waves: namespaces and CRDs (−3) → operators (−2) → data clusters, Keycloak (−1) → migration Jobs (PreSync hook) → apps (0) → ingress (1) |
| Secrets | KSOPS / helm-secrets plugin in the Argo CD repo-server decrypts SOPS files during rendering |
| Health | Argo CD health checks (including CNPG and RabbitMQ CRDs) gate "Synced/Healthy" status |
| Notifications | Argo CD Notifications → email / webhook on sync failure or degraded health |
| Rollback | `git revert` of the tag-bump commit (preferred: Git remains the truth), or Argo CD history rollback in an emergency followed by a Git revert |
| Access | Argo CD UI on `argocd.example.com`, VPN or IP-restricted; SSO via Keycloak (optional, P10) |

**Why Argo CD instead of `helm upgrade` from GitHub Actions:** the cluster API is never exposed to the internet, no kubeconfig lives in GitHub secrets, drift is detected and corrected automatically, and there is a visual history of what is deployed. The cost is one more component (~1 GB RAM).

## 6. Observability architecture

```mermaid
flowchart LR
    subgraph apps["Services: OpenTelemetry .NET SDK"]
        tr["traces"]
        me["metrics"]
        lo["logs"]
    end
    infra["Container stdout logs<br/>(Keycloak, RabbitMQ, Traefik, PG)"]
    col["OpenTelemetry Collector<br/>batch, k8sattributes, resource,<br/>redaction, tail sampling"]
    prom[("Prometheus")]
    loki[("Loki")]
    tempo[("Tempo")]
    scrape["Prometheus scrapes:<br/>node-exporter, kube-state-metrics,<br/>CNPG, RabbitMQ, Traefik, Keycloak"]
    am["Alertmanager"]
    graf["Grafana"]
    you(["You: email / ntfy push"])
    apps -->|"OTLP gRPC"| col
    infra -->|"filelog receiver"| col
    col -->|"OTLP metrics"| prom
    col -->|"OTLP logs"| loki
    col -->|"OTLP traces"| tempo
    scrape --> prom
    prom --> am --> you
    graf --> prom & loki & tempo
```

| Component | Role | Deployment |
|---|---|---|
| **OpenTelemetry .NET SDK** | Instrumentation for traces, metrics and logs | In every service via `BuildingBlocks.Web` |
| **OpenTelemetry Collector** (contrib distribution) | Single pipeline: receive OTLP, read node log files, enrich with Kubernetes metadata, redact, sample, export | DaemonSet (agent mode; on one node it is also the gateway) |
| **Prometheus** (with native OTLP ingestion) | Metrics storage, alert rules, recording rules | kube-prometheus-stack (includes Prometheus Operator, Alertmanager, node-exporter, kube-state-metrics, default K8s dashboards) |
| **Loki** (native OTLP ingestion) | Log storage and querying | Single-binary mode, filesystem storage |
| **Tempo** | Trace storage | Single-binary mode, local storage |
| **Grafana** | Dashboards, exploration, trace ↔ log ↔ metric correlation | Dashboards and datasources provisioned from Git |
| **Alertmanager** | Routing, grouping, silencing of alerts | Part of kube-prometheus-stack |
| Dev: **`grafana/otel-lgtm`** | All of the above in one container for local development | Docker Compose |

## 7. Telemetry design

### 7.1 Resource attributes (on every signal)

`service.name` (e.g. `ordering`), `service.version` (git SHA), `deployment.environment.name` (`dev`, `staging`, `prod`), plus `k8s.namespace.name`, `k8s.pod.name`, `k8s.node.name` added by the Collector.

### 7.2 Traces

| Source | Instrumentation |
|---|---|
| Incoming HTTP | ASP.NET Core |
| Outgoing HTTP | HttpClient (internal calls, Keycloak) |
| Database | Npgsql (`Npgsql.OpenTelemetry`): SQL statement text without parameter values |
| Messaging | Wolverine (publish, receive, handler spans; context propagated in message headers) |
| Cache | StackExchange.Redis instrumentation |
| Custom | `ActivitySource` per service for key business steps (`checkout.place-order`, `saga.step`) with low-cardinality attributes (`order.id` is allowed as a **span attribute**, never as a metric label) |

**Sampling:** dev 100%. Production uses parent-based head sampling at 100% (traffic is small), then **tail sampling** in the Collector: keep 100% of traces with errors or duration > 1 s, plus all `checkout` traces, and 20% of the rest. Health-check and metrics endpoints are filtered out.

### 7.3 Metrics

| Category | Metrics |
|---|---|
| HTTP (RED) | `http.server.request.duration` histogram (rate, errors, duration by route and status code), from built-in ASP.NET Core meters |
| Runtime | .NET runtime meter (GC, heap, thread pool, exceptions), process CPU and memory |
| Dependencies | HttpClient durations, Npgsql connection pool usage, Redis latency |
| Messaging | Messages published, received, failed and dead-lettered per message type; handler duration; **outbox pending count and oldest age** (custom gauge) |
| Business (custom `Meter` per service) | `ecommerce.orders.placed` (counter), `ecommerce.orders.confirmed` / `.cancelled{reason}`, `ecommerce.orders.revenue{currency}`, `ecommerce.checkout.saga.duration` (histogram), `ecommerce.payments.failed{failure_code}`, `ecommerce.inventory.reservation.failed`, `ecommerce.cart.items.added`, `ecommerce.notifications.sent{channel,status}` |
| Infrastructure | Node and pod CPU, memory, disk, network (node-exporter, kube-state-metrics, cAdvisor); PostgreSQL (CNPG exporter: connections, TPS, replication, WAL archive status, bloat); RabbitMQ (queue depth, consumers, unacked, publish and deliver rates); Traefik (edge request rates and codes); Keycloak (login success and failure) |

**Cardinality rules:** labels only from bounded sets (route template, status code, message type, reason enum). Never user IDs, order IDs, emails or raw URLs.

### 7.4 Logs

| Rule | Detail |
|---|---|
| API | `ILogger<T>` with **message templates** (`"Order {OrderId} confirmed in {ElapsedMs} ms"`), preferably via source-generated `LoggerMessage` methods for hot paths |
| Export | OpenTelemetry logging provider → OTLP → Loki. Console JSON formatter as a fallback for `kubectl logs` |
| Correlation | `TraceId` and `SpanId` attached automatically, so Grafana can jump from a log line to its trace and back |
| Levels | `Information`: business milestones (order placed or confirmed, payment failed); `Warning`: retries, degraded dependency, unexpected but handled; `Error`: unhandled exceptions, DLQ moves; `Debug`: off in production. EF Core command logs at `Warning` in production |
| Redaction | `Microsoft.Extensions.Compliance.Redaction` for classified PII fields; never log request or response bodies, tokens, passwords, payment tokens; SignalR `access_token` query string scrubbed; Collector `redaction`/`transform` processor as a second safety net |
| Loki labels | Low cardinality only: `service_name`, `namespace`, `level`, `environment`. `trace_id` stored as **structured metadata**, not a label |
| Retention | 14 days (prod), 3 days (staging) |

## 8. Dashboards (provisioned from `deploy/observability/dashboards/`)

| Dashboard | Panels |
|---|---|
| **Platform overview** | Per-service request rate, error ratio, p95 latency (RED); pod restarts; HPA replicas; SLO burn |
| **Service detail** (templated by `service`) | RED by route, dependency latency, DB pool, GC and thread pool, recent errors (Loki), slow traces (Tempo) |
| **Checkout and business KPIs** | Orders placed and confirmed per minute, confirmation ratio, cancellations by reason, saga duration p50/p95, payment failure codes, revenue per hour |
| **Messaging** | Queue depth per queue, publish and consume rates, DLQ depth, outbox backlog age, handler failures by message type |
| **PostgreSQL** | CNPG dashboard: connections, TPS, cache hit ratio, slow queries (from `pg_stat_statements`), WAL archiving and backup status, disk |
| **Kubernetes / node** | kube-prometheus-stack defaults: node CPU, memory, disk, network; pod resources vs requests |
| **Edge and security** | Traefik requests by host and status, 401/403/429 rates, Keycloak login failures, certificate expiry |

## 9. Alerting

Alert rules live in `deploy/observability/alerts/` (PrometheusRule CRDs). Each alert has a **severity**, a **summary**, and a **`runbook_url`** pointing to `docs/runbooks/`.

| Alert | Condition (for ≥ duration) | Severity |
|---|---|---|
| `HighErrorRate` | 5xx ratio > 2% per service (5 min) | critical |
| `HighLatency` | p95 > 1 s on public routes (10 min) | warning |
| `CheckoutConfirmationDrop` | Confirmed / placed < 80% excluding declines (15 min) | critical |
| `SagaStuck` | Sagas older than 15 min in a non-final state > 0 | critical |
| `DeadLetterMessages` | Any DLQ depth > 0 (1 min) | critical |
| `OutboxBacklog` | Oldest pending outbox message > 60 s (5 min) | warning |
| `QueueBacklogGrowing` | Queue depth increasing for 10 min and > 100 | warning |
| `PodCrashLooping` | Restarts > 3 in 15 min | critical |
| `ServiceNotReady` | Ready replicas < desired (10 min) | warning |
| `PostgresDown` / `BackupFailed` / `WALArchiveFailing` | CNPG metrics | critical |
| `DiskAlmostFull` | Node or PVC disk > 80% (warning) / 90% (critical) | warning / critical |
| `CertificateExpiringSoon` | cert-manager certificate < 14 days | warning |
| `LoginFailureSpike` | Keycloak login failures > 5× baseline (10 min) | warning |
| `LateSuccessRefund` | Any refund issued for a payment that succeeded after timeout (1 h window) | warning |
| `Watchdog` | Always firing (proves the alert pipeline works; external dead-man's switch) | none |

**Routing:** critical → email + **ntfy** push notification (self-hosted, Apache 2.0) or a chat webhook; warning → email digest. Alerts are grouped by service and inhibited during planned maintenance (silences).

**External uptime check:** in-cluster monitoring cannot report that the whole server is down. An **Uptime Kuma** (MIT) instance on a *different* machine (home server or Raspberry Pi) probes `https://shop.example.com/` and the `Watchdog` heartbeat.

## 10. Service level objectives

| SLO | Indicator | Target (30-day window) |
|---|---|---|
| Storefront API availability | Non-5xx ratio on `/api/v1/products*`, `/categories*` | 99.5% |
| Catalog latency | p95 of catalog GETs | ≤ 300 ms for 99% of 5-minute windows |
| Checkout success | Orders reaching a final state within 60 s / orders placed | 99% |
| Notification delivery | Transactional emails sent within 5 min / total | 99% |

SLO recording rules and multi-window burn-rate alerts are generated with **Sloth** or **Pyrra** (both Apache 2.0) in P10. The error budget informs whether to ship features or fix reliability.

## 11. Backups and disaster recovery (operations)

| Item | Schedule | Verification |
|---|---|---|
| PostgreSQL base backup (CNPG Barman plugin) | Daily 02:00 | `BackupFailed` alert; backup age metric |
| WAL archiving | Continuous (`archive_timeout` 5 min) | `WALArchiveFailing` alert |
| Logical dumps (`pg_dump` per DB) | Daily 03:00 | CronJob success metric |
| Off-host copy (`rclone sync` → second machine / external disk, encrypted with rclone crypt) | Daily 04:00 | Job success + size-delta check |
| SeaweedFS product images → off-host | Daily | Same |
| Restore drill (PITR into a scratch cluster + smoke tests) | Quarterly | Record actual RTO/RPO in `docs/runbooks/restore-log.md` |
| Git (code, config, dashboards, encrypted secrets) | Continuous (GitHub) + periodic local mirror | n/a |
| age private key | Offline copy | Checked in each restore drill |

## 12. Runbooks (`docs/runbooks/`)

| Runbook | Covers |
|---|---|
| `local-setup.md` | Fresh clone to running stack |
| `server-bootstrap.md` | Ubuntu hardening, K3s install, Argo CD bootstrap |
| `deploy-and-rollback.md` | Promotion PRs, emergency rollback |
| `replay-dead-letters.md` | Inspect, fix, replay DLQ messages safely |
| `stuck-saga.md` | Diagnose and resolve sagas past timeout |
| `rebuild-replica.md` | Rebuild product snapshots, availability, ratings, recipients |
| `restore-database.md` | PITR and single-DB logical restore |
| `rotate-secrets.md` | DB passwords, client secrets, Harbor robot tokens, age key |
| `incident-template.md` | Timeline, impact, root cause, actions (blameless) |
| One per alert | Linked via `runbook_url` |

## 13. Developer experience

| Aid | Purpose |
|---|---|
| `scripts/bootstrap.sh` | Checks prerequisites (Docker, .NET SDK, Node), copies `.env`, starts infra, seeds data |
| `scripts/add-migration.sh <svc> <Name>` | Consistent migration creation |
| `scripts/seed-data` | Demo catalog (≈ 200 products), stock, coupons, Keycloak test users |
| `.http` files per service | Ready-made requests for IDE HTTP clients (VS Code REST Client, Rider, Visual Studio) |
| Local Grafana (otel-lgtm) | See traces of what you just did in the UI, from P3 |
| `make`-style task runner (`justfile` optional) | Short commands: `just up`, `just test catalog`, `just e2e` |
