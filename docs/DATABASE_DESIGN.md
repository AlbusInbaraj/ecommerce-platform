# Database Design

| | |
|---|---|
| **Status** | Draft v0.2 (laptop-scale edition), awaiting review |
| **Date** | 2026-11-17 |
| **Related** | [MICROSERVICES_DESIGN.md](MICROSERVICES_DESIGN.md), [SYSTEM_ARCHITECTURE.md](SYSTEM_ARCHITECTURE.md), [DOCKER_KUBERNETES_DESIGN.md](DOCKER_KUBERNETES_DESIGN.md) |

---

## 1. Principles

1. **Database per service.** Each of the 5 services owns one PostgreSQL database and one login role; no other service can connect to it.
2. **Schema per module.** Inside a service database, each module owns one schema (`catalog`, `inventory`, `reviews`, …). Modules never touch each other's tables directly. This makes splitting a module into its own service a mechanical `pg_dump --schema` later.
3. **No cross-service foreign keys or joins.** References by ID only; snapshots where history matters.
4. **The database enforces invariants too** (`CHECK`, `UNIQUE`, `NOT NULL`).
5. **Schema changes only through migrations.**
6. **Small footprint:** one PostgreSQL instance, tuned for a 15 GB laptop.

## 2. Physical topology

```mermaid
flowchart TB
    subgraph pg["PostgreSQL 18 - one instance (Compose container or 1 CNPG instance in k3d)"]
        subgraph d1["catalog_db - role catalog_svc"]
            s11["catalog"]
            s12["inventory"]
            s13["reviews"]
        end
        subgraph d2["customer_db - role customer_svc"]
            s21["customer"]
            s22["basket"]
        end
        subgraph d3["ordering_db - role ordering_svc"]
            s31["ordering"]
            s32["promotion"]
            s33["shipping"]
        end
        d4["payment_db - role payment_svc"]
        d5["notification_db - role notification_svc"]
        d6["keycloak_db - role keycloak"]
    end
```

Every service database also has a `wolverine` schema (outbox, inbox, scheduled messages, dead letters, saga storage where used).

### Laptop tuning (`postgresql.conf` overrides)

| Setting | Value | Why |
|---|---|---|
| `shared_buffers` | 128MB | Small memory budget (container limit 384 MB) |
| `effective_cache_size` | 512MB | Planner hint matching the page cache we expect |
| `work_mem` | 4MB | Few concurrent queries |
| `maintenance_work_mem` | 64MB | Migrations and index builds |
| `max_connections` | 80 | 5 services × ≤ 8 pooled connections + Keycloak + tools, with HPA headroom |
| `shared_preload_libraries` | `pg_stat_statements` | Query diagnostics |
| `max_wal_size` | 512MB | Limit disk use |

## 3. Conventions

| Topic | Convention |
|---|---|
| Naming | `snake_case` (via `EFCore.NamingConventions`), plural tables, `id` PK, `{entity}_id` FK, `ix_` / `ux_` / `ck_` prefixes |
| Schemas | One per module + `wolverine` |
| Primary keys | `uuid`, **UUIDv7** generated in the application |
| Natural keys | `UNIQUE` (SKU, slug, order number, coupon code) |
| Timestamps | `timestamptz` (UTC); `created_at`, `updated_at` via a `SaveChanges` interceptor |
| Money | `numeric(12,2)` + `char(3)` currency where not implied |
| Enums | `varchar(32)` + `CHECK` |
| Flexible data | `jsonb` only for open-ended attributes (variant options, raw provider responses) |
| Concurrency | `xmin` as the EF Core concurrency token (exposed as `ETag`) |
| Soft delete | Avoided; lifecycle status where history matters |
| Audit | `created_by` / `updated_by` on admin-managed tables + `audit_log` per service |
| Extensions | `pg_trgm` (catalog_db), `citext` (ordering_db, customer_db) |

## 4. Per-service schemas

Types in diagrams are simplified (`numeric` = `numeric(12,2)` for money). Every table also has `created_at` / `updated_at` unless noted.

### 4.1 Catalog service (`catalog_db`)

#### Schema `catalog` (Products module)

