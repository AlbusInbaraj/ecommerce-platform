#!/usr/bin/env bash
# Runs once, when the postgres volume is first created.
# Creates one database + one login role per service (database-per-service, docs/DATABASE_DESIGN.md §2).
# Local development credentials only: <service>_svc / <service><SERVICE_DB_PASSWORD_SUFFIX>.
set -euo pipefail

suffix="${SERVICE_DB_PASSWORD_SUFFIX:-_dev_password}"

for svc in catalog customer ordering payment notification keycloak; do
  role="${svc}_svc"
  [ "$svc" = "keycloak" ] && role="keycloak"
  db="${svc}_db"
  echo "Creating role ${role} and database ${db}"
  psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres <<SQL
CREATE ROLE ${role} LOGIN PASSWORD '${svc}${suffix}';
CREATE DATABASE ${db} OWNER ${role};
REVOKE ALL ON DATABASE ${db} FROM PUBLIC;
SQL
  # pg_stat_statements for query diagnostics (requires superuser to create the extension).
  psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$db" -c "CREATE EXTENSION IF NOT EXISTS pg_stat_statements;"
done
