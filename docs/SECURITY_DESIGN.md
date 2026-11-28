# Security Design

| | |
|---|---|
| **Status** | Draft v0.2 (laptop-scale edition), awaiting review |
| **Date** | 2026-11-17 |
| **Related** | [API_DESIGN.md](API_DESIGN.md), [MICROSERVICES_DESIGN.md](MICROSERVICES_DESIGN.md), [DOCKER_KUBERNETES_DESIGN.md](DOCKER_KUBERNETES_DESIGN.md) |

> **v0.2 note:** application security (OIDC, RBAC, ownership checks, validation, secrets discipline) is **unchanged**; you learn the same practices. What changed: one Angular client instead of two, local-only hosts with **mkcert** TLS instead of public Let's Encrypt, no Harbor or Argo CD SSO, and new guidance to keep a **developer laptop's** services off the LAN.

---

## 1. Threat model summary

**Assets:** customer PII, credentials (in Keycloak), orders and payments, admin capabilities, secrets, and the developer laptop itself.

| STRIDE | Example threat | Primary controls |
|---|---|---|
| Spoofing | Stolen or forged token; service impersonation | OIDC + RS256 JWTs, 5-min access tokens, refresh rotation, client credentials for services, MFA for staff |
| Tampering | Client manipulates price or quantity | Server-side pricing, validation, DB constraints, broker credentials |
| Repudiation | Staff denies changing a price or refunding | Audit log with actor `sub`, required reasons, status history |
| Information disclosure | IDOR, PII in logs, verbose errors, **dev ports exposed to the café Wi-Fi** | Ownership-filtered queries, 404 on foreign resources, redaction, ProblemDetails without stack traces, **ports bound to 127.0.0.1** |
| Denial of service | Bot floods search | Rate limits, pagination caps, timeouts |
| Elevation of privilege | Customer calls admin endpoints | Role policies in every service; staff roles never default |

## 2. Identity architecture (Keycloak)

### 2.1 Realm

| Item | Configuration |
|---|---|
| Realm | `ecommerce`, stored as code (`deploy/compose/keycloak/ecommerce-realm.json`, imported at start in Compose and k3d) |
| Registration | On; email verification required (emails land in Mailpit); password policy: length ≥ 12, not username or email, history 3 |
| Brute-force detection | On |
| Default role | `customer` |
| Staff | Created by an admin; **OTP required** through a conditional flow for any staff role |
| Sessions | SSO idle 30 min, max 10 h. *Optional:* step-up authentication (ACR) when entering `/admin` |
| Test users (dev and k3d only) | `customer1@example.test`, `catalog@example.test`, `orders@example.test`, `support@example.test`, `admin@example.test` (OTP seeded for automated tests) |

### 2.2 Clients

| Client ID | Type | Grant | Used by |
|---|---|---|---|
| `web` | Public | Authorization Code + **PKCE (S256)** | The Angular app (storefront and `/admin`) |
| `api-docs` | Public | Authorization Code + PKCE | Scalar UI (dev and k3d) |
| `svc-ordering` | Confidential | Client credentials | Ordering → Catalog pricing quote; role `internal-service` |
| `svc-customer` | Confidential | Client credentials | Customer → Keycloak Admin API (`manage-users` only) |

Implicit and password grants are disabled.

### 2.3 Roles, audience, tokens

- Realm roles: `customer`, `admin`, `catalog-manager`, `order-manager`, `support`, `internal-service`.
- Audience mapper (client scope `ecommerce-api`) → `aud: ecommerce-api`; service tokens → `aud: ecommerce-internal`.
- Lifetimes: access 5 min; refresh bound to the session with **rotation and reuse detection**; service tokens 5 min (cached); offline tokens disabled.

## 3. Authentication flows

### 3.1 SPA login: Authorization Code + PKCE

```mermaid
sequenceDiagram
    autonumber
    actor U as User
    participant SPA as Angular app
    participant KC as Keycloak
    participant GW as API Gateway
    participant S as Microservice
    U->>SPA: click Sign in
    SPA->>SPA: create code_verifier, code_challenge (S256), state, nonce
    SPA->>KC: redirect to authorization endpoint
    U->>KC: credentials, plus OTP for staff
    KC-->>SPA: redirect back with code + state
    SPA->>KC: POST token endpoint (code + code_verifier)
    KC-->>SPA: access token, rotating refresh token, id token
    SPA->>GW: GET /api/v1/orders with Bearer token
    GW->>GW: validate JWT (JWKS, iss, aud, exp)
    GW->>S: forward with the same token
    S->>S: validate again, authorise (policy + ownership)
    S-->>SPA: 200 OK
```

Library: `angular-auth-oidc-client` (MIT, OpenID-certified). RP-initiated logout.

### 3.2 Service to service: client credentials