```mermaid
erDiagram
    categories ||--o{ categories : "parent of"
    categories ||--o{ products : classifies
    brands ||--o{ products : makes
    products ||--|{ product_variants : has
    products ||--o{ product_images : shows

    categories {
        uuid id PK
        uuid parent_id FK
        varchar name
        varchar slug UK
        smallint depth "1 to 3"
        int sort_order
        boolean is_active
    }
    brands {
        uuid id PK
        varchar name UK
        varchar slug UK
    }
    products {
        uuid id PK
        uuid category_id FK
        uuid brand_id FK
        varchar name
        varchar slug UK
        text description
        varchar status "Draft, Active, Archived"
        numeric min_price "denormalised for sorting"
        numeric max_price
        boolean in_stock "set in-process by Inventory"
        numeric average_rating "set in-process by Reviews"
        int review_count
        text search_text_extra "brand and category names"
        tsvector search_vector "generated, weighted"
        bigint version "increments on change, sent in events"
        timestamptz published_at
    }
    product_variants {
        uuid id PK
        uuid product_id FK
        varchar sku UK
        varchar name
        numeric price
        numeric compare_at_price
        char currency
        jsonb options "size, color"
        int weight_grams
        boolean is_active
        varchar stock_status "InStock, LowStock, OutOfStock"
    }
    product_images {
        uuid id PK
        uuid product_id FK
        uuid variant_id FK
        varchar storage_key "products/id/sha256.webp"
        varchar alt_text
        int sort_order
        boolean is_primary
    }
```

| Index / constraint | Serves |
|---|---|
| `ux_products_slug`, `ux_product_variants_sku`, `ux_categories_slug` | Lookups, uniqueness |
| `ix_products_search_vector` **GIN** | Full-text search |
| `ix_products_name_trgm` **GIN (gin_trgm_ops)** | Autocomplete, fuzzy search |
| `ix_products_category_status_published` `(category_id, status, published_at DESC)` | Category listing, "newest" |
| `ix_products_status_min_price` `(status, min_price)` | Price sort and filter |
| `ix_products_status_rating` `(status, average_rating DESC)` | "Best rated" |
| `ix_products_brand` | Brand filter, FK |
| `ix_product_variants_options` **GIN (jsonb_path_ops)** | Option filters |
| `ck_product_variants_price` | `price > 0 AND (compare_at_price IS NULL OR compare_at_price > price)` |
| Partial unique `ux_product_images_primary (product_id) WHERE is_primary` | One primary image |

#### Schema `inventory` (Inventory module)

```mermaid
erDiagram
    warehouses ||--o{ stock_items : stores
    stock_items ||--o{ stock_movements : "ledger of"
    stock_reservations ||--|{ reservation_lines : contains
    stock_items ||--o{ reservation_lines : "reserved by"
    warehouses {
        uuid id PK
        varchar code UK
        boolean is_default
    }
    stock_items {
        uuid id PK
        uuid warehouse_id FK
        uuid variant_id
        uuid product_id
        varchar sku
        int on_hand
        int reserved
        int low_stock_threshold
        boolean is_active
    }
    stock_reservations {
        uuid id PK
        uuid order_id UK
        varchar status "Active, Committed, Released, Expired"
        timestamptz expires_at
    }
    reservation_lines {
        uuid id PK
        uuid reservation_id FK
        uuid stock_item_id FK
        int quantity
    }
    stock_movements {
        uuid id PK
        uuid stock_item_id FK
        varchar type "Receipt, Adjustment, Sale, CancellationRestock"
        int quantity_delta
        varchar reference_type
        uuid reference_id
        varchar reason
        uuid created_by
    }
```

| Index / constraint | Serves |
|---|---|
| `ux_stock_items_warehouse_sku` | One row per SKU per warehouse |
| `ck_stock_items_quantities` `on_hand >= 0 AND reserved >= 0 AND reserved <= on_hand` | **No overselling, guaranteed by the DB** |
| `ux_stock_reservations_order` | Idempotent `ReserveStock` |
| `ix_stock_reservations_active_expiry (expires_at) WHERE status = 'Active'` | Expiry sweeper |
| `ix_stock_movements_item_created (stock_item_id, created_at DESC)` | Ledger |

