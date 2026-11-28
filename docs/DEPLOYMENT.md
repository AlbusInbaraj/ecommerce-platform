# Deployment: free public demo

The demo runs on three free services ([ADR-0006](adr/0006-free-tier-public-demo-deployment.md)):

```mermaid
flowchart LR
    U[Browser] --> V["Vercel<br/>Angular app<br/>/api/* rewrite"]
    V --> G["Render: ecommerce-gateway<br/>YARP, Docker"]
    G --> C["Render: ecommerce-catalog<br/>.NET API, Docker"]
    C --> N[("Neon<br/>PostgreSQL")]
```

| Part | Platform (free tier) | Config in this repo | Deploys when |
|---|---|---|---|
| Angular storefront | **Vercel** | [frontend/vercel.json](../frontend/vercel.json) | every push to `main` (previews for pull requests) |
| Gateway + Catalog | **Render** (Docker web services) | [render.yaml](../render.yaml), the two `Dockerfile`s | push to `main` touching that service, **after CI is green** |
| PostgreSQL | **Neon** | none, connection string only | n/a (migrations run when Catalog starts) |

> **Free-tier behaviour:** Render services sleep after 15 minutes without traffic. The first visit afterwards takes
> about a minute while gateway and Catalog wake up; the storefront may show an error once. Reload and it works.

---

## 1. Push the code to GitHub

Already done if you followed the setup with Claude. Otherwise:

```bash
gh repo create ecommerce-platform --public --source . --remote origin --push
```

Check **Actions** on GitHub: `svc-catalog`, `svc-gateway`, `architecture` and `web` should turn green.

## 2. Create the database (Neon)

1. Sign up at <https://neon.tech> with GitHub.
2. **Create project**: name `ecommerce`, PostgreSQL **18** (or the newest offered), region **AWS Asia Pacific (Singapore)**.
3. On the project dashboard click **Connect**, untick **Connection pooling** (use the direct endpoint: EF Core
   migrations need a normal session), and copy the parameters.
4. Write them as an **Npgsql connection string** (this is the value for Render in step 3):

   ```text
   Host=ep-xxxx-xxxx.ap-southeast-1.aws.neon.tech;Database=neondb;Username=neondb_owner;Password=YOUR_PASSWORD;SSL Mode=Require;GSS Encryption Mode=Disable;Maximum Pool Size=5
   ```

   Neon shows a `postgresql://...` URL by default; take host, database, user and password from it.
   `GSS Encryption Mode=Disable` stops Npgsql looking for Kerberos libraries (not in the image; Neon uses TLS).
   Never commit this string.

## 3. Deploy the backend (Render)

1. Sign up at <https://render.com> with GitHub and allow access to the `ecommerce-platform` repository.
2. **New → Blueprint** → select `ecommerce-platform` → Render reads `render.yaml` and lists
   `ecommerce-catalog` and `ecommerce-gateway`.
3. Fill in the two secret values it asks for:

   | Service | Variable | Value |
   |---|---|---|
   | ecommerce-catalog | `ConnectionStrings__Default` | the Neon connection string from step 2 |
   | ecommerce-gateway | `ReverseProxy__Clusters__catalog__Destinations__primary__Address` | `https://ecommerce-catalog.onrender.com` |

   If Render gave the service a different URL (name already taken, e.g. `ecommerce-catalog-ab12.onrender.com`), use
   that URL instead. You can change it later under the service's **Environment** tab.
4. **Apply**. The first build takes ~5–8 minutes per service. Catalog creates its tables and the demo categories on
   first start.
5. Check:

   ```bash
   curl https://ecommerce-catalog.onrender.com/health/ready      # Healthy  (includes the database)
   curl https://ecommerce-gateway.onrender.com/api/v1/categories # JSON category tree
   ```

## 4. Deploy the frontend (Vercel)

1. If the gateway URL is **not** `https://ecommerce-gateway.onrender.com`, edit the `destination` in
   [frontend/vercel.json](../frontend/vercel.json), commit and push.
2. <https://vercel.com/new> → **Import** `ecommerce-platform`.
3. Set **Root Directory** to `frontend` (important: the Angular app is not at the repo root). Framework, build
   command and output directory come from `vercel.json`; leave them as detected.
4. No environment variables are needed. **Deploy**.
5. Open the Vercel URL: the storefront shows Footwear, Clothing, Accessories. Add the URL to the repo's
   **About → Website** on GitHub and to the README.

## 5. How CI/CD works after setup

```text
git push main ──► GitHub Actions: build, tests, Docker image build (svc-*), lint/test/build (web)
                     │
                     ├─► Render: deploys a changed service only when its checks are green (autoDeployTrigger: checksPass)
                     └─► Vercel: builds and deploys the frontend (pull requests get a preview URL)
```

- A failing test or a broken Dockerfile blocks the Render deploy; the old version keeps running.
- Render waits until `/health/ready` succeeds before switching traffic, so a bad database connection never goes live.
- Rollback: Render → service → **Events** → *Rollback*; Vercel → **Deployments** → *Promote to Production*.

## Environment variables reference

| Service | Variable | Value | Notes |
|---|---|---|---|
| Catalog | `ConnectionStrings__Default` | Neon Npgsql string | secret, set in Render |
| Catalog | `Database__MigrateOnStartup` | `true` | demo only (ADR-0006) |
| Catalog | `Database__SeedDevelopmentData` | `true` | adds demo categories to an empty database |
| Gateway | `ReverseProxy__Clusters__catalog__Destinations__primary__Address` | Catalog's public URL | |
| both | `ASPNETCORE_ENVIRONMENT` | `Production` | disables Scalar/OpenAPI endpoints |
| both | `PORT` | `8080` | the port Render routes to |
| both | `OTEL_EXPORTER_OTLP_ENDPOINT` | *(unset)* | set to an OTLP endpoint to export telemetry |
| Vercel | none | | the API URL lives in `vercel.json` (`/api/*` rewrite) |

`__` (double underscore) is how ASP.NET Core maps environment variables onto nested settings, e.g.
`ConnectionStrings__Default` → `ConnectionStrings:Default` in `appsettings.json`.

## Test the production images locally

```bash
# from the repo root (the build context is the root, see .dockerignore)
docker build -f backend/services/catalog/src/Catalog.Api/Dockerfile -t ecommerce-catalog .
docker build -f backend/gateway/ApiGateway/Dockerfile -t ecommerce-gateway .
```

## Troubleshooting

| Symptom | Cause / fix |
|---|---|
| First Catalog start logs `Failed executing DbCommand ... __ef_migrations_history` | normal on an empty database: EF checks for its history table before creating it; the next line applies the migration |
| Logs show `libgssapi_krb5.so.2: cannot open shared object file` | add `GSS Encryption Mode=Disable` to the connection string (harmless otherwise) |
| Storefront shows an error on first visit | Render services were asleep; reload after ~1 minute |
| Catalog deploy fails health check | wrong `ConnectionStrings__Default`; check Render logs for `Npgsql` errors and that `SSL Mode=Require` is set |
| `/api/...` returns 404 on Vercel | gateway URL in `vercel.json` is wrong, or Root Directory is not `frontend` |
| Gateway returns 502/504 | `ReverseProxy__...Address` is wrong or Catalog is still starting |
| Render never deploys | CI failed on that commit (see GitHub Actions), or the change was outside the service's `buildFilter` paths |
