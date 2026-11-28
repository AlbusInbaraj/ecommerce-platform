#!/usr/bin/env bash
# Shows platform memory use against the 5 GB budget (docs/PROJECT_OVERVIEW.md §2). Usage: scripts/mem-report.sh [--short]
source "$(dirname "$0")/_common.sh"
budget_mb=5120

containers_mb=$(docker stats --no-stream --format '{{.Name}} {{.MemUsage}}' 2>/dev/null | awk '$1 ~ /^ecommerce-|^k3d-/ {
  v=$2; u=v; gsub(/[0-9.]/,"",u); gsub(/[^0-9.]/,"",v);
  if (u=="GiB") v*=1024; else if (u=="KiB") v/=1024; s+=v } END {printf "%d", s}')
procs_mb=$(ps -eo rss=,args= | awk '/(Catalog|Customer|Ordering|Payment|Notification)\.Api|ApiGateway|ng serve/ && !/awk/ {s+=$1} END {printf "%d", s/1024}')
msbuild=$(ps -eo args= | awk '/MSBuild\.dll/ && /nodeReuse:true/ && !/awk/' | wc -l)
total=$((containers_mb + procs_mb))

if [ "${1:-}" != "--short" ]; then
  info "Containers"; docker stats --no-stream --format '  {{.Name}}\t{{.MemUsage}}' | grep -E 'ecommerce-|k3d-' || true
  info "Local processes"; ps -eo rss=,args= | awk '/(Catalog|Customer|Ordering|Payment|Notification)\.Api|ApiGateway|ng serve/ && !/awk/ {printf "  %5d MB  %s\n", $1/1024, substr($0, index($0,$2), 70)}'
  info "System"; free -h | head -2 | sed 's/^/  /'
fi
printf '  Platform: %d MB of %d MB budget (containers %d MB + services/dev server %d MB)\n' "$total" "$budget_mb" "$containers_mb" "$procs_mb"
[ "$total" -le "$budget_mb" ] || warn "Over budget: stop services you are not working on."
[ "$msbuild" -eq 0 ] || warn "$msbuild idle MSBuild workers are holding memory: run 'dotnet build-server shutdown' (and set MSBUILDDISABLENODEREUSE=1 in ~/.bashrc)."