Reservation: one transaction, rows touched in SKU order, each line a conditional update:

```sql
UPDATE inventory.stock_items
   SET reserved = reserved + @qty, updated_at = now()
 WHERE warehouse_id = @wh AND sku = @sku AND is_active
   AND on_hand - reserved >= @qty;   -- 0 rows ⇒ insufficient ⇒ ROLLBACK the whole reservation
```

#### Schema `reviews` (Reviews module)

```mermaid
erDiagram
    reviews {
        uuid id PK
        uuid product_id
        uuid customer_id
        varchar author_display_name
        smallint rating "1 to 5"
        varchar title
        text body
        varchar status "Pending, Approved, Rejected"
        boolean is_verified_purchase
        varchar moderation_note
        uuid moderated_by
        timestamptz moderated_at
    }
    review_eligibilities {
        uuid customer_id PK
        uuid product_id PK
        uuid first_order_id
        timestamptz delivered_at
    }
    product_rating_summaries {
        uuid product_id PK
        int review_count
        numeric average_rating
        int stars_1
        int stars_2
        int stars_3
        int stars_4
        int stars_5
    }
```

| Index / constraint | Serves |
|---|---|
| `ux_reviews_product_customer` | One review per product per customer |
| `ix_reviews_product_status_created` | Product page (approved, newest) |
| `ix_reviews_status_created` | Moderation queue |
| `ck_reviews_rating` | 1–5 |

`reviews.product_id` refers to `catalog.products` **logically**. No FK across module schemas keeps the split path clean.

### 4.2 Customer service (`customer_db`)

#### Schema `customer` (Profiles module)

```mermaid
erDiagram
    customers ||--o{ addresses : owns
    customers {
        uuid id PK "Keycloak sub"
        citext email
        varchar first_name
        varchar last_name
        varchar phone
        varchar status "Active, Deleted"
        timestamptz last_login_at
        timestamptz deleted_at
    }
    addresses {
        uuid id PK
        uuid customer_id FK
        varchar label
        varchar recipient_name
        varchar line1
        varchar line2
        varchar city
        varchar region
        varchar postal_code
        char country_code
        varchar phone
        boolean is_default_shipping
        boolean is_default_billing
    }
```

| Index / constraint | Serves |
|---|---|
| `ix_customers_email` (citext) | Admin search |
| `ix_customers_name_trgm` | Admin fuzzy search |
| Partial unique `ux_addresses_default_shipping (customer_id) WHERE is_default_shipping` (same for billing) | One default each |

#### Schema `basket` (Basket module)

```mermaid
erDiagram
    carts ||--o{ cart_items : contains
    product_snapshots ||--o{ cart_items : "describes (logical)"
    carts {
        uuid id PK
        uuid customer_id UK
        timestamptz last_activity_at
    }
    cart_items {
        uuid id PK
        uuid cart_id FK
        uuid product_id
        uuid variant_id
        int quantity
        numeric unit_price_when_added
    }
    wishlist_items {
        uuid id PK
        uuid customer_id
        uuid product_id
    }
    product_snapshots {
        uuid variant_id PK
        uuid product_id
        varchar sku
        varchar product_name
        varchar variant_name
        varchar product_slug
        varchar image_url
        numeric unit_price
        char currency
        boolean is_available
        bigint source_version
    }
```

| Index / constraint | Serves |
|---|---|
| `ux_carts_customer`, `ux_cart_items_cart_variant`, `ux_wishlist_items_customer_product` | Uniqueness rules |
| `ck_cart_items_quantity` `BETWEEN 1 AND 10` | BR-08 |
| `ix_product_snapshots_product` | Wishlist display, archive handling |
| `ix_carts_last_activity` | 90-day cleanup |

### 4.3 Ordering service (`ordering_db`)

#### Schema `ordering` (Orders module)