```mermaid
sequenceDiagram
    participant ORD as Ordering
    participant KC as Keycloak
    participant CAT as Catalog
    ORD->>KC: client_credentials (svc-ordering + secret)
    KC-->>ORD: token (aud ecommerce-internal, role internal-service)
    Note over ORD: cached until 30 s before expiry
    ORD->>CAT: POST /internal/v1/pricing/quote with Bearer service token
    CAT->>CAT: require role internal-service + aud ecommerce-internal
    CAT-->>ORD: 200 prices
```

User identity goes in the request body where needed; user tokens are never forwarded to internal endpoints.

**Messaging:** one RabbitMQ user per service, limited to its vhost, write-only to its own exchanges and read-only from its own queues.

## 4. Token validation in services

Configured once in `BuildingBlocks.Web`:

| Setting | Value |
|---|---|
| Authority | Dev: `http://localhost:8180/realms/ecommerce`; k3d: `https://auth.localhost/realms/ecommerce` |
| Issuer vs metadata | In k3d, services fetch metadata from the in-cluster URL (`MetadataAddress`) while `ValidIssuer` stays the browser-facing URL |
| Audiences | `ecommerce-api` (public), `ecommerce-internal` (`/internal/*`) |
| Clock skew | 30 s |
| Algorithms | RS256 only |
| `RequireHttpsMetadata` | false only in Development |
| Roles | `IClaimsTransformation` maps `realm_access.roles` → role claims; `MapInboundClaims = false` |

`ICurrentUser` exposes `UserId`, `Email`, `Roles`, `IsStaff`.

## 5. Authorization model

### 5.1 Policies

| Policy | Requirement | Applied to |
|---|---|---|
| `Customer` | `customer` (+ `email_verified` for checkout) | Cart, wishlist, checkout, my orders, reviews, profile |
| `CatalogManagement` | `admin` or `catalog-manager` | Products, categories, inventory, promotions |
| `OrderManagement` | `admin` or `order-manager` | Order actions, shipments, refunds |
| `StaffRead` | Any staff role | Read-only admin lists, dashboard, customers |
| `ReviewModeration` | `admin` or `support` | Moderation |
| `Administrator` | `admin` | Shipping methods, notification resend |
| `InternalService` | `internal-service` + aud `ecommerce-internal` | `/internal/*` |

### 5.2 Matrix (summary)

| Resource | Anon | Customer | Support | Catalog Mgr | Order Mgr | Admin |
|---|---|---|---|---|---|---|
| Browse catalog, reviews | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| Cart, wishlist, checkout, own orders, profile | | ✔ own | | | | |
| Write review | | ✔ verified | | | | |
| Products, stock, promotions | | | | ✔ | | ✔ |
| View all orders and customers | | | ✔ read | ✔ read | ✔ | ✔ |
| Cancel, fulfil, refund | | | | | ✔ | ✔ |
| Moderate reviews | | | ✔ | | | ✔ |
| Settings | | | | | | ✔ |

### 5.3 Ownership (IDOR prevention)

Owned data is always queried with `customer_id = currentUser.Id` in the `WHERE` clause; foreign resources return 404. **Every owned-resource endpoint has an "A's token on B's resource" integration test.**

### 5.4 Frontend

Route guards and hidden menus in the `/admin` area are UX only; the API enforces everything. The admin code shipping inside the single app bundle is **not** a secret.

## 6. Gateway and edge

| Control | Where |
|---|---|
| TLS | k3d: Traefik with an **mkcert** certificate for `shop.localhost`, `auth.localhost`, `dash.localhost`, `mail.localhost`, `grafana.localhost`. Dev (Compose): plain HTTP on localhost |
| Security headers | Traefik middleware (k3d) / nginx config (container mode): CSP, `nosniff`, `Referrer-Policy`, `Permissions-Policy`, `frame-ancestors 'none'`, HSTS (k3d only) |
| Early JWT rejection, rate limits, header sanitisation | YARP gateway |
| Hidden surfaces | `/internal/*`, `/health/*` → 404; `/openapi`, `/scalar` only in Development and k3d |
| Request limits | Kestrel body and header limits |

## 7. API security controls (OWASP API Top 10, 2023)

| Risk | Control |
|---|---|
| API1 Object-level authorization | Ownership-filtered queries, A-vs-B tests |
| API2 Authentication | Keycloak, PKCE, short tokens, rotation, MFA for staff, strict validation |
| API3 Property-level authorization | Separate request and response DTOs; no mass assignment |
| API4 Resource consumption | Rate limits, `pageSize ≤ 100`, body limits, timeouts |
| API5 Function-level authorization | Policy on every endpoint group; test fails if an endpoint lacks auth metadata |
| API6 Sensitive business flows | Checkout rate limit, idempotency keys, verified email, coupon limits |
| API7 SSRF | No user-supplied URLs fetched; uploads are bytes |
| API8 Misconfiguration | Hardened defaults in `BuildingBlocks.Web`; ZAP baseline in CI |
| API9 Inventory management | OpenAPI per service committed + oasdiff; internal endpoints not routed |
| API10 Unsafe API consumption | Provider responses validated; webhook HMAC; timeouts |

