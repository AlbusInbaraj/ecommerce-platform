# Open-Source E-Commerce Platform

A production-shaped B2C online store built to learn enterprise .NET + Angular, microservices, event-driven
architecture, Docker, Kubernetes and DevOps, using only open-source tools, and sized to run on a
2-core / 15 GB laptop.

- **Design package:** [docs/PROJECT_OVERVIEW.md](docs/PROJECT_OVERVIEW.md) (start here)
- **Roadmap and current phase:** [docs/DEVELOPMENT_ROADMAP.md](docs/DEVELOPMENT_ROADMAP.md): **P0 (Foundations) complete**
- **Decisions:** [docs/TECHNOLOGY_DECISIONS.md](docs/TECHNOLOGY_DECISIONS.md), [docs/adr/](docs/adr/)

## Stack

Angular 22 · ASP.NET Core (.NET 10 LTS) · EF Core + PostgreSQL 18 · YARP · OpenTelemetry → Aspire Dashboard ·
Docker Compose · GitHub Actions. Later phases add Keycloak, RabbitMQ (Wolverine), Redis, k3d/Helm.

## Quick start

Prerequisites: Docker (your user in the `docker` group), .NET SDK 10, Node.js 24.

```bash
scripts/bootstrap.sh        # once: checks prerequisites, restores packages, starts PostgreSQL + Aspire Dashboard
scripts/dev-start.sh        # starts everything: infrastructure, Catalog API, gateway, Angular (waits until all are ready)
```

| Command | What it does |
|---|---|
| `scripts/dev-start.sh` | Start infrastructure + all apps in the background (safe to re-run; skips what is already running) |
| `scripts/dev-start.sh --no-web` | Same without `ng serve` (~1 GB less RAM) for backend-only work |
| `scripts/dev-stop.sh` | Stop the apps, keep PostgreSQL and the dashboard running |
| `scripts/dev-down.sh` | Stop apps **and** infrastructure (`--reset` also wipes local data) |
| `tail -f .run/logs/*.log` | Follow app logs (`catalog.log`, `gateway.log`, `web.log`, `build.log`) |

Prefer separate terminals (e.g. for `dotnet watch` or debugging)? Run the apps by hand instead:

```bash
cd backend && dotnet run --project services/catalog/src/Catalog.Api   # http://localhost:5101  (Scalar UI: /scalar)
cd backend && dotnet run --project gateway/ApiGateway                  # http://localhost:5000
cd frontend && npx ng serve                                            # http://localhost:4200
```

| URL | What |
|---|---|
| http://localhost:4200 | Storefront (`/admin` for the back office shell) |
| http://localhost:5000/api/v1/categories | API through the gateway |
| http://localhost:5101/scalar | Catalog API docs (Development only) |
| http://localhost:18888 | Aspire Dashboard: traces, metrics, structured logs |
| localhost:5433 | PostgreSQL (5433 because a system PostgreSQL often uses 5432) |

Check memory with `scripts/mem-report.sh`.

**Postman:** import both files in [postman/](postman/) (collection + `E-Commerce Local` environment), select the environment, then
send requests or use *Run collection*: every request has tests. Keep it in sync with the APIs as new endpoints arrive.

## Deployment (free public demo)

Angular on **Vercel** · gateway + Catalog as Docker services on **Render** · PostgreSQL on **Neon**, all free tiers.
Pushing to `main` runs CI; Render deploys only after the checks pass, Vercel deploys the frontend.
Step-by-step setup and environment variables: [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md) ·
decision: [ADR-0006](docs/adr/0006-free-tier-public-demo-deployment.md).

## Tests

```bash
cd backend
dotnet test --project services/catalog/tests/Catalog.Tests --filter-trait "Category=Unit"         # fast
dotnet test --project services/catalog/tests/Catalog.Tests --filter-trait "Category=Integration"  # real PostgreSQL via Testcontainers
dotnet test --project tests/ArchitectureTests                                                     # dependency rules
cd ../frontend && npx ng test --watch=false && npx ng lint
```

Tip: `export TESTCONTAINERS_REUSE_ENABLE=true` keeps the test PostgreSQL container between runs (much faster locally).

## Laptop tips

- Open `backend/filters/Catalog.slnf` in your IDE instead of the whole solution (lighter C# Dev Kit).
- Add `export MSBUILDDISABLENODEREUSE=1` to `~/.bashrc`: idle MSBuild workers otherwise keep ~150 MB each
  (the repo's `backend/Directory.Build.rsp` already does this for command-line builds).
- `ng serve` uses ~1 GB; stop it when you only work on the backend.

## Repository layout

```text
backend/    .NET solution: building-blocks/, contracts/, gateway/, services/<name>/{src,tests}, tests/ArchitectureTests
frontend/   Angular app (storefront + /admin)
deploy/     Docker Compose (later: Helm charts, k3d); demo hosting: render.yaml, frontend/vercel.json
scripts/    bootstrap, dev-start/stop (apps), dev-up/down (infrastructure), mem-report
docs/       design package, ADRs
postman/    Postman collection + local environment for all HTTP endpoints
.github/    CI workflows (per service, architecture, web) + Dependabot
```