```mermaid
erDiagram
    orders ||--|{ order_lines : contains
    orders ||--o{ order_status_history : "audited by"
    orders ||--o| checkout_sagas : "orchestrated by"
    orders {
        uuid id PK
        varchar order_number UK
        uuid customer_id
        varchar customer_email "snapshot"
        varchar status "Pending, Confirmed, Shipped, Delivered, Cancelled"
        varchar payment_status "Unpaid, Paid, Refunded, PartiallyRefunded"
        char currency
        numeric subtotal
        numeric discount_total
        numeric shipping_total
        numeric tax_total
        numeric grand_total
        varchar coupon_code
        varchar shipping_method_code
        varchar ship_recipient_name
        varchar ship_line1
        varchar ship_line2
        varchar ship_city
        varchar ship_region
        varchar ship_postal_code
        char ship_country_code
        varchar ship_phone
        varchar cancellation_reason
        timestamptz placed_at
        timestamptz confirmed_at
        timestamptz cancelled_at
    }
    order_lines {
        uuid id PK
        uuid order_id FK
        uuid product_id
        uuid variant_id
        varchar sku
        varchar product_name
        varchar variant_name
        numeric unit_price
        int quantity
        numeric discount_amount
        numeric line_total
    }
    order_status_history {
        uuid id PK
        uuid order_id FK
        varchar from_status
        varchar to_status
        varchar reason
        varchar actor
        timestamptz occurred_at
    }
    checkout_sagas {
        uuid id PK "equals order_id"
        varchar state
        uuid reservation_id
        uuid payment_id
        timestamptz timeout_at
        int version
    }
    idempotency_requests {
        uuid customer_id PK
        varchar idempotency_key PK
        char request_hash
        int response_status
        jsonb response_body
        timestamptz expires_at
    }
```

| Index / constraint | Serves |
|---|---|
| `ux_orders_order_number` | Lookup |
| `ix_orders_customer_placed (customer_id, placed_at DESC)` | My orders |
| `ix_orders_status_placed (status, placed_at DESC)` | Admin filters |
| `ix_orders_placed_at` **BRIN** | Dashboard aggregates |
| `ck_orders_totals` | `grand_total = subtotal - discount_total + shipping_total + tax_total AND grand_total >= 0` |
| `ix_checkout_sagas_open_timeout (timeout_at) WHERE state NOT IN ('Completed','Failed')` | Stuck-saga diagnostics |
| PK `(customer_id, idempotency_key)` + `ix_idempotency_expires` | Idempotency + 24 h cleanup |
| Sequence `order_number_seq` | `ORD-{YYYY}-{000123}` |

#### Schema `promotion` (Promotions module)

```mermaid
erDiagram
    promotions ||--o{ promotion_targets : "applies to"
    promotions ||--o{ coupons : "redeemable via"
    coupons ||--o{ coupon_redemptions : "redeemed in"
    promotions {
        uuid id PK
        varchar name
        varchar discount_type "Percentage, FixedAmount, FreeShipping"
        numeric discount_value
        numeric max_discount_amount
        numeric min_order_amount
        varchar scope "Order, Category, Product"
        timestamptz starts_at
        timestamptz ends_at
        boolean is_active
    }
    promotion_targets {
        uuid promotion_id PK
        varchar target_type PK "Category, Product"
        uuid target_id PK
    }
    coupons {
        uuid id PK
        uuid promotion_id FK
        citext code UK
        int usage_limit
        int per_customer_limit
        int times_redeemed
        boolean is_active
    }
    coupon_redemptions {
        uuid id PK
        uuid coupon_id FK
        uuid order_id UK
        uuid customer_id
        numeric discount_amount
        varchar status "Reserved, Confirmed, Released"
    }
```

| Index / constraint | Serves |
|---|---|
| `ux_coupons_code` (citext) | Case-insensitive lookup |
| `ck_coupons_usage` `times_redeemed <= usage_limit` | **Atomic usage limit** |
| `ux_coupon_redemptions_order` | One redemption per order |
| `ix_coupon_redemptions_coupon_customer (coupon_id, customer_id) WHERE status <> 'Released'` | Per-customer limit |

Because Orders and Promotions share `ordering_db`, the coupon reservation and the order insert happen in **one local transaction**. The promotion schema is still touched only through the Promotions module's facade.

#### Schema `shipping` (Shipping module)

