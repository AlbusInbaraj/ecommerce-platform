# Frontend Architecture

| | |
|---|---|
| **Status** | Draft v0.1, awaiting review |
| **Date** | 2026-11-10 |
| **Related** | [API_DESIGN.md](API_DESIGN.md), [SECURITY_DESIGN.md §3, §8](SECURITY_DESIGN.md), [DOCKER_KUBERNETES_DESIGN.md](DOCKER_KUBERNETES_DESIGN.md) |

---

## 1. Goals

1. **Two focused applications** (storefront and admin) sharing a common core, UI kit and API layer.
2. **Modern Angular idioms:** standalone components, signals, zoneless change detection, built-in control flow, functional guards and interceptors. No NgModules.
3. **Feature-based structure** that scales: adding a feature means adding a folder, not editing ten shared files.
4. **Fast storefront:** lazy loading, `@defer`, optimised images. The design allows SSR later.
5. **Accessible and responsive** (WCAG 2.2 AA, 360 px → 1920 px).

## 2. Technology choices

| Concern | Choice | Notes |
|---|---|---|
| Framework | **Angular 22** (current major), TypeScript (version required by Angular) | Standalone, signals, zoneless; Vite/esbuild-based `@angular/build` |
| UI library | **Angular Material 3 + CDK** | Theming with M3 design tokens (SCSS); CDK for overlays, virtual scroll, a11y. Angular Aria (headless accessible primitives) where Material has no component |
| Styling | SCSS, component-scoped; global tokens in `projects/shared/ui/styles/` | CSS custom properties from the M3 theme; CSS Grid and Flexbox layouts |
| State | Signals + **NgRx SignalStore** (`@ngrx/signals`) for shared feature state | No classic Redux store (too much boilerplate for this app) |
| Server data | `HttpClient` + `httpResource` / `resource` (async reactivity APIs, stable in v22) for component-level reads | Stores call API services for writes and shared state |
| Forms | **Signal Forms** (stable in v22) for new forms; Reactive Forms where a needed feature is missing | Validators mirror server rules; the server remains authoritative |
| Auth | `angular-auth-oidc-client` (Code + PKCE, refresh rotation) | SECURITY_DESIGN.md §3 |
| Real-time | `@microsoft/signalr` client | Order status and notification badge |
| Charts (admin) | Chart.js via `ng2-charts` (MIT) | Dashboard trends |
| Unit tests | **Vitest** (Angular CLI's default test runner) + Angular Testing Library | |
| E2E tests | **Playwright** | In `tests/e2e/` at repo root (full-stack) |
| Lint and format | angular-eslint (flat config) + Prettier | Enforced in CI |
| API types | `openapi-typescript` generating types from the backend OpenAPI documents (from P7) | Hand-written thin services on top |

Versions are pinned in `package.json` and verified at Phase 0 (see TECHNOLOGY_DECISIONS.md).

## 3. Workspace layout

An **Angular CLI multi-project workspace** with two applications and shared code consumed through TypeScript path aliases. Shared code is compiled as part of each app; no npm publishing and no library build step. Nx is not needed at this size.

```text
frontend/
├── angular.json                  # projects: storefront, admin
├── package.json / package-lock.json
├── tsconfig.json                 # path aliases: @shared/core, @shared/data-access, @shared/ui, @shared/util
├── eslint.config.js              # includes import-boundary rules (see §4)
├── nginx/default.conf            # SPA fallback, caching, security headers (dev parity)
├── Dockerfile                    # multi-stage, ARG APP=storefront|admin
└── projects/
    ├── storefront/
    │   └── src/
    │       ├── main.ts           # bootstrapApplication(App, appConfig)
    │       ├── index.html
    │       ├── styles.scss       # imports shared theme
    │       ├── public/config/config.json   # runtime config (replaced per environment)
    │       └── app/
    │           ├── app.config.ts # providers: router, http + interceptors, auth, zoneless, error handler
    │           ├── app.routes.ts # top-level lazy routes
    │           ├── app.ts        # root component (shell)
    │           ├── layout/       # header, footer, mini-cart, search box, nav menu
    │           └── features/
    │               ├── home/
    │               ├── catalog/  # category page, search results, product detail
    │               ├── cart/
    │               ├── wishlist/
    │               ├── checkout/
    │               ├── orders/
    │               ├── account/  # profile, addresses, notification preferences
    │               ├── reviews/  # review list + review form (used by catalog and orders)
    │               ├── notifications/
    │               └── errors/   # not-found, forbidden, server-error pages
    ├── admin/
    │   └── src/app/
    │       ├── app.config.ts / app.routes.ts / app.ts
    │       ├── layout/           # side nav (role-filtered), top bar, breadcrumb
    │       └── features/
    │           ├── dashboard/
    │           ├── products/     # list, editor (variants, images), categories, brands
    │           ├── inventory/
    │           ├── orders/
    │           ├── shipments/
    │           ├── promotions/
    │           ├── reviews/      # moderation queue
    │           ├── customers/
    │           └── notifications/  # delivery log
    └── shared/
        ├── core/
        │   ├── auth/             # auth config factory, authGuard, roleGuard, AuthFacade (signals: user, roles, isAuthenticated)
        │   ├── http/             # interceptors: correlation-id, error, retry; api-url token
        │   ├── config/           # AppConfig model + loader (provideAppInitializer)
        │   ├── errors/           # GlobalErrorHandler, ProblemDetails → AppError mapping, NotificationService (snackbar)
        │   ├── realtime/         # SignalR connection service (auth, reconnect)
        │   └── logging/          # Logger abstraction (console in dev; optional OTel web later)
        ├── data-access/
        │   ├── catalog/          # catalog-api.service.ts, models.ts
        │   ├── basket/           # basket-api.service.ts, models.ts
        │   ├── ordering/  payment/  shipping/  promotion/  review/  customer/  notification/  inventory/
        │   └── common/           # Money, PagedResponse<T>, CursorPage<T>, ProblemDetails types, query-param builder
        ├── ui/
        │   ├── components/       # price, rating-stars, product-card, quantity-stepper, pagination, empty-state,
        │   │                     # confirm-dialog, status-chip, address-card, image-gallery, data-table wrapper, skeleton
        │   ├── directives/       # autofocus, click-outside, infinite-scroll
        │   └── styles/           # _tokens.scss, _theme.scss (M3), _breakpoints.scss, _typography.scss, _utilities.scss
        └── util/
            ├── pipes/            # money, relative-time, order-status-label
            ├── validators/       # postal code, phone, max-quantity
            └── functions/        # pure helpers (slugify, debounce signal, idempotency-key generator)
```

## 4. Module boundaries and dependency rules

```mermaid
flowchart TB
    subgraph apps["Applications"]
        sf["storefront"]
        ad["admin"]
    end
    subgraph feat["features/* (lazy, per app)"]
        f["pages + feature components + feature store"]
    end
    da["shared/data-access<br/>API services + models"]
    ui["shared/ui<br/>presentational components"]
    core["shared/core<br/>auth, http, config, errors, realtime"]
    util["shared/util<br/>pure functions, pipes, validators"]
    apps --> feat
    feat --> da & ui & core & util
    da --> core & util
    ui --> util
    core --> util
```

| Rule | Enforcement |
|---|---|
| `shared/*` never imports from `projects/storefront` or `projects/admin` | ESLint `no-restricted-imports` / import boundary rules |
| `ui` components are **presentational**: inputs and outputs only; no services, no HTTP, no store | Lint + review |
| A feature never imports from another feature; it shares through `shared/*` or routing | Lint |
| `util` has no Angular DI dependencies (pure functions, pipes, validators) | Review |
| `data-access` is the **only** place that calls `HttpClient` | Lint (`HttpClient` import restricted) |

## 5. Component architecture

| Kind | Role | Example | State |
|---|---|---|---|
| **Page** (routed, smart) | Reads route inputs, connects to stores or resources, composes components | `ProductDetailPage` | Injects store / `httpResource` |
| **Feature component** | Feature-specific UI with light logic | `VariantSelector`, `CheckoutSummary` | Inputs, outputs, local signals |
| **UI component** (shared, dumb) | Reusable visual building block | `ProductCard`, `PriceComponent`, `RatingStars` | `input()` / `output()` only |

Conventions:

- `ChangeDetectionStrategy.OnPush` everywhere; with zoneless, change detection is driven by signals and events.
- `input()`, `output()`, `model()` signal APIs; `computed()` for derived state; `effect()` only for side effects that leave Angular (e.g. analytics, localStorage).
- Built-in control flow (`@if`, `@for` with `track`, `@switch`) and `@defer` for below-the-fold content (reviews section, related products).
- `NgOptimizedImage` for all product images (explicit sizes, lazy loading, priority for the hero image).
- File naming per the current Angular style guide (`product-card.ts`, `product-detail-page.ts`, `cart-store.ts`).

## 6. Routing and lazy loading

### 6.1 Storefront routes

| Path | Feature | Guard | Render mode (when SSR is added) |
|---|---|---|---|
| `/` | home | (none) | Prerender |
| `/c/:categorySlug` | catalog (category page) | (none) | Server (SSR) |
| `/search?q=` | catalog (search) | (none) | Server |
| `/p/:productSlug` | catalog (product detail) | (none) | Server |
| `/cart` | cart | `authGuard` | Client |
| `/wishlist` | wishlist | `authGuard` | Client |
| `/checkout` | checkout (multi-step) | `authGuard` + `emailVerifiedGuard` | Client |
| `/orders`, `/orders/:id` | orders | `authGuard` | Client |
| `/account/**` | account | `authGuard` | Client |
| `/notifications` | notifications | `authGuard` | Client |
| `/forbidden`, `/**` (404) | errors | (none) | Client |

### 6.2 Admin routes

| Path | Feature | Guard (role) |
|---|---|---|
| `/` | dashboard | `staffGuard` |
| `/products/**`, `/categories`, `/brands` | products | `roleGuard(['admin','catalog-manager'])` |
| `/inventory/**` | inventory | `roleGuard(['admin','catalog-manager'])` |
| `/orders/**`, `/shipments/**` | orders, shipments | `roleGuard(['admin','order-manager','support'])` (actions further limited in the UI) |
| `/promotions/**` | promotions | `roleGuard(['admin','catalog-manager'])` |
| `/reviews` | reviews | `roleGuard(['admin','support'])` |
| `/customers/**` | customers | `staffGuard` |
| `/settings/**` | settings (shipping methods) | `roleGuard(['admin'])` |

### 6.3 Mechanics

- Each feature exposes `features/<name>/<name>.routes.ts`, loaded with `loadChildren`; leaf pages use `loadComponent`.
- `withComponentInputBinding()`: route params and query params arrive as component inputs (`productSlug = input.required<string>()`).
- Filters and pagination for listings are kept **in the URL query string** (shareable, back-button friendly, SSR-friendly).
- Preloading: a custom strategy preloads `cart` and `checkout` chunks after the app is idle, and only for authenticated users.
- `withViewTransitions()` for smooth page transitions (progressive enhancement).
- Title strategy: a custom `TitleStrategy` sets `"<Page> | Store"`. `Meta` tags for product pages (preparing for SEO with SSR).

## 7. Authentication and guards

| Piece | Responsibility |
|---|---|
| `provideAuth(...)` config factory (`shared/core/auth`) | Reads issuer, client ID and scopes from runtime config; PKCE, refresh tokens, `secureRoutes` = API base URL (only those requests get a token) |
| `AuthFacade` | Exposes signals `isAuthenticated`, `user` (name, email, sub), `roles`, `isStaff`; methods `login(returnUrl)`, `logout()` |
| `authGuard` (functional `CanMatchFn`) | Not authenticated → start login with `returnUrl`; the route chunk is not even downloaded |
| `roleGuard(roles)` | Authenticated but missing a role → `/forbidden` |
| `emailVerifiedGuard` | Checkout requires `email_verified`; otherwise shows "verify your email" with a resend link (Keycloak account action) |
| Post-login hook | Calls `GET /api/v1/customers/me` once (just-in-time provisioning), then loads the cart badge and notification count |

## 8. HTTP layer

### 8.1 Interceptors (functional, in order)

| # | Interceptor | Behaviour |
|---|---|---|
| 1 | `correlationIdInterceptor` | Adds `X-Correlation-Id` (UUID per user action) |
| 2 | Auth interceptor (from the OIDC library) | Adds `Authorization: Bearer` **only** for `secureRoutes` (our API), never for third-party URLs |
| 3 | `retryInterceptor` | Retries **idempotent GETs** on network errors and 502/503/504 with exponential backoff (max 2). Never retries POST |
| 4 | `errorInterceptor` | Parses `application/problem+json` into an `AppError { status, code, title, fieldErrors, traceId }`. 401 → re-login flow; 403 → forbidden page or toast; 5xx → toast "Something went wrong (ref: traceId)"; validation errors pass through to the form |

Loading indicators are **per component** (signals from `httpResource().isLoading()` or store status). There is no global spinner interceptor, so the UI stays usable during background loads.

### 8.2 API services (`shared/data-access`)

- One service per backend domain (`CatalogApi`, `BasketApi`, `OrderingApi`, …), `providedIn: 'root'`, methods return `Observable<T>` (or are used through `httpResource`).
- Base URL from runtime config (`API_BASE_URL` injection token): `/api/v1` (same origin).
- Models mirror API DTOs. From P7 they are **generated types** (`openapi-typescript`) re-exported with friendly names, so backend changes break the frontend build instead of production.
- Query objects are converted to `HttpParams` by one shared helper (arrays → repeated params, skips null or undefined).
- Idempotency: `OrderingApi.placeOrder()` takes an `idempotencyKey` created **once per checkout attempt** by the checkout store (`crypto.randomUUID()`) and reused on retries.

## 9. State management strategy

| State type | Where | Tool |
|---|---|---|
| Local UI state (open panel, selected tab) | Component | `signal()` |
| Server data for one page (product detail, order list) | Page | `httpResource()` / `rxResource()` driven by input signals; refetches when inputs change |
| URL state (filters, page, sort) | Router | Query params ↔ component inputs |
| **Cross-feature client state** | Root-provided SignalStores | `@ngrx/signals` |
| Form state | Form | Signal Forms |

**SignalStores:**

| Store | Scope | Holds | Notes |
|---|---|---|---|
| `CartStore` | Root | Cart lines, totals, item count, status | Badge in header; optimistic quantity update with rollback on error; refreshes on login and on `OrderConfirmed` push |
| `WishlistStore` | Root | Product IDs + items | `isInWishlist(productId)` computed for heart icons |
| `CheckoutStore` | Checkout route | Step, address, shipping method, coupon, preview totals, idempotency key, submission status | Reset after completion |
| `NotificationStore` | Root | Unread count, latest items | Fed by SignalR plus initial fetch |
| Admin list stores | Feature route | Entities, filters, paging (`withEntities`) | Product, order and review management tables |

Rules: stores expose **read-only signals** and **methods**; components never mutate store state directly; side effects (HTTP) live in store methods (`rxMethod` / async methods); no store holds data that is cheaper to refetch.

## 10. Key feature designs

### 10.1 Product listing and search

- Filter panel (side on desktop, bottom sheet on mobile), sort dropdown, result grid of `ProductCard`s, pagination (numbered for SEO; "Load more" on mobile).
- Search box with autocomplete: input signal → debounced (250 ms) → `/products/suggest`, keyboard navigable (CDK `ActiveDescendantKeyManager` / Angular Aria combobox).

### 10.2 Product detail

- Variant selector derives the selected variant from option choices (`computed`); price, stock status and "Add to cart" follow it.
- Gallery with thumbnails; `@defer (on viewport)` for reviews and related products.
- Availability fetched from `/inventory/availability` for the selected variant.

### 10.3 Checkout (multi-step)

```mermaid
stateDiagram-v2
    [*] --> Address
    Address --> Shipping: address chosen
    Shipping --> Review: method chosen, preview loaded
    Review --> Submitting: place order
    Submitting --> Waiting: 202 accepted
    Submitting --> Review: 409 price changed, show new totals
    Waiting --> Confirmed: status Confirmed
    Waiting --> Failed: status Cancelled
    Confirmed --> [*]
    Failed --> Review: retry with another payment method
```

- Every step change calls `POST /checkout/preview` so totals are always server-computed.
- The "Place order" button is disabled while submitting. The same idempotency key is reused if the user retries after a network error.
- The waiting screen subscribes to SignalR `OrderStatusChanged` and falls back to polling (1 s → 5 s backoff, 60 s cap).
- Mock payment step: radio list of test tokens (success, declined, insufficient funds, timeout). Visible only when `config.features.mockPayments` is true.

### 10.4 Admin

- Data tables: Material table + CDK virtual scroll for long lists, server-side paging, sorting and filtering mapped to query params.
- Product editor: tabbed form (details, variants grid, images with drag-and-drop ordering via CDK DragDrop, SEO), `If-Match` handling with a "someone else changed this product" dialog on 412.
- Dashboard: KPI cards + trend chart + work-queue widgets, composed client-side with `forkJoin` / parallel resources from Ordering, Inventory and Review endpoints.
- Destructive or money-moving actions use a confirm dialog with a required reason field.

## 11. Error handling and user feedback

| Situation | UX |
|---|---|
| Field validation error (400 with `errors`) | Mapped onto form controls; summary at the top of the form for screen readers |
| Business rule (422/409 with `code`) | Inline message near the action, with code-specific copy (e.g. `promotion.coupon_expired` → "This coupon has expired") |
| Not found | Dedicated 404 page (product, order) |
| Forbidden | `/forbidden` page with "switch account" |
| Server or network error | Non-blocking snackbar with a retry action and the `traceId` reference |
| Unhandled JS error | `GlobalErrorHandler` logs (console in dev; optional OpenTelemetry web export later) and shows a generic message without crashing the shell |
| Offline | Banner when `navigator.onLine` is false; GET retries resume when back online |

## 12. Runtime configuration

The same Docker image runs in every environment. Configuration is **loaded at startup**, not compiled in:

```json
{
  "apiBaseUrl": "/api/v1",
  "hubUrl": "/hubs/notifications",
  "auth": { "authority": "https://auth.example.com/realms/ecommerce", "clientId": "storefront", "scope": "openid profile email" },
  "mediaBaseUrl": "https://media.example.com",
  "currency": "USD",
  "locale": "en-US",
  "features": { "mockPayments": true, "realtimePush": true }
}
```

`provideAppInitializer(() => inject(ConfigLoader).load())` fetches `/config/config.json`, which is mounted from a Kubernetes ConfigMap (or a Compose volume).

## 13. Responsive design and accessibility

- **Mobile-first SCSS** with breakpoints in `_breakpoints.scss` (xs < 600, sm < 905, md < 1240, lg < 1440, xl); `BreakpointObserver` only where layout logic needs it (e.g. filter drawer vs sidebar).
- Grid: 2 columns of products on phones, 3 on tablets, 4–5 on desktop. Touch targets ≥ 44 px.
- Accessibility: semantic HTML landmarks, focus management on route change (focus the `h1`), skip-link, visible focus rings, colour contrast ≥ 4.5:1 checked against M3 tokens, ARIA live region for cart updates and order status, Material and CDK a11y utilities. Automated checks with `@axe-core/playwright` in E2E.
- Dark mode via the M3 theme's color scheme (`prefers-color-scheme`), toggle stored in localStorage.

## 14. Performance

| Technique | Applied to |
|---|---|
| Lazy routes + `@defer` | All features; reviews, related products |
| Bundle budgets in `angular.json` | Initial < 300 kB (compressed); CI fails above the budget |
| `NgOptimizedImage` + WebP + immutable cache headers | Product images |
| HTTP caching (ETag) + `httpResource` caching | Catalog |
| `track` in every `@for`; virtual scroll for long admin tables | Lists |
| Prefetch on hover for product links (custom directive) | Listing → detail |
| SSR + hydration (incremental hydration with `@defer` triggers) | P11, storefront only |

## 15. Server-side rendering (planned, P11)

Product and category pages benefit from SSR for SEO and first paint. The design keeps that option open:

- No direct `window`, `document` or `localStorage` access outside `isPlatformBrowser` guards or `afterNextRender`.
- Data loading through resources and HTTP (`HttpClient` transfer cache avoids double fetching).
- Auth-only routes are rendered client-side (`RenderMode.Client`).
- The deployment becomes a Node.js container (`@angular/ssr` server) for the storefront; admin stays static on nginx.

## 16. Testing strategy (frontend)

| Level | Tool | What | Target |
|---|---|---|---|
| Unit | Vitest | Stores (state transitions, optimistic updates), pure functions, pipes, validators, interceptors (with `HttpTestingController`) | ≥ 80% of `shared/*` and stores |
| Component | Vitest + Angular Testing Library | UI components (inputs and outputs, accessibility roles), pages with mocked API services | Key components |
| E2E | Playwright (`tests/e2e`) | Critical journeys J1–J7 (BUSINESS_REQUIREMENTS.md §5) against the full Docker Compose stack; axe accessibility checks; mobile viewport project | All journeys green before each milestone |
| Visual (optional) | Playwright screenshots | Key pages at 3 viewports | P11 |

Test data: seeded catalog and Keycloak test users (`customer1@example.test`, `admin@example.test`) from the realm import; Playwright logs in through the real Keycloak login page once and reuses the stored authentication state.
