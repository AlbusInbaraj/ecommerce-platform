# DevOps and Monitoring

| | |
|---|---|
| **Status** | Draft v0.2 (laptop-scale edition), awaiting review |
| **Date** | 2026-11-17 |
| **Related** | [DOCKER_KUBERNETES_DESIGN.md](DOCKER_KUBERNETES_DESIGN.md), [SECURITY_DESIGN.md](SECURITY_DESIGN.md), [DEVELOPMENT_ROADMAP.md](DEVELOPMENT_ROADMAP.md) |

---

## 1. Principles

1. **Everything as code:** pipelines, charts, dashboards, alerts, encrypted secrets.
2. **CI does the heavy lifting.** GitHub-hosted runners have more cores than the laptop: they run full builds, all tests, image builds, scans, full-stack E2E and an ephemeral Kubernetes deployment.
3. **The laptop runs what you are working on**, plus a deploy script for the local k3d cluster.
4. **Build once:** CI images are the ones you can pull into k3d (GHCR); local builds are for fast iteration.
5. **Observable by default** (OpenTelemetry in every service), with a **cheap default** (Aspire Dashboard) and an **on-demand lab** (Prometheus, Grafana, Loki) for learning production-style monitoring.

## 2. Source control

| Topic | Convention |
|---|---|
| Repository | Monorepo on GitHub; **public recommended** (decision D10): unlimited Actions minutes and 4-vCPU / 16 GB runners for public repos, versus 2,000 min/month on 2-vCPU runners for private repos on the free plan |
| Branching | Trunk-based, short-lived branches, squash merge |
| `main` protection | Required checks, linear history, no force-push |
| Commits | Conventional Commits |
| Versioning | Git SHA for images; milestone tags `vX.Y.Z` |

## 3. CI pipelines (GitHub Actions)

### 3.1 Overview

```mermaid
flowchart LR
    pr["Pull request"] --> detect["Path filters"]
    detect --> be["Affected service pipelines<br/>build, unit + integration tests,<br/>analyzers, vuln check"]
    detect --> fe["Web pipeline<br/>lint, Vitest, prod build"]
    detect --> arch["Architecture + contract tests,<br/>oasdiff, helm lint"]
    be & fe & arch --> gate{"All green?"}
    gate -->|"merge to main"| img["Build images, Trivy scan,<br/>push to GHCR"]
    img --> smoke["k8s-smoke: ephemeral k3d,<br/>helm install, smoke tests"]
    img --> e2e["E2E: Compose stack +<br/>Playwright (nightly + label)"]
```

### 3.2 Workflows

| Workflow | Trigger | Responsibility |
|---|---|---|
| `_dotnet-service.yml` (reusable) | Called by callers | Build, test, analyze; on `main`: image, scan, push |
| `svc-gateway.yml`, `svc-catalog.yml`, `svc-customer.yml`, `svc-ordering.yml`, `svc-payment.yml`, `svc-notification.yml` | Path filters: `backend/services/<name>/**`, `backend/building-blocks/**`, `backend/contracts/**`, `backend/Directory.*.props` | Thin callers (6 instead of 11) |
| `web.yml` | `frontend/**` | Lint, Vitest, production build (bundle budgets), image |
| `architecture.yml` | Any backend change | Architecture tests (layers, **modules**, services), Verify contract snapshots, oasdiff |
| `helm.yml` | `deploy/helm/**` | `helm lint`, `helm template` + kubeconform |
| `k8s-smoke.yml` | After images are pushed on `main`; manual | Create k3d on the runner, install CNPG + `platform` + apps (`ci.yaml` values), wait for Ready, run API smoke tests (health, login with a test user, browse, place order with `pm_mock_success`), then tear down |
| `e2e.yml` | Nightly, PR label `e2e`, manual | `docker compose up --wait` (infra + apps from GHCR images), seed, Playwright full suite (Chromium), upload report and traces |
| `security-scan.yml` | Weekly, manual | Trivy filesystem, dependency audits, Semgrep/CodeQL, **ZAP baseline against the Compose stack on the runner** |

### 3.3 Backend job stages

| Stage | Steps | Gate |
|---|---|---|
| Setup | setup-dotnet (`global.json`), NuGet cache | n/a |
| Static | `dotnet format --verify-no-changes`, `dotnet build -warnaserror`, Gitleaks | Any warning fails |
| Unit tests | `dotnet test --filter Category=Unit`, coverage summary | Domain + Application ≥ 80% |
| Integration tests | `dotnet test --filter Category=Integration` with Testcontainers | Must pass |
| Vulnerabilities | `dotnet list package --vulnerable --include-transitive` | High / Critical fails |
| Migration script | Idempotent SQL artifact for review | Informational |
| Image (main) | Buildx with GHA cache, `api` + `migrations` targets | n/a |
| Scan (main) | Trivy + CycloneDX SBOM | Fixable High / Critical fails |
| Push (main) | `ghcr.io/<owner>/ecommerce-<svc>:sha-<sha>` using `GITHUB_TOKEN` (`packages: write`) | n/a |