```mermaid
erDiagram
    shipments ||--|{ shipment_lines : contains
    shipments ||--o{ tracking_events : "tracked by"
    shipping_methods {
        uuid id PK
        varchar code UK
        varchar name
        numeric base_rate
        numeric free_over_amount
        smallint min_days
        smallint max_days
        boolean is_active
    }
    shipments {
        uuid id PK
        uuid order_id UK
        varchar method_code
        varchar status "Pending, Packed, Dispatched, InTransit, Delivered, Cancelled"
        varchar carrier
        varchar tracking_number
        timestamptz dispatched_at
        timestamptz delivered_at
    }
    shipment_lines {
        uuid id PK
        uuid shipment_id FK
        uuid variant_id
        varchar sku
        varchar name
        int quantity
    }
    tracking_events {
        uuid id PK
        uuid shipment_id FK
        varchar status
        varchar description
        timestamptz occurred_at
    }
```

Shipments read the delivery address from the order (same service) through the Orders facade, so it is not duplicated.

| Index / constraint | Serves |
|---|---|
| `ux_shipments_order` | One shipment per order |
| `ix_shipments_status_created` | Fulfilment queue |
| `ix_tracking_events_shipment_time` | Timeline |

### 4.4 Payment service (`payment_db`, schema `payment`)

```mermaid
erDiagram
    payments ||--|{ payment_transactions : records
    payments {
        uuid id PK
        uuid order_id UK
        uuid customer_id
        numeric amount
        char currency
        varchar status "Pending, Succeeded, Failed, PartiallyRefunded, Refunded"
        varchar provider
        varchar provider_payment_id
        varchar failure_code
        numeric refunded_amount
    }
    payment_transactions {
        uuid id PK
        uuid payment_id FK
        varchar type "Charge, Refund"
        numeric amount
        varchar status
        varchar idempotency_key UK
        varchar error_code
        jsonb provider_response "sanitised"
    }
    provider_webhook_events {
        uuid id PK
        varchar provider
        varchar provider_event_id UK
        jsonb payload
        timestamptz processed_at
    }
```

Constraints: `ux_payments_order`, `ux_payment_transactions_idempotency_key`, `ck_payments_refund (refunded_amount <= amount)`. **Never stored:** card data.

### 4.5 Notification service (`notification_db`, schema `notification`)

```mermaid
erDiagram
    recipients ||--o| notification_preferences : has
    recipients ||--o{ notifications : receives
    recipients {
        uuid customer_id PK
        citext email
        varchar display_name
        boolean is_deleted
    }
    notification_preferences {
        uuid customer_id PK
        boolean marketing_email
        boolean order_updates_in_app
    }
    notifications {
        uuid id PK
        uuid recipient_id
        varchar audience "Customer, Staff"
        varchar channel "Email, InApp"
        varchar template_key
        varchar subject
        text body
        varchar status "Pending, Sent, Failed"
        uuid source_message_id
        int attempts
        timestamptz read_at
    }
```

Constraints: `ux_notifications_source_channel_recipient` (idempotency), `ix_notifications_recipient_unread … WHERE channel='InApp' AND read_at IS NULL`. Retention: in-app 180 days, email log 30 days (laptop disk).

## 5. Indexing strategy

1. Index every FK.
2. Composite indexes: equality columns first, then range or sort.
3. Partial indexes for hot subsets; GIN for `tsvector`, trigram and `jsonb`; BRIN for append-only time columns.
4. Unique constraints double as idempotency guards.
5. No speculative indexes; check `pg_stat_statements` and `EXPLAIN ANALYZE` (P2 completion criterion).
6. Keyset pagination for large admin lists.

## 6. Migration strategy

| Aspect | Approach |
|---|---|
| Tooling | EF Core migrations, one history per service; `dotnet-ef` as a **local tool** (`.config/dotnet-tools.json`) so the version always matches EF Core 10 |
| Authoring | `scripts/add-migration.sh <service> <Name>` |
| Review | CI uploads `dotnet ef migrations script --idempotent` output for PR review |
| Dev (Compose / IDE) | Applied automatically at startup (Development only) |
| k3d | **Migration bundle** (`efbundle`) image run as a Helm `pre-install,pre-upgrade` hook **Job** before pods roll |
| Zero downtime | Expand → migrate → contract; never rename or drop in the same release that stops using a column |
| Rollback | Forward-fix; image rollback works because schemas are backward compatible |
| Seed data | Reference data via migrations; demo data via `scripts/seed-data` (≈ 200 products; enough for search tests, light on disk) |

