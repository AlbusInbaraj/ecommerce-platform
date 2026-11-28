# Frontend Architecture

| | |
|---|---|
| **Status** | Draft v0.2 (laptop-scale edition), awaiting review |
| **Date** | 2026-11-17 |
| **Related** | [API_DESIGN.md](API_DESIGN.md), [SECURITY_DESIGN.md](SECURITY_DESIGN.md), [DOCKER_KUBERNETES_DESIGN.md](DOCKER_KUBERNETES_DESIGN.md) |

> **v0.2 change:** **one Angular application** with a lazy-loaded, role-guarded `/admin` area replaces the two-app workspace. Reasons: one `ng serve` process (~0.5 GB RAM saved), one build, one image, one CI pipeline, a simpler mental model. Admin code is split into lazy chunks, so customers never download it unless they navigate there (and the API enforces authorisation anyway).

---

## 1. Goals

1. One app, two clearly separated areas: **storefront** (customers) and **admin** (staff).
2. Modern Angular: standalone, signals, zoneless, built-in control flow, functional guards and interceptors; no NgModules.
3. Feature-based structure that scales.
4. Light on the laptop: fast incremental rebuilds, small dev-server footprint.
5. Accessible (WCAG 2.2 AA) and responsive (360 px → 1920 px).

## 2. Technology choices

| Concern | Choice |
|---|---|
| Framework | **Angular 22** (CLI 22.1.5 verified on the dev machine), TypeScript, `@angular/build` (esbuild + Vite) |
| UI | **Angular Material 3 + CDK** (M3 tokens via SCSS); Angular Aria for headless accessible primitives where needed |
| State | Signals + **NgRx SignalStore** for shared state |
| Server data | `HttpClient` + `httpResource` / `resource` |
| Forms | **Signal Forms**; Reactive Forms where a feature is missing |
| Auth | `angular-auth-oidc-client` (Code + PKCE, refresh rotation) |
| Real-time | `@microsoft/signalr` |
| Charts (admin) | Chart.js via `ng2-charts` (lazy-loaded with the admin dashboard only) |
| Unit and component tests | **Vitest** + Angular Testing Library |
| E2E | Playwright (**Chromium only** locally, to save disk and RAM) |
| Lint and format | angular-eslint + Prettier |
| API types | `openapi-typescript` from backend OpenAPI documents (P7) |

## 3. Project layout

A standard single-project Angular CLI workspace:

```text
frontend/
├── angular.json  package.json  tsconfig.json  eslint.config.js
├── proxy.conf.json                # /api, /hubs, /media → http://localhost:5000 (gateway)
├── nginx/default.conf             # used by the container image
├── Dockerfile
└── src/
    ├── main.ts  index.html  styles.scss
    ├── public/config/config.json  # runtime config (replaced per environment)
    └── app/
        ├── app.config.ts          # router, http + interceptors, auth, zoneless, error handler
        ├── app.routes.ts          # '' → storefront routes, 'admin' → lazy admin routes
        ├── app.ts
        ├── core/                  # singletons, used by both areas
        │   ├── auth/              # auth config, AuthFacade, authGuard, roleGuard, staffGuard, emailVerifiedGuard
        │   ├── http/              # interceptors: correlation-id, retry (GET), error → AppError
        │   ├── config/            # AppConfig + loader (provideAppInitializer)
        │   ├── errors/            # GlobalErrorHandler, ProblemDetails mapping, snackbar notifier
        │   ├── realtime/          # SignalR connection service
        │   └── api/               # one API service per backend service: catalog, customer, ordering, payment, notification
        │       └── models/        # DTO types (generated from OpenAPI from P7)
        ├── shared/                # reusable, presentational
        │   ├── ui/                # product-card, price, rating-stars, quantity-stepper, pagination, empty-state,
        │   │                      # confirm-dialog, status-chip, address-card, image-gallery, data-table, skeleton
        │   ├── pipes/  validators/  utils/
        │   └── styles/            # _tokens, _theme (M3), _breakpoints, _typography
        └── features/
            ├── storefront/
            │   ├── layout/        # header (search, mini-cart, account menu, notification bell), footer
            │   ├── home/  catalog/  cart/  wishlist/  checkout/  orders/  account/  reviews/  notifications/
            │   └── storefront.routes.ts
            ├── admin/
            │   ├── layout/        # side nav (role-filtered), top bar, breadcrumb
            │   ├── dashboard/  products/  inventory/  orders/  shipments/  promotions/  reviews/  customers/  settings/
            │   └── admin.routes.ts
            └── errors/            # not-found, forbidden, server-error
```

