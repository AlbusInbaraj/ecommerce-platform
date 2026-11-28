# Security Design

| | |
|---|---|
| **Status** | Draft v0.1, awaiting review |
| **Date** | 2026-11-10 |
| **Related** | [API_DESIGN.md](API_DESIGN.md), [MICROSERVICES_DESIGN.md](MICROSERVICES_DESIGN.md), [DOCKER_KUBERNETES_DESIGN.md](DOCKER_KUBERNETES_DESIGN.md), [DEVOPS_AND_MONITORING.md](DEVOPS_AND_MONITORING.md) |

---

## 1. Threat model summary

**Assets:** customer PII (names, emails, addresses, phones), credentials (held by Keycloak), order and payment records, admin capabilities (prices, stock, refunds), infrastructure secrets, and the availability of the store.

| STRIDE | Example threat | Primary controls |
|---|---|---|
| **S**poofing | Stolen or forged token; service impersonation | OIDC + signed JWTs (RS256), short token lifetime, refresh rotation, client-credentials for services, MFA for staff |
| **T**ampering | Client manipulates price or quantity; message tampering | Server-side pricing, validation, internal network only for RabbitMQ (credentials + NetworkPolicies), DB constraints |
| **R**epudiation | Staff denies changing a price or issuing a refund | Audit log with actor `sub`, reasons required, immutable status history |
| **I**nformation disclosure | IDOR (reading someone else's order), PII in logs, verbose errors | Ownership checks, 404 on others' resources, log redaction, ProblemDetails without stack traces, TLS |
| **D**enial of service | Bot floods search; checkout spam | Rate limits (Traefik + gateway), pagination caps, query timeouts, HPA |
| **E**levation of privilege | Customer calls admin endpoints; self-assigned staff role | Role policies in every service, staff roles never default, admin console IP-restricted, least-privilege service accounts |

## 2. Identity architecture (Keycloak)

### 2.1 Realm design

| Item | Configuration |
|---|---|
| Realm | `ecommerce` (`ecommerce-staging` for staging). Configuration stored as code (`deploy/compose/keycloak/ecommerce-realm.json`; Keycloak Operator `KeycloakRealmImport` in K8s) |
| Registration | Self-registration on; **email verification required**; password policy: length ≥ 12, not username or email, not in the last 3 passwords. Keycloak's default hashing (Argon2) |
| Brute-force detection | On: temporary lockout after 5 failures, increasing wait |
| Default roles on registration | `customer` only |
| Staff accounts | Created by an admin. Roles assigned explicitly. **Required action: configure OTP**. A conditional authentication flow enforces OTP for users with any staff role |
| Sessions | SSO idle 30 min, SSO max 10 h; staff idle 15 min (client-level override on `admin-portal`) |
| Themes | Login, registration and account themes customised to match the storefront (CSS / FreeMarker templates) |
| Events | Login and admin events enabled, retained 30 days, exported to logs for monitoring |
| Social login | Optional later (Google/GitHub identity brokering) |

### 2.2 Clients

| Client ID | Type | Grant | Used by | Notes |
|---|---|---|---|---|
| `storefront` | Public | Authorization Code + **PKCE (S256)** | Storefront SPA | Redirect URIs exact-match; web origins = storefront origin |
| `admin-portal` | Public | Authorization Code + PKCE | Admin SPA | Shorter session; separate redirect URIs |
| `api-docs` | Public | Authorization Code + PKCE | Scalar UI (dev and staging only) | Disabled in the production realm |
| `svc-ordering` | Confidential | **Client credentials** | Ordering → Catalog, Promotion, Shipping | Service account role `internal-service` |
| `svc-customer` | Confidential | Client credentials | Customer → Keycloak Admin API | `realm-management: manage-users` only |
| `grafana`, `argocd`, `harbor` | Confidential | Authorization Code | Ops tools single sign-on (optional, P10) | Mapped to an `ops` group |

Implicit flow and Resource Owner Password Credentials are **disabled** on all clients (deprecated by OAuth 2.0 Security BCP).

### 2.3 Roles and token claims

- **Realm roles:** `customer`, `admin`, `catalog-manager`, `order-manager`, `support`, `internal-service`.
- **Audience:** client scope `ecommerce-api` with an **audience mapper**, attached to the user-facing clients, adds `"aud": "ecommerce-api"`. Service tokens get `"aud": "ecommerce-internal"`.
- **Access token contents** (kept small): `sub`, `iss`, `aud`, `exp`, `iat`, `azp`, `realm_access.roles`, `email`, `email_verified`, `given_name`, `family_name`, `preferred_username`.

### 2.4 Token lifetimes

| Token | Lifetime | Notes |
|---|---|---|
| Access token | **5 min** | Short so revocation lag is short |
| Refresh token | Bound to the SSO session (idle 30 min, max 10 h) | **Rotation on**: each refresh returns a new refresh token, and reuse of an old one is detected and revokes the session |
| ID token | 5 min | Used only for login state and profile display |
| Service token (client credentials) | 5 min | Cached by the service until 30 s before expiry |
| Offline tokens | Disabled | No "remember me forever" |

## 3. Authentication flows

### 3.1 SPA login: Authorization Code + PKCE

```mermaid
sequenceDiagram
    autonumber
    actor U as User
    participant SPA as Storefront (Angular)
    participant KC as Keycloak
    participant GW as API Gateway
    participant S as Microservice
    U->>SPA: click Sign in
    SPA->>SPA: create code_verifier, code_challenge (S256), state, nonce
    SPA->>KC: redirect to authorization endpoint (code_challenge, state)
    U->>KC: credentials, plus OTP for staff
    KC-->>SPA: redirect back with authorization code + state
    SPA->>KC: POST token endpoint (code + code_verifier)
    KC-->>SPA: access token (5 min), rotating refresh token, id token
    SPA->>GW: GET /api/v1/orders with Authorization Bearer
    GW->>GW: validate JWT signature (JWKS), iss, aud, exp
    GW->>S: forward request with the same token
    S->>S: validate JWT again, then authorise (policy + ownership)
    S-->>SPA: 200 OK
    Note over SPA,KC: Before expiry the SPA uses the refresh_token grant and the old refresh token becomes invalid
```

Library: **`angular-auth-oidc-client`** (MIT, OpenID-certified, standards-based, not Keycloak-specific). Logout uses RP-initiated logout (`end_session_endpoint`) and clears local state.

### 3.2 Service-to-service: client credentials

```mermaid
sequenceDiagram
    participant ORD as Ordering
    participant KC as Keycloak
    participant CAT as Catalog
    ORD->>KC: client_credentials grant (svc-ordering + secret)
    KC-->>ORD: service token (aud ecommerce-internal, role internal-service)
    Note over ORD: token cached until 30 s before expiry
    ORD->>CAT: POST /internal/v1/pricing/quote with Bearer service token
    CAT->>CAT: validate token, require role internal-service and aud ecommerce-internal
    CAT-->>ORD: 200 prices
```

The user's identity is passed as a **field in the request body** where needed (e.g. `customerId` for coupon evaluation), never by forwarding the user's token to internal endpoints. Internal endpoints trust the *calling service*, not the browser.

**Messaging security:** each service has its own RabbitMQ user, limited to its vhost, with permissions restricted to its own exchanges (write) and queues (read). RabbitMQ is reachable only inside the cluster (NetworkPolicy). TLS for AMQP is optional inside a single node and **required** when going multi-node.

## 4. Token validation in services

Configured once in `BuildingBlocks.Web` (`AddServiceAuthentication()`):

| Setting | Value |
|---|---|
| Handler | `Microsoft.AspNetCore.Authentication.JwtBearer` |
| Authority | `https://auth.example.com/realms/ecommerce` (metadata and JWKS are discovered and cached; key rotation is handled automatically) |
| Valid audiences | `ecommerce-api` for public endpoints; `ecommerce-internal` for `/internal/*` |
| Valid issuer | Exact realm URL. In K8s the services reach Keycloak by internal DNS, but the issuer must match the public URL, so `MetadataAddress` points to the internal URL while `ValidIssuer` stays the public one |
| Clock skew | 30 s (default 5 min is too loose for 5-min tokens) |
| Algorithms | RS256 only |
| `RequireHttpsMetadata` | true outside Development |
| Role mapping | `IClaimsTransformation` maps `realm_access.roles[]` → `ClaimTypes.Role` claims |
| `MapInboundClaims` | false (keep the original JWT claim names, `sub` stays `sub`) |

`ICurrentUser` (Application port) exposes `UserId` (`sub` as a Guid), `Email`, `Roles`, `IsStaff`, so handlers never touch `HttpContext`.

## 5. Authorization model

### 5.1 Policies

| Policy | Requirement | Applied to |
|---|---|---|
| `Customer` | Role `customer` (and `email_verified` for checkout) | Cart, wishlist, checkout, my orders, reviews, profile |
| `CatalogManagement` | `admin` or `catalog-manager` | Products, categories, brands, inventory, promotions |
| `OrderManagement` | `admin` or `order-manager` | Order admin actions, shipments, refunds |
| `StaffRead` | Any staff role (`admin`, `catalog-manager`, `order-manager`, `support`) | Read-only admin lists, dashboard, customer lookup |
| `ReviewModeration` | `admin` or `support` | Moderation endpoints |
| `Administrator` | `admin` | Shipping methods, notification resend, settings |
| `InternalService` | `internal-service` role and audience `ecommerce-internal` | `/internal/*` |

### 5.2 Endpoint authorization matrix (summary)

| Resource | Anonymous | Customer | Support | Catalog Mgr | Order Mgr | Admin |
|---|---|---|---|---|---|---|
| Browse catalog, reviews | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| Cart, wishlist, checkout | | ✔ own | | | | |
| My orders, profile, addresses | | ✔ own | | | | |
| Write review | | ✔ verified purchase | | | | |
| Manage products, categories, stock | | | | ✔ | | ✔ |
| Promotions and coupons | | | | ✔ | | ✔ |
| View all orders and customers | | | ✔ read | ✔ read | ✔ | ✔ |
| Cancel orders, fulfil shipments, refunds | | | | | ✔ | ✔ |
| Moderate reviews | | | ✔ | | | ✔ |
| Shipping methods, settings | | | | | | ✔ |

### 5.3 Resource ownership (IDOR prevention)

- Every query for a customer-owned resource **filters by `customer_id = currentUser.Id` in the query itself** (`WHERE id = @id AND customer_id = @sub`). It never loads first and checks afterwards in a way that could be forgotten.
- A resource that exists but belongs to someone else returns **404**, not 403 (no existence leak).
- Shared helper: repository and query methods take `ICurrentUser` (or `customerId`) as a required parameter for owned data.
- Integration test template: every owned-resource endpoint is tested with **user A's token against user B's resource**.

### 5.4 Frontend authorization

Route guards and hidden menu items are **user-experience only**. Every rule is enforced by the API. The admin SPA's code bundle is not considered secret.

## 6. Gateway and edge security

| Control | Where | Detail |
|---|---|---|
| TLS termination | Traefik | TLS 1.2+ (1.3 preferred), Let's Encrypt certificates via cert-manager, HTTP → HTTPS redirect, **HSTS** (1 year, includeSubDomains) |
| Security headers | Traefik middleware (SPA hosts) | `Content-Security-Policy` (§8), `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy` (camera, mic, geolocation off), `frame-ancestors 'none'` |
| IP allowlists | Traefik middleware | `admin.example.com` (optional), `auth-admin.example.com`, Grafana, Argo CD |
| Coarse rate limit | Traefik | Per-IP ceiling |
| Early JWT rejection | Gateway | Invalid or expired tokens stop at the edge; anonymous routes are explicitly listed |
| Fine rate limit | Gateway | Per user and per endpoint (API_DESIGN.md §14) |
| Header sanitisation | Gateway | Drop client-supplied `X-Forwarded-*` (Traefik sets trusted ones), `X-User-*`, `X-Internal-*` |
| Hidden surfaces | Gateway | `/internal/*`, `/health/*`, `/openapi/*`, `/scalar` → 404 in production |
| Request limits | Kestrel / gateway | Body size, header size, request timeouts |
| Forwarded headers | Services | `ForwardedHeaders` middleware trusts only the cluster network (known proxies), so client IP and scheme are correct for logs and rate limits |

## 7. API security controls (OWASP API Security Top 10, 2023)

| Risk | Control in this design |
|---|---|
| API1 Broken object-level authorization | Ownership-filtered queries, 404 on foreign resources, mandatory A-vs-B tests |
| API2 Broken authentication | Keycloak, PKCE, short tokens, rotation, MFA for staff, strict JWT validation |
| API3 Broken object property-level authorization | Separate request and response DTOs; no mass assignment (e.g. customers cannot set `status`, `price`, `customerId`) |
| API4 Unrestricted resource consumption | Rate limits, `pageSize ≤ 100`, body limits, query timeouts, HPA |
| API5 Broken function-level authorization | Policies on every endpoint group; a test fails if an endpoint has no explicit auth metadata |
| API6 Unrestricted access to sensitive business flows | Checkout rate limit, idempotency keys, email verification before checkout, coupon per-customer limits |
| API7 Server-side request forgery | No user-supplied URLs are fetched. Image upload accepts bytes, not URLs |
| API8 Security misconfiguration | Hardened defaults in `BuildingBlocks.Web`, no Development settings in production, security headers, ZAP scans |
| API9 Improper inventory management | OpenAPI per service committed and diffed; internal endpoints not routed; old versions sunset |
| API10 Unsafe consumption of APIs | Payment provider responses validated and sanitised in the anti-corruption layer; webhook HMAC verification; timeouts |

Other secure-coding rules:

- EF Core / parameterised SQL only. Raw SQL uses parameters via `FormattableString`, never concatenation.
- File uploads: allowlisted MIME types **and** magic-byte check, size limit, re-encoding, random storage keys, never served from the API origin.
- Output encoding by Angular; no `bypassSecurityTrust*` without a security review.
- Cryptographic operations only through platform APIs (HMAC-SHA256 for webhooks). No custom crypto.

## 8. Frontend security

| Topic | Decision |
|---|---|
| Token storage | `angular-auth-oidc-client` with **`sessionStorage`** (tab-scoped, cleared when the tab closes). Access tokens are short-lived and refresh tokens rotate. **Accepted risk:** XSS could read tokens. Mitigated by strict CSP, Angular's built-in sanitisation, no third-party scripts, and dependency scanning |
| Content Security Policy | `default-src 'self'; script-src 'self'; style-src 'self' 'nonce-…'; img-src 'self' https://media.example.com data:; connect-src 'self' https://auth.example.com wss://shop.example.com; frame-ancestors 'none'; base-uri 'self'; form-action 'self' https://auth.example.com`. Angular's CSP nonce support is used for inline styles |
| CSRF | Not applicable to bearer-token APIs (tokens are not sent automatically by the browser). Becomes relevant with the BFF (§12), where SameSite=Strict cookies plus an anti-forgery header are used |
| Third-party code | No CDNs at runtime (everything is bundled). npm audit and Dependabot in CI. Lockfile committed |
| Sensitive UI | Payment tokens are never logged. The mock payment selector exists only in non-production builds |

## 9. CORS

- **Production: same-origin.** The storefront is served from `shop.example.com`, and the API is under `shop.example.com/api`. The admin app likewise uses `admin.example.com/api`. **No CORS policy is needed or enabled on the API.**
- **Keycloak:** each client's *Web Origins* is set to its exact SPA origin (needed for token-endpoint XHR).
- **Development:** the Angular dev server uses a **proxy** (`proxy.conf.json` → gateway), so development is also same-origin. A permissive CORS policy is never used.
- If a cross-origin consumer is ever needed: an explicit allowlist of origins at the gateway, no wildcard with credentials, limited methods and headers.

## 10. Secrets management

| Context | Mechanism |
|---|---|
| Local development | `.env` (gitignored; `.env.example` committed) for Compose; `dotnet user-secrets` for services run from the IDE. Dev-only, non-sensitive default passwords |
| CI (GitHub Actions) | GitHub **encrypted secrets** (Harbor robot token, SOPS age key for validation only if needed). `GITHUB_TOKEN` with least-privilege `permissions:` per workflow. Third-party actions **pinned by commit SHA** |
| Git (GitOps) | **SOPS + age**: secrets are committed **encrypted** (`deploy/secrets/*.sops.yaml`). Only values are encrypted, so diffs show which keys changed |
| Cluster | Argo CD decrypts SOPS files during sync (KSOPS / helm-secrets plugin) → native Kubernetes `Secret`s. K3s started with `--secrets-encryption` (encryption at rest in the datastore) |
| Generated credentials | CNPG generates database role passwords as Secrets. The RabbitMQ operator generates the default user. Keycloak client secrets are generated by Keycloak and stored via SOPS |
| Key custody | The age **private key** exists only on the cluster (a Secret for Argo CD) and in an **offline backup** (password manager plus paper). Losing it means re-creating all secrets |
| Rotation | Database passwords and client secrets every 90 days or on suspicion (runbook `rotate-secrets.md`). The Harbor robot token is scoped and rotated yearly |
| Later | OpenBao (open-source Vault fork, MPL 2.0) + External Secrets Operator, if dynamic secrets become valuable. HashiCorp Vault is avoided (BSL license) |

**Rule:** no secret ever appears in an image, a Helm values file in plaintext, a log line, a URL, or an error message. Gitleaks (MIT) runs in CI as a guard.

## 11. Data protection

| Area | Control |
|---|---|
| In transit | TLS at the edge. Inside a single node, traffic stays on the cluster network (NetworkPolicies). mTLS between services via a service mesh (Linkerd) is a P11 option for multi-node |
| At rest | Full-disk encryption (LUKS) on the server; K3s secrets encryption; backups encrypted (Barman with server-side encryption on the bucket, plus rclone crypt for the off-host copy) |
| PII in logs | `Microsoft.Extensions.Compliance.Redaction` with data classification attributes on DTOs (email, phone, address); request and response bodies are never logged; query strings are scrubbed of `access_token` (SignalR) |
| PII in events | Minimised (SYSTEM_ARCHITECTURE.md §8.4) |
| Data subject rights | Account deletion workflow (DATABASE_DESIGN.md §13) |
| Payment data | **Out of PCI scope by design**: no card data touches our systems. A real provider would use hosted fields or redirect, and we would store only tokens and last-4 digits |

## 12. Hardening path: Backend-for-Frontend (BFF)

The current IETF guidance for browser-based OAuth apps considers a **BFF** the most secure pattern: tokens never reach the browser, and the SPA uses an HttpOnly, Secure, SameSite=Strict session cookie.

| | v1: SPA + PKCE (chosen) | Later: BFF in the gateway |
|---|---|---|
| Complexity | Low (library-supported) | Medium: OIDC confidential client in the gateway, server-side session store (Redis), CSRF protection, token forwarding with YARP |
| XSS impact | Token theft possible (short-lived) | Session riding only while the tab is open; no token exfiltration |
| When to adopt | | Before handling real payments or real customer data at scale (P11 backlog) |

Because all API calls already go through the YARP gateway, adopting the BFF changes **only** the gateway and the SPA's auth module. Services keep validating JWTs as before.

## 13. Infrastructure security

| Layer | Controls |
|---|---|
| Ubuntu host | SSH keys only (no password and no root login), `ufw` default deny (allow 22 from an admin IP, 80/443, 6443 only from an admin IP or VPN), `unattended-upgrades`, `fail2ban`, time sync, minimal packages, CIS-inspired baseline. Kernel and K3s updates monthly |
| Remote admin access | WireGuard VPN (GPLv2, in-kernel) for kubectl, Grafana, Argo CD and Keycloak admin, instead of exposing them publicly |
| Kubernetes RBAC | Separate namespaces; Argo CD has a scoped service account; developers use kubeconfig with limited roles; no `cluster-admin` in day-to-day use |
| Pod security | Pod Security Admission **`restricted`** profile on app namespaces: non-root, `readOnlyRootFilesystem`, drop ALL capabilities, `seccompProfile: RuntimeDefault`, no privilege escalation, `automountServiceAccountToken: false` |
| Network | **Default-deny NetworkPolicies** (K3s ships an embedded network-policy controller): allow Traefik → gateway and SPAs; gateway → services; services → data namespace (only their own ports); Ordering → Catalog/Promotion/Shipping internal ports; all → Keycloak; all → OTel Collector; DNS egress |
| Images | Minimal bases (chiseled .NET, nginx-unprivileged), non-root, Trivy scan gate (no fixable CRITICAL/HIGH), SBOM per image, pulled from our registry only. Image signing with cosign + admission verification is in the P11 backlog |
| Registry | Harbor with project-level RBAC, robot accounts (push from CI, pull from the cluster), vulnerability scanning on push, immutable tags |
| Supply chain | Lockfiles (NuGet `packages.lock.json`, `package-lock.json`), Central Package Management, Dependabot, NuGet package source mapping (nuget.org only), Actions pinned by SHA, branch protection on `main` |

## 14. Audit logging and security monitoring

- **Application audit log** (per service): admin mutations of prices, stock, promotions, orders, refunds and review moderation, with actor, timestamp, before/after summary and reason.
- **Keycloak events:** login failures, MFA failures, admin events, sent to Loki.
- **Security alerts** (Alertmanager): spike in 401/403 rates, Keycloak login-failure rate, brute-force lockouts, 429 surge, any request to `/internal` arriving through the edge, certificate expiry < 14 days, new CRITICAL CVE in a running image (Harbor scan).

## 15. Security testing

| Test | Tool | When |
|---|---|---|
| Authorization integration tests (401 / 403 / owner-404) | xUnit + fake JWT issuer | Every PR |
| Static analysis | .NET analyzers (warnings as errors), CodeQL (if the repo is public) or **Semgrep CE** (if private), angular-eslint security rules | Every PR |
| Secret scanning | Gitleaks | Every PR |
| Dependency vulnerabilities | `dotnet list package --vulnerable --include-transitive`, `npm audit`, Dependabot alerts | Every PR + weekly |
| Image scanning | Trivy (CI) + Harbor scan-on-push | Every image build |
| DAST | **OWASP ZAP** baseline scan against staging (Apache 2.0) | Nightly (P10) |
| Manual review | OWASP ASVS L2 checklist walkthrough before "production-ready" (M5) | P10 |