## 7. Data consistency across services

| Mechanism | Where |
|---|---|
| Local ACID transaction (incl. across **modules of one service**) | Everywhere: e.g. order + coupon reservation; review approval + product rating; shipment dispatch + order status |
| Transactional outbox | Every publisher |
| Durable inbox + unique constraints | Every consumer |
| Saga with compensation | Checkout (Ordering ↔ Catalog ↔ Payment) |
| Reservation + TTL | Stock (Catalog › Inventory) |
| Event-carried state transfer + version guards | Customer › Basket snapshots; Notification recipients; Catalog › Reviews eligibility |
| Re-validation at checkout | Ordering re-prices via Catalog |
| Reconciliation jobs (report only) | Inventory (reserved vs active reservations); Ordering (confirmed orders without payment) |
| Idempotency keys | `POST /orders`, refunds |

### Replicated data inventory

| Replica (consumer) | Source | Events | Rebuild |
|---|---|---|---|
| `basket.product_snapshots` | Catalog › Products | `catalog.product.*` | Catalog `/internal/v1/products/snapshot` |
| `notification.recipients` | Customer › Profiles | `customer.customer.*` | Customer admin command "republish customers" |
| `reviews.review_eligibilities` | Ordering › Orders | `ordering.order.delivered.v1` | Ordering admin command "republish delivered orders since X" |

Within a service, `catalog.products.in_stock`, `stock_status`, `average_rating` and `review_count` are updated **in the same transaction** by in-process events, so they are not replicas.

## 8. Transactions and concurrency

- READ COMMITTED; correctness from conditional updates, unique constraints and `xmin`.
- `xmin` on products, variants, promotions, coupons, orders, shipments, carts (HTTP `If-Match` → 412; messages → retry).
- Deterministic lock order (by SKU or id).
- No HTTP calls or broker sends inside a transaction (outbox only).

## 9. Connection management

| Setting | Value |
|---|---|
| Npgsql `Maximum Pool Size` | **8** per service instance (Catalog 10) |
| `max_connections` | 80 |
| PgBouncer | Not used (Wolverine uses session-level advisory locks; and not needed at this scale) |
| Command timeout | 30 s (5 s on checkout-path queries) |

## 10. Backup and restore (laptop)

Both disk partitions are on **one physical disk** (`/dev/sda`), so a backup copied only to the NTFS partition does not survive a disk failure.

| Item | Approach |
|---|---|
| Logical dumps | `scripts/backup-db.sh`: `pg_dump -Fc` of each database (5 + keycloak) into `~/backups/ecommerce/YYYY-MM-DD/`, keeping 7 days. Run on demand and by a user cron/systemd timer nightly when the stack is up |
| Copy to another device | `rsync` the backup folder to an **external USB drive** (and optionally the NTFS partition for convenience) |
| k3d environment | A `CronJob` running `pg_dump` into a PVC mapped to a host folder (`k3d` volume mount), so backups appear in the same `~/backups` tree |
| CloudNativePG Barman / WAL archiving | **Optional lab** (needs S3-compatible storage; spin up SeaweedFS temporarily). Not part of the baseline |
| Restore drill | Per milestone: restore all dumps into a fresh container, run smoke tests (`docs/runbooks/restore-database.md`). Target RTO ≤ 1 h, RPO ≤ 24 h |
| Keycloak | DB dump + realm configuration as code |

## 11. Personal data inventory

| Service › module | PII | On `CustomerDeleted` |
|---|---|---|
| Customer › Profiles | Email, name, phone, addresses | PII nulled, addresses deleted, Keycloak user disabled then deleted |
| Customer › Basket | customer_id only | Cart and wishlist deleted (in-process, same service) |
| Ordering › Orders / Shipping | Email snapshot, address per order | Pseudonymised (orders kept 7 years) |
| Catalog › Reviews | Display name | Replaced with "Former customer" or deleted (configurable) |
| Notification | Email, name, rendered emails | Recipient and notifications deleted |
| Payment | customer_id only | n/a |
| Logs and traces | Must not contain PII | Short retention (Aspire Dashboard is in-memory) |