## 4. Dependency rules

```mermaid
flowchart TB
    sf["features/storefront/*"]
    ad["features/admin/*"]
    api["core/api<br/>HttpClient lives only here"]
    core["core<br/>auth, http, config, errors, realtime"]
    shared["shared<br/>ui, pipes, validators, utils<br/>(depends on nothing above)"]
    sf --> api & core & shared
    ad --> api & core & shared
    api --> core
```

| Rule | Enforcement |
|---|---|
| `features/storefront` and `features/admin` never import from each other | ESLint `no-restricted-imports` |
| `shared/*` never imports from `core` or `features` (pure UI and helpers) | ESLint |
| Only `core/api` uses `HttpClient` | ESLint (restricted import) |
| A feature folder never imports from a sibling feature; it shares via `shared` or `core` | ESLint |

## 5. Component conventions

| Kind | Role | State |
|---|---|---|
| Page (routed) | Reads route inputs, connects to stores or resources, composes components | Store / `httpResource` |
| Feature component | Feature-specific UI | Inputs, outputs, local signals |
| Shared UI component | Presentational building block | `input()` / `output()` only |

OnPush everywhere; `input()`, `output()`, `model()`, `computed()`; `effect()` only for side effects outside Angular; `@if` / `@for` (with `track`) / `@defer`; `NgOptimizedImage` for product images.

## 6. Routing

### 6.1 Top level

```text
''       → storefront.routes.ts (eager shell, lazy features)
'admin'  → loadChildren(admin.routes.ts), canMatch: [staffGuard]   ← chunk not downloaded by customers
'**'     → not found
```

### 6.2 Storefront

| Path | Feature | Guard |
|---|---|---|
| `/` | home | (none) |
| `/c/:categorySlug`, `/search`, `/p/:productSlug` | catalog | (none) |
| `/cart`, `/wishlist` | cart, wishlist | `authGuard` |
| `/checkout` | checkout | `authGuard`, `emailVerifiedGuard` |
| `/orders`, `/orders/:id` | orders | `authGuard` |
| `/account/**`, `/notifications` | account, notifications | `authGuard` |

### 6.3 Admin (`/admin/...`)

| Path | Guard (roles) |
|---|---|
| `''` (dashboard) | any staff |
| `products/**`, `categories`, `brands`, `inventory/**`, `promotions/**` | admin, catalog-manager |
| `orders/**`, `shipments/**` | admin, order-manager, support (read-only UI for support) |
| `reviews` | admin, support |
| `customers/**` | any staff |
| `settings/**` | admin |

**Mechanics:** `loadChildren` / `loadComponent`; `withComponentInputBinding()`; filters and paging in the URL; `withViewTransitions()`; a custom `TitleStrategy`. Preloading is limited to `cart` and `checkout` after login (no eager preloading of admin).

## 7. Authentication and guards

| Piece | Responsibility |
|---|---|
| Auth config factory | Issuer, `clientId: web`, scopes from runtime config; `secureRoutes` = API base URL |
| `AuthFacade` | Signals `isAuthenticated`, `user`, `roles`, `isStaff`; `login(returnUrl)`, `logout()` |
| `authGuard` (`CanMatchFn`) | Starts login with `returnUrl` |
| `staffGuard` / `roleGuard(roles)` | Missing role → `/forbidden` |
| `emailVerifiedGuard` | Checkout requires a verified email |
| Post-login hook | `GET /api/v1/customers/me` (JIT provisioning), then cart badge and notification count |

The header shows an **"Admin"** link only for staff.

## 8. HTTP layer

| # | Interceptor | Behaviour |
|---|---|---|
| 1 | `correlationIdInterceptor` | `X-Correlation-Id` per user action |
| 2 | OIDC auth interceptor | Bearer token only for `secureRoutes` |
| 3 | `retryInterceptor` | Idempotent GETs on network / 502 / 503 / 504, max 2, backoff |
| 4 | `errorInterceptor` | ProblemDetails → `AppError`; 401 → login; 403 → forbidden; 5xx → snackbar with `traceId` |

API services in `core/api` (`CatalogApi`, `CustomerApi`, `OrderingApi`, `PaymentApi`, `NotificationApi`) mirror the **five backend services**. Base URL `/api/v1` (same origin). The idempotency key for order placement is created once per checkout attempt by `CheckoutStore`.

## 9. State management

