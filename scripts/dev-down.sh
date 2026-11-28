#!/usr/bin/env bash
# Stops everything: apps started by dev-start.sh, then local infrastructure.
# Usage: scripts/dev-down.sh [--reset]   (--reset also deletes the database volume)
source "$(dirname "$0")/_common.sh"
"$REPO_ROOT/scripts/dev-stop.sh"
if [ "${1:-}" = "--reset" ]; then
  warn "Removing containers AND volumes (all local data will be lost)"
  "${COMPOSE[@]}" down --volumes
else
  "${COMPOSE[@]}" down
fi
ok "Infrastructure stopped"
