#!/usr/bin/env bash
# Stops the apps started by scripts/dev-start.sh (Catalog API, gateway, Angular dev server). Infrastructure keeps running.
# Usage: scripts/dev-stop.sh
source "$(dirname "$0")/_common.sh"
PID_DIR="$REPO_ROOT/.run/pids"
shopt -s nullglob
stopped=0

# Each app runs in its own process group (setsid) whose id is in the pid file, so signalling the group
# also stops the 'dotnet run' child (the real API process) and ng's esbuild workers.
group_alive() { kill -0 -- "-$1" 2>/dev/null; }

for f in "$PID_DIR"/*.pid; do
  name=$(basename "$f" .pid); pgid=$(cat "$f")
  if [ -n "$pgid" ] && group_alive "$pgid"; then
    kill -TERM -- "-$pgid" 2>/dev/null || true
    for _ in $(seq 1 20); do group_alive "$pgid" || break; sleep 0.5; done
    if group_alive "$pgid"; then kill -KILL -- "-$pgid" 2>/dev/null || true; sleep 0.5; fi
    if group_alive "$pgid"; then
      fail "$name (process group $pgid) is still running; stop it manually: kill -KILL -- -$pgid"; continue
    fi
    ok "Stopped $name"; stopped=$((stopped + 1))
  fi
  rm -f "$f"
done

[ "$stopped" -gt 0 ] || ok "No apps were running"