Target: ≤ 10 min per service pipeline.

### 3.4 Dependency management

Dependabot (NuGet, npm, Actions, Docker), weekly and grouped; Central Package Management; a license check for every new dependency (TECHNOLOGY_DECISIONS.md §5).

## 4. Delivery: images and deployment

| Topic | v0.2 design |
|---|---|
| Registry (CI) | **GHCR** (part of GitHub, which is already required). Images are public if the repo is public; otherwise private with `imagePullSecrets` in k3d |
| Registry (laptop) | **k3d local registry** for images you build locally (`scripts/build-images.sh --push-local`) |
| Deploy to laptop k3d | `scripts/deploy-local.sh [--from-ghcr <sha>]`: decrypts SOPS secrets, installs or upgrades CNPG, `platform`, then apps with `helm upgrade --install --wait --atomic` |
| Rollback | `helm rollback <release> <revision>` |
| CI Kubernetes validation | `k8s-smoke.yml` (ephemeral k3d) on every merge to `main` |
| GitOps (optional lab, P9) | **Argo CD minimal install** in k3d watching the GitHub repo (outbound only, works from a laptop), syncing `deploy/helm/values/*`; run while learning GitOps, then uninstall to free ~0.5 GB |
| Harbor, promotion between environments | Out of scope on the laptop (v0.1 scale-up path) |

```mermaid
flowchart LR
    dev["You"] -->|"push / merge"| gh["GitHub"]
    gh --> ci["GitHub Actions"]
    ci -->|"push sha-tag"| ghcr[("GHCR")]
    ci --> smoke["Ephemeral k3d smoke test"]
    dev -->|"scripts/deploy-local.sh"| k3d["Laptop k3d"]
    k3d -->|"pull images"| ghcr
    k3d -->|"or local images"| reg[("k3d registry")]
    argo["Argo CD (optional lab)"] -. "watches repo" .-> gh
    argo -. "syncs" .-> k3d
```

## 5. Observability: two tiers

### 5.1 Tier 1, always on (dev and k3d): Aspire Dashboard

```mermaid
flowchart LR
    svc["5 services + gateway<br/>OpenTelemetry .NET SDK"] -->|"OTLP gRPC"| dash["Aspire Dashboard<br/>(in-memory, ~200 MB)"]
    you(["You"]) -->|"localhost:18888 / dash.localhost"| dash
```

- **What you get:** distributed traces (HTTP → outbox → RabbitMQ → consumer), structured logs with trace correlation, metrics charts per service, a resource list.
- **Why:** about 1.3 GB less RAM than running Prometheus, Loki, Tempo and Grafana all the time; zero configuration; the same OTLP export the full stack would use.
- **Limits:** in-memory (data is lost on restart), no alerting, no long-term dashboards; that is what tier 2 is for.

### 5.2 Tier 2, observability lab (k3d, on demand, P10)

```mermaid
flowchart LR
    svc["Services"] -->|"OTLP"| col["OTel Collector<br/>batch, k8sattributes,<br/>redaction"]
    col -->|"metrics"| prom[("Prometheus<br/>48 h retention")]
    col -->|"logs"| loki[("Loki<br/>48 h retention")]
    col -->|"traces"| dash["Aspire Dashboard<br/>(traces stay here)"]
    prom --> am["Alertmanager"] -->|"email"| mail["Mailpit"]
    graf["Grafana"] --> prom & loki
```

| Component | Deployment | Memory |
|---|---|---|
| OpenTelemetry Collector (contrib) | Deployment | ~128 MB |
| Prometheus + Alertmanager | `prometheus-community/prometheus` chart (server + alertmanager; no pushgateway) | ~450 MB |
| Grafana | `grafana` chart, dashboards and datasources provisioned from `deploy/observability-lab/` | ~150 MB |
| Loki | Single-binary mode, filesystem storage | ~300 MB |
| kube-state-metrics + node-exporter | Small exporters | ~100 MB |
| **Total** | `scripts/obs-lab.sh up / down` | **≈ 1.2 GB** |

Tempo is optional (+~200 MB). Traces normally stay in the Aspire Dashboard during the lab.

## 6. Telemetry design (same in both tiers)

### 6.1 Resource attributes

`service.name`, `service.version` (git SHA), `deployment.environment.name` (`dev`, `k3d`, `ci`), plus Kubernetes attributes from the Collector in the lab.

### 6.2 Traces

ASP.NET Core, HttpClient, Npgsql, Wolverine (publish, receive, handler), StackExchange.Redis, and custom `ActivitySource` spans (`checkout.place-order`, `saga.step`). Sampling: 100% (low traffic). Health endpoints are filtered out.

### 6.3 Metrics

