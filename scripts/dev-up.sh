#!/usr/bin/env bash
# Starts local infrastructure (Docker Compose). Usage: scripts/dev-up.sh
source "$(dirname "$0")/_common.sh"
if docker ps --format '{{.Names}}' | grep -q '^k3d-'; then
  fail "A k3d cluster is running. Stop it first (Compose and k3d together exceed the RAM budget)."; exit 1
fi
info "Starting infrastructure"
"${COMPOSE[@]}" up -d --wait
port=$(grep -E '^POSTGRES_HOST_PORT=' "$REPO_ROOT/deploy/compose/.env" 2>/dev/null | cut -d= -f2); port=${port:-5433}
cat <<TXT

  PostgreSQL        localhost:${port}   (databases: catalog_db, customer_db, ordering_db, payment_db, notification_db, keycloak_db)
  Aspire Dashboard  http://localhost:18888   (traces, metrics, logs)

TXT
"$REPO_ROOT/scripts/mem-report.sh" --short