| State | Where | Tool |
|---|---|---|
| Local UI | Component | `signal()` |
| Page server data | Page | `httpResource()` |
| URL state | Router | Query params ↔ inputs |
| Shared client state | Root SignalStores | `CartStore`, `WishlistStore`, `NotificationStore` |
| Flow state | Route-scoped SignalStores | `CheckoutStore`, admin list stores (`withEntities`) |
| Forms | Signal Forms | n/a |

Stores expose read-only signals and methods; HTTP side effects live in store methods.

## 10. Key feature designs

- **Listing and search:** filter panel (sidebar on desktop, bottom sheet on mobile), sort, grid, pagination; debounced autocomplete (250 ms) with a keyboard-accessible combobox.
- **Product detail:** the variant selector derives the selected variant (`computed`); `@defer (on viewport)` for reviews and related products.
- **Checkout (multi-step):**

```mermaid
stateDiagram-v2
    [*] --> Address
    Address --> Shipping: address chosen
    Shipping --> Review: method chosen, preview loaded
    Review --> Submitting: place order
    Submitting --> Waiting: 202 accepted
    Submitting --> Review: 409 price changed or 422 coupon rejected
    Waiting --> Confirmed: status Confirmed
    Waiting --> Failed: status Cancelled
    Confirmed --> [*]
    Failed --> Review: retry with another payment method
```

  Totals always come from `POST /checkout/preview`. The waiting screen uses SignalR with a polling fallback (1 s → 5 s, 60 s cap). The mock payment step offers the test tokens.

- **Admin:** Material tables with server paging and virtual scroll; product editor (tabs, variants grid, image drag-and-drop with CDK DragDrop, 412 conflict dialog); dashboard with KPI cards, a trend chart and work queues composed client-side from Ordering, Catalog (inventory, reviews) endpoints; confirm dialogs with a required reason for money and stock actions.

## 11. Error handling and feedback

| Situation | UX |
|---|---|
| 400 with field errors | Mapped onto form controls + summary for screen readers |
| 409 / 422 with `code` | Inline message with code-specific copy |
| 404 / 403 | Dedicated pages |
| 5xx / network | Snackbar with retry and `traceId` |
| Unhandled error | `GlobalErrorHandler`, shell keeps working |
| Offline | Banner; GET retries resume |

## 12. Runtime configuration

```json
{
  "apiBaseUrl": "/api/v1",
  "hubUrl": "/hubs/notifications",
  "auth": { "authority": "http://localhost:8180/realms/ecommerce", "clientId": "web", "scope": "openid profile email" },
  "currency": "USD",
  "locale": "en-US",
  "features": { "mockPayments": true, "realtimePush": true }
}
```

Loaded at startup via `provideAppInitializer`. Dev uses `public/config/config.json`; the container image gets it from a mounted file (Compose volume or Kubernetes ConfigMap), with `authority` set to `https://auth.localhost/realms/ecommerce` in k3d.

## 13. Responsive design and accessibility

Mobile-first SCSS breakpoints; 2 / 3 / 4–5 product columns; touch targets ≥ 44 px; semantic landmarks; focus management on navigation; skip link; visible focus; contrast ≥ 4.5:1; ARIA live regions for cart and order status; axe checks in Playwright; dark mode via M3 color scheme.

## 14. Performance (and laptop-friendly development)

| Technique | Detail |
|---|---|
| Lazy routes + `@defer` | Every feature; admin is one lazy branch |
| Bundle budgets | Initial ≤ 300 kB compressed (CI fails above) |
| Images | `NgOptimizedImage`, WebP, immutable caching |
| Lists | `track` in `@for`; virtual scroll in admin tables |
| **Dev server** | One `ng serve` (~0.5 GB). Run `ng serve --hmr` for fast feedback; avoid running `ng test --watch` and `ng serve` together on the laptop: run tests on demand (`ng test --watch=false`) |
| **Builds** | `ng build` in production mode only when testing containers; CI does production builds on every PR |

SSR is **out of scope** (Node SSR server = another process). The code stays SSR-safe (no direct `window` / `document` outside `afterNextRender` / platform checks), so it can be added later.

## 15. Testing strategy (frontend)

| Level | Tool | Scope | Target |
|---|---|---|---|
| Unit | Vitest | Stores, interceptors, pipes, validators, utils | ≥ 80% of `core` + stores |
| Component | Vitest + Angular Testing Library | Shared UI, key pages with mocked API services | Key components |
| E2E | Playwright (Chromium) in `tests/e2e` | Journeys J1–J7 + admin flows; axe checks; mobile viewport | Full suite in CI; locally a "smoke" subset tagged `@smoke` |

Test users come from the Keycloak realm import; Playwright reuses the stored auth state.
