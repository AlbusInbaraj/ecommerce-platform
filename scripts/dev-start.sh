#!/usr/bin/env bash
# Starts the whole local stack with one command: infrastructure (Compose), Catalog API, gateway and the Angular dev server.
# Usage: scripts/dev-start.sh [--no-web]     (--no-web skips ng serve, ~1 GB less RAM, for backend-only work)
# Stop with scripts/dev-stop.sh (apps only) or scripts/dev-down.sh (apps + infrastructure).
# Logs: .run/logs/<app>.log   (follow with: tail -f .run/logs/*.log)
source "$(dirname "$0")/_common.sh"

with_web=1
for arg in "$@"; do
  case "$arg" in
    --no-web) with_web=0 ;;
    -h|--help) sed -n 2,5p "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) fail "Unknown option: $arg"; exit 2 ;;
  esac
done

RUN_DIR="$REPO_ROOT/.run"
mkdir -p "$RUN_DIR/logs" "$RUN_DIR/pids"

# name | port | readiness URL | working dir | command   (ports come from each project's Properties/launchSettings.json)
apps=(
  "catalog|5101|http://localhost:5101/health/ready|backend|dotnet run --no-build --project services/catalog/src/Catalog.Api"
  "gateway|5000|http://localhost:5000/health/ready|backend|dotnet run --no-build --project gateway/ApiGateway"
)
[ "$with_web" -eq 1 ] && apps+=("web|4200|http://localhost:4200/|frontend|npx ng serve --port 4200")

is_running() { local f="$RUN_DIR/pids/$1.pid"; [ -f "$f" ] && kill -0 "$(cat "$f")" 2>/dev/null; }
port_busy()  { (exec 3<>"/dev/tcp/127.0.0.1/$1") 2>/dev/null; }

# 1. Infrastructure
if "$REPO_ROOT/scripts/dev-up.sh" >"$RUN_DIR/logs/infra.log" 2>&1; then
  ok "Infrastructure up (PostgreSQL, Aspire Dashboard)"
else
  fail "Infrastructure failed to start:"; cat "$RUN_DIR/logs/infra.log"; exit 1
fi

# 2. Refuse to start an app whose port is taken by something we did not start
for entry in "${apps[@]}"; do
  IFS='|' read -r name port _ _ _ <<<"$entry"
  if ! is_running "$name" && port_busy "$port"; then
    fail "Port $port ($name) is already in use by another process. Stop it first (e.g. 'ss -ltnp | grep :$port')."; exit 1
  fi
done

# 3. Build the backend once, sequentially: two parallel 'dotnet run' builds would fight over the shared BuildingBlocks obj/ folders.
info "Building backend"
if ! (cd "$REPO_ROOT/backend" \
      && dotnet build services/catalog/src/Catalog.Api -nologo -v q >"$RUN_DIR/logs/build.log" 2>&1 \
      && dotnet build gateway/ApiGateway -nologo -v q >>"$RUN_DIR/logs/build.log" 2>&1); then
  fail "Backend build failed, see .run/logs/build.log"; tail -20 "$RUN_DIR/logs/build.log"; exit 1
fi
ok "Backend built"

if [ "$with_web" -eq 1 ] && [ ! -d "$REPO_ROOT/frontend/node_modules" ]; then
  info "Installing frontend packages (first run)"
  (cd "$REPO_ROOT/frontend" && npm ci --no-audit --no-fund >/dev/null) && ok "Frontend packages installed"
fi

# 4. Start apps, each in its own process group so dev-stop.sh can stop it together with its children.
info "Starting apps"
for entry in "${apps[@]}"; do
  IFS='|' read -r name port _ dir cmd <<<"$entry"
  if is_running "$name"; then ok "$name already running (pid $(cat "$RUN_DIR/pids/$name.pid"))"; continue; fi
  # 'exec' replaces the background subshell (so no copy of this script lingers holding our stdout), and the app
  # writes its own pid: $$ after setsid is its process group id, which dev-stop.sh signals.
  (cd "$REPO_ROOT/$dir" && exec setsid bash -c "echo \$\$ >'$RUN_DIR/pids/$name.pid'; exec $cmd" >"$RUN_DIR/logs/$name.log" 2>&1 < /dev/null) &
  for _ in $(seq 1 50); do [ -s "$RUN_DIR/pids/$name.pid" ] && break; sleep 0.1; done
done

# 5. Wait until every app answers its readiness URL.
deadline=$((SECONDS + 180))
for entry in "${apps[@]}"; do
  IFS='|' read -r name _ url _ _ <<<"$entry"
  until [ "$(curl -s -o /dev/null -w '%{http_code}' "$url" 2>/dev/null)" = 200 ]; do
    if ! is_running "$name"; then
      fail "$name exited during startup:"
      reason=$(grep -m1 -E 'Unhandled exception|Exception( \(|:)|[Ee]rror:|ERR!' "$RUN_DIR/logs/$name.log" || tail -5 "$RUN_DIR/logs/$name.log")
      printf '%s\n' "$reason" | cut -c1-300 | sed 's/^ */    /'
      warn "Full log: .run/logs/$name.log · stop the apps that did start: scripts/dev-stop.sh"; exit 1
    fi
    if [ "$SECONDS" -ge "$deadline" ]; then fail "$name not ready after 180 s, see .run/logs/$name.log (stop with scripts/dev-stop.sh)"; exit 1; fi
    sleep 2
  done
  ok "$name ready"
done

cat <<TXT

  Storefront        http://localhost:4200        $([ "$with_web" -eq 1 ] || echo '(skipped: --no-web)')
  Admin shell       http://localhost:4200/admin
  API via gateway   http://localhost:5000/api/v1/categories
  Catalog API docs  http://localhost:5101/scalar
  Aspire Dashboard  http://localhost:18888

  Logs: tail -f .run/logs/*.log      Stop: scripts/dev-stop.sh (apps) · scripts/dev-down.sh (everything)

TXT
"$REPO_ROOT/scripts/mem-report.sh" --short
