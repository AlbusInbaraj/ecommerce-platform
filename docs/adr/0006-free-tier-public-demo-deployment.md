# ADR-0006: Free-tier public demo deployment (Vercel + Render + Neon)

- **Status:** Accepted (2026-11-28)
- **Context:** The project should be publicly viewable (portfolio) long before the k3d/Helm phases (P8–P9),
  at zero cost. Vercel (used for the author's other Angular projects) hosts static sites but not .NET or PostgreSQL.
- **Decisions:**
  1. **Angular on Vercel.** `frontend/vercel.json` rewrites `/api/*` to the gateway, so the app keeps calling the
     same-origin `/api/v1` (no CORS, no build-time API URL; `config.json` unchanged).
  2. **Gateway and Catalog as Docker web services on Render (free)** via `render.yaml` (Blueprint). Free services
     cannot receive private-network traffic, so the gateway reaches Catalog through its public HTTPS URL.
     `autoDeployTrigger: checksPass` makes GitHub Actions the deployment gate.
  3. **PostgreSQL on Neon (free).** Render's free PostgreSQL is deleted after 30 days; Neon's free tier does not
     expire. Same region as Render (Singapore / AWS ap-southeast-1).
  4. **Migrations at startup for the demo only** (`Database__MigrateOnStartup=true`). DATABASE_DESIGN.md §6 runs a
     migration bundle as a Job in shared environments; Render's free tier has no pre-deploy jobs, and the demo is
     a single instance, so concurrent migrators cannot happen. Revisit when a service scales beyond one instance.
  5. **Demo seed data** (`Database__SeedDevelopmentData=true`): idempotent, only fills an empty database.
- **Consequences:**
  - Free services sleep after 15 minutes idle; the first request then takes about a minute (gateway and Catalog
    both wake up). Acceptable for a demo; no keep-alive pings (they would exceed the 750 free instance-hours).
  - No telemetry backend in the demo (no `OTEL_EXPORTER_OTLP_ENDPOINT`, so exporting is off); logs are in Render.
  - The production-like target (k3d, Helm, GHCR images) in DOCKER_KUBERNETES_DESIGN.md is unchanged; this ADR adds
    a demo environment, it does not replace P7–P9.