Also: parameterised SQL only; upload allowlist + magic bytes + re-encode; Angular sanitisation; no custom crypto.

## 8. Frontend security

| Topic | Decision |
|---|---|
| Token storage | `sessionStorage` + short tokens + rotation; accepted XSS risk mitigated by strict CSP, Angular sanitisation, no third-party scripts |
| CSP (k3d / container mode) | `default-src 'self'; script-src 'self'; style-src 'self' 'nonce-…'; img-src 'self' data:; connect-src 'self' https://auth.localhost wss://shop.localhost; frame-ancestors 'none'; base-uri 'self'; form-action 'self' https://auth.localhost` |
| CSRF | N/A for bearer tokens (relevant after a BFF upgrade) |
| Mock payment selector | Shown only when `features.mockPayments` is true (always true locally) |

## 9. CORS

- **Dev:** `ng serve` proxies `/api`, `/hubs`, `/media` to the gateway, so it is same-origin and needs **no CORS**.
- **k3d:** SPA and API share `https://shop.localhost`, so no CORS there either.
- **Keycloak** (`localhost:8180` / `auth.localhost`) is a different origin; the `web` client's *Web Origins* lists the exact SPA origins.

## 10. Secrets management

| Context | Mechanism |
|---|---|
| Compose (dev) | `.env` (gitignored; `.env.example` committed) with dev-only credentials; `dotnet user-secrets` for IDE runs |
| k3d | **SOPS + age** encrypted files in `deploy/secrets/`, decrypted by `scripts/deploy-local.sh` (`sops -d … \| kubectl apply -f -`) into native Secrets. The age key lives in `~/.config/sops/age/keys.txt` plus an offline copy |
| CI | GitHub encrypted secrets (only what CI needs; nothing for the laptop cluster); least-privilege `permissions:`; actions pinned by SHA |
| Local TLS | mkcert root CA installed in the system and browser trust stores. The CA private key never leaves the laptop and is never committed |
| Guard | Gitleaks in CI and as an optional pre-commit hook |

Rule: no secret in images, plaintext values files, logs, URLs or error messages.

## 11. Data protection

| Area | Control |
|---|---|
| In transit | TLS in k3d; localhost-only HTTP in dev |
| At rest | Recommended: full-disk encryption on the laptop (LUKS), because local databases contain test PII. Backups on an external drive should be encrypted (e.g. `gpg` or an encrypted volume) |
| Logs | Redaction (`Microsoft.Extensions.Compliance.Redaction`); no bodies, tokens or payment tokens; SignalR `access_token` query scrubbed |
| Events | PII minimised |
| Payment | No card data anywhere (mock tokens only); a real provider would use hosted fields |

## 12. Hardening path: BFF

Unchanged from v0.1: moving tokens out of the browser into the YARP gateway (HttpOnly SameSite cookie session, Redis session store, anti-forgery) is a P11 option. It touches only the gateway and the SPA's auth module.

## 13. Laptop and cluster security

| Layer | Controls |
|---|---|
| **Port exposure** | **Docker publishes ports on all interfaces by default and bypasses `ufw`.** Every Compose port is bound to `127.0.0.1` (e.g. `"127.0.0.1:5432:5432"`); k3d's load balancer ports bind to `127.0.0.1` too. Nothing is reachable from the LAN |
| Host | `ufw` enabled (default deny incoming); OS updates; user in the `docker` group (root-equivalent, acceptable on a single-user dev machine) |
| Kubernetes (k3d) | Pod Security Admission `restricted` on the app namespace; non-root, read-only root FS, drop ALL capabilities, seccomp `RuntimeDefault`; default-deny NetworkPolicies (K3s's embedded policy controller); `automountServiceAccountToken: false` |
| Images | Chiseled .NET and nginx-unprivileged bases; Trivy scan in CI (fail on fixable High or Critical); SBOM artifact |
| Supply chain | Lockfiles, Central Package Management, NuGet source mapping, Dependabot, pinned actions, branch protection |

## 14. Audit and security monitoring

Admin mutations are audited per service. Keycloak login and admin events are kept. In the observability lab: alerts for 401/403/429 spikes and login-failure spikes, routed to Mailpit.

## 15. Security testing

| Test | Tool | When |
|---|---|---|
| Authorization integration tests (401 / 403 / owner-404) | xUnit + fake JWT issuer | Every PR |
| SAST | .NET analyzers (warnings as errors); CodeQL (public repo) or Semgrep CE (private) | Every PR |
| Secrets | Gitleaks | Every PR |
| Dependencies | `dotnet list package --vulnerable`, `npm audit`, Dependabot | PR + weekly |
| Images | Trivy | Every image build (CI) |
| DAST | OWASP ZAP baseline against the Compose stack **inside GitHub Actions** | Nightly / weekly |
| Review | OWASP ASVS L2 checklist walkthrough | Before M5 |
