# ADR-0005: Local environment adjustments found during P0

- **Status:** Accepted (2026-11-26)
- **Context:** Running the walking skeleton on the laptop revealed three things the design did not anticipate.
- **Decisions:**
  1. **PostgreSQL host port 5433** (configurable via `POSTGRES_HOST_PORT`): a system PostgreSQL already listens on 5432.
  2. **MSBuild node reuse disabled** (`backend/Directory.Build.rsp`, `MSBUILDDISABLENODEREUSE=1` in scripts):
     ~19 idle worker processes were holding ~3 GB of RAM after a few builds.
  3. **Memory figures corrected:** `ng serve` uses ~1 GB (design assumed 0.5 GB); each `dotnet run` adds a ~210 MB
     CLI host process next to the ~100–170 MB service. Measured P0 platform total: ~1.9 GB (budget 5 GB).
- **Consequences:** Docs updated (DOCKER_KUBERNETES_DESIGN.md §4.2, §4.3). For several services at once, prefer
  running prebuilt containers (P7) over many `dotnet run` hosts.
