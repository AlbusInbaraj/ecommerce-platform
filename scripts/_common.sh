#!/usr/bin/env bash
# Shared helpers for scripts/*.sh
set -euo pipefail
REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
COMPOSE=(docker compose --project-directory "$REPO_ROOT/deploy/compose" -f "$REPO_ROOT/deploy/compose/compose.yaml")
# Laptop setting (see docs): never keep idle MSBuild worker processes alive after a build.
export MSBUILDDISABLENODEREUSE=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1 NG_CLI_ANALYTICS=false
info() { printf '\033[1;34m==>\033[0m %s\n' "$*"; }
ok()   { printf '\033[1;32m ✔\033[0m %s\n' "$*"; }
warn() { printf '\033[1;33m !\033[0m %s\n' "$*"; }
fail() { printf '\033[1;31m ✘\033[0m %s\n' "$*"; }