| Category | Metrics |
|---|---|
| HTTP (RED) | `http.server.request.duration` by route and status |
| Runtime | GC, heap, thread pool, exceptions, CPU, memory |
| Dependencies | HttpClient, Npgsql pool, Redis |
| Messaging | Published, received, failed, dead-lettered per type; handler duration; outbox pending count and oldest age |
| Business | `ecommerce.orders.placed`, `.confirmed`, `.cancelled{reason}`, `ecommerce.checkout.saga.duration`, `ecommerce.payments.failed{failure_code}`, `ecommerce.inventory.reservation.failed`, `ecommerce.notifications.sent{channel,status}` |

Low-cardinality labels only (no user ids, order ids or emails).

### 6.4 Logs

`ILogger` message templates (source-generated `LoggerMessage` on hot paths) → OTLP + console. Levels: Information for business milestones, Warning for retries and degradation, Error for unhandled failures and DLQ moves. **Redaction** of PII; no bodies or tokens. Retention: in-memory (tier 1), 48 h (tier 2).

## 7. Dashboards (lab, provisioned as code)

| Dashboard | Panels |
|---|---|
| Platform overview | RED per service, pod restarts, HPA replicas |
| Checkout and business | Orders placed and confirmed, cancellations by reason, saga duration, payment failures |
| Messaging | Queue depth, DLQ depth, outbox backlog, handler failures |
| PostgreSQL | CNPG metrics: connections, TPS, cache hit ratio, slow queries |
| Kubernetes node | Node and pod CPU and memory vs requests (shows how close the laptop is to its limits) |

## 8. Alerting (lab)

Alert rules in `deploy/observability-lab/alerts/`, each with a `runbook_url`. Alertmanager sends **email to Mailpit**, so you practise the whole alert → notification → runbook loop locally.

| Alert | Condition |
|---|---|
| `HighErrorRate` | 5xx ratio > 5% per service (5 min) |
| `SagaStuck` | Sagas older than 15 min in a non-final state |
| `DeadLetterMessages` | Any DLQ depth > 0 |
| `OutboxBacklog` | Oldest pending outbox message > 60 s |
| `PodCrashLooping` | Restarts > 3 in 15 min |
| `NodeMemoryPressure` | Node memory available < 500 MB (very relevant on this laptop) |
| `PostgresDown` | CNPG instance not ready |
| `Watchdog` | Always firing (pipeline health) |

The DLQ and stuck-saga conditions are also shown in tier 1 (the admin order detail shows saga state; the RabbitMQ management UI shows DLQ depth).

## 9. SLOs (learning exercise, lab)

| SLO | Indicator | Target |
|---|---|---|
| Catalog availability | Non-5xx ratio on catalog GETs | 99% (over the lab session) |
| Checkout success | Orders reaching a final state within 60 s | 99% |

Recording rules and burn-rate alerts written by hand (or with Sloth) to learn the method; laptop numbers are not meaningful as real SLOs.

## 10. Backups and recovery

| Item | How | When |
|---|---|---|
| Databases | `scripts/backup-db.sh` (`pg_dump -Fc` per DB, Compose or k3d) → `~/backups/ecommerce/<date>/` | Nightly via systemd user timer (only if the stack is up) + before risky migrations |
| Media | Included with `--media` | Same |
| Off-disk copy | `rsync` to an external USB drive (encrypted volume recommended) | Weekly |
| Restore drill | Fresh Compose stack → restore → smoke tests | At each milestone |
| Code, config, dashboards, encrypted secrets | GitHub | Continuous |
| age key, mkcert CA | Offline copy (password manager) | Once |

## 11. Runbooks (`docs/runbooks/`)

`local-setup.md`, `dev-up-down.md`, `k3d-cluster.md`, `deploy-local.md`, `replay-dead-letters.md`, `stuck-saga.md`, `rebuild-replica.md`, `restore-database.md`, `rotate-secrets.md`, `low-memory-troubleshooting.md` (what to stop first, how to read `docker stats`), and one per lab alert.

## 12. Developer experience

| Aid | Purpose |
|---|---|
| `scripts/bootstrap.sh` | Checks prerequisites (Docker group, SDK, Node, inotify, free disk), copies `.env`, starts infra, seeds data |
| `scripts/dev-up.sh` / `dev-down.sh` | Start or stop Compose (`--apps`, `--reset`) |
| `scripts/k8s-up.sh` / `k8s-down.sh` | Create or delete the k3d cluster (refuses to start while Compose is running) |
| `scripts/deploy-local.sh` | Helm deploy to k3d |
| `scripts/obs-lab.sh up/down` | Toggle the observability lab |
| `scripts/build-images.sh` | Sequential image builds, optional push to the k3d registry |
| `scripts/add-migration.sh` | Consistent migrations |
| `scripts/mem-report.sh` | `docker stats --no-stream` + `free -h` summary against the budget |
| `.http` files per service | Ready-made requests |
| Solution filters (`backend/filters/*.slnf`) | Light IDE sessions |
