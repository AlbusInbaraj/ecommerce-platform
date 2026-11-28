#!/usr/bin/env bash
# First-time setup: checks prerequisites, restores dependencies, starts infrastructure.
source "$(dirname "$0")/_common.sh"
problems=0

info "Checking prerequisites"
if docker info >/dev/null 2>&1; then ok "Docker reachable"; else fail "Docker not reachable (add yourself to the docker group: sudo usermod -aG docker \$USER, then log out/in)"; problems=$((problems+1)); fi
if dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; then ok ".NET SDK 10 ($(dotnet --version))"; else fail ".NET SDK 10 missing"; problems=$((problems+1)); fi
if node --version 2>/dev/null | grep -qE '^v(24|2[5-9])\.'; then ok "Node.js $(node --version)"; else fail "Node.js 24 LTS required"; problems=$((problems+1)); fi
watches=$(cat /proc/sys/fs/inotify/max_user_watches)
if [ "$watches" -ge 524288 ]; then ok "inotify watches: $watches"; else warn "inotify watches $watches < 524288 (ng serve/dotnet watch may fail): echo fs.inotify.max_user_watches=524288 | sudo tee /etc/sysctl.d/60-inotify.conf && sudo sysctl --system"; fi
free_gb=$(df -BG --output=avail "$(docker info -f '{{.DockerRootDir}}' 2>/dev/null || echo /)" 2>/dev/null | tail -1 | tr -dc '0-9')
if [ "${free_gb:-0}" -ge 15 ]; then ok "Free disk for Docker: ${free_gb} GB"; else warn "Only ${free_gb:-?} GB free for Docker (budget ~15 GB): docker system prune"; fi
[ "$problems" -eq 0 ] || { fail "Fix the problems above and re-run."; exit 1; }

info "Preparing configuration"
[ -f "$REPO_ROOT/deploy/compose/.env" ] || { cp "$REPO_ROOT/deploy/compose/.env.example" "$REPO_ROOT/deploy/compose/.env"; ok "Created deploy/compose/.env from .env.example"; }

info "Restoring backend (NuGet, dotnet tools)"
(cd "$REPO_ROOT/backend" && dotnet tool restore >/dev/null && dotnet restore ECommerce.slnx --locked-mode >/dev/null) && ok "Backend restored"

info "Installing frontend packages"
(cd "$REPO_ROOT/frontend" && npm ci --no-audit --no-fund >/dev/null) && ok "Frontend packages installed"

"$REPO_ROOT/scripts/dev-up.sh"

cat <<'TXT'

Next step: start the apps (Catalog API, gateway, Angular) with one command:
  scripts/dev-start.sh            # add --no-web for backend-only work; stop with scripts/dev-stop.sh
TXT
