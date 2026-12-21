#!/usr/bin/env bash
# Update a running LifeHub safely: deploy/update.sh
#
#   1. Gets the newest images: pulls them when LIFEHUB_IMAGE points at a registry (what CI
#      publishes after every green push to main), or builds this checkout when it doesn't.
#   2. Stops there if nothing changed.
#   3. Takes a backup, so there is a copy from just before the update.
#   4. Restarts on the new images (migrations run on start) and waits for the health check.
#   5. If the app doesn't come up healthy, puts every previous image back and says how to
#      restore the backup from step 3 (needed only if a migration had already run).
#
# Run it by hand, or nightly with deploy/systemd/lifehub-update.timer (see deploy/README.md).
set -euo pipefail
cd "$(dirname "$0")"
# shellcheck disable=SC2206 # COMPOSE_FILES is "-f a.yml -f b.yml", split on purpose (as restore.sh does)
compose=(docker compose ${COMPOSE_FILES:-})
log() { printf '%s update: %s\n' "$(date '+%F %T')" "$*"; }

[[ -f .env ]] || { echo "deploy/.env is missing: copy .env.example and fill it in first" >&2; exit 2; }
# Only one update at a time (the timer and a manual run could overlap).
exec 9>"${TMPDIR:-/tmp}/lifehub-update.lock"
flock -n 9 || { log "another update is running"; exit 0; }

# An optional secret added in a newer docker-compose.yml starts empty (that feature off), so
# compose doesn't refuse to start over a file that isn't there yet. Existing files are never touched.
if [[ -d secrets ]]; then
  for name in discogs_token tmdb_token finance_key ntfy_token smtp_password spotify_client_secret steam_api_key mail_app_password itad_api_key ebay_client_secret; do
    [[ -e "secrets/$name" ]] || { : > "secrets/$name"; chmod 600 "secrets/$name"; }
  done
fi

mapfile -t images < <("${compose[@]}" config --images | sort -u)
image_id() { docker image inspect --format '{{.Id}}' "$1" 2>/dev/null || true; }
# One service's image. (`config --images app` also lists the images of what app depends on.)
service_image() {
  "${compose[@]}" config | awk -v svc="  $1:" '
    /^[^ ]/ { top = ($0 == "services:") }
    top && /^  [^ ]/ { mine = ($0 == svc) }
    top && mine && /^    image: / { print $2 }'
}
declare -A before
for img in "${images[@]}"; do before[$img]=$(image_id "$img"); done

# LifeHub's own images: pulled when they name a registry, otherwise built from this checkout.
# (docker pull, not compose pull: compose only warns when a buildable image fails to pull.)
for svc in app backup; do
  img=$(service_image "$svc")
  [[ -n "$img" ]] || { log "couldn't read the image name of $svc from docker-compose.yml" >&2; exit 1; }
  if [[ "$img" == */* ]]; then
    log "pulling $img"
    docker pull --quiet "$img" >/dev/null || {
      log "couldn't pull $img: is the package public on GitHub, or is this server logged in to ghcr.io?" >&2
      exit 1
    }
  else
    log "building $svc from this checkout (git pull first for new code; set LIFEHUB_IMAGE to skip building)"
    "${compose[@]}" build --pull "$svc"
  fi
done
# Everyone else's images: Caddy, Postgres and, with the ask profile, Ollama.
"${compose[@]}" pull --quiet --ignore-buildable

changed=()
for img in "${images[@]}"; do
  [[ "$(image_id "$img")" == "${before[$img]}" ]] || changed+=("$img")
done
running=$("${compose[@]}" ps -q app 2>/dev/null || true)
if [[ ${#changed[@]} -eq 0 && -n "$running" ]]; then
  log "already up to date"
  exit 0
fi
log "new: ${changed[*]:-(first start)}"

backups_dir=$(grep -E '^BACKUP_HOST_DIR=' .env | tail -1 | cut -d= -f2- || true)
backups_dir=${BACKUP_HOST_DIR:-${backups_dir:-./backups}}
# shellcheck disable=SC2010 # backup folder names are dates the backup job makes
newest_backup() { ls -1 "$backups_dir" 2>/dev/null | grep -E '^[0-9]{4}-[0-9]{2}-[0-9]{2}_[0-9]{4}$' | sort | tail -1 || true; }
backup=""
if [[ -n "$("${compose[@]}" ps -q backup 2>/dev/null || true)" ]]; then
  log "backing up first"
  if "${compose[@]}" exec -T backup /usr/local/bin/backup.sh; then
    backup=$(newest_backup)
    log "backup ${backup:-taken}"
  else
    log "the backup failed, so nothing was changed; see: docker compose logs backup" >&2
    exit 1
  fi
else
  log "the backup job isn't running yet (first start?), so no backup before this update"
fi

wait_healthy() {
  local id status
  for _ in $(seq 1 90); do
    id=$("${compose[@]}" ps -q app 2>/dev/null || true)
    status=$(docker inspect -f '{{.State.Health.Status}}' "$id" 2>/dev/null || true)
    [[ "$status" == healthy ]] && return 0
    [[ "$status" == unhealthy ]] && return 1
    sleep 2
  done
  return 1
}

log "restarting on the new images"
"${compose[@]}" up -d --no-build --remove-orphans
if wait_healthy; then
  docker image prune -f >/dev/null
  log "done: LifeHub is healthy"
  exit 0
fi

log "the app didn't come up healthy; last lines of its log:" >&2
"${compose[@]}" logs --tail 40 app >&2 || true
rolled_back=()
for img in "${changed[@]}"; do
  if [[ -n "${before[$img]}" ]]; then
    docker tag "${before[$img]}" "$img"
    rolled_back+=("$img")
  fi
done
if [[ ${#rolled_back[@]} -gt 0 ]]; then
  log "putting the previous images back: ${rolled_back[*]}" >&2
  "${compose[@]}" up -d --no-build --remove-orphans
  if wait_healthy; then
    log "the previous version is running again" >&2
  else
    log "the previous version isn't healthy either" >&2
  fi
fi
if [[ -n "$backup" ]]; then
  log "if a migration had already run, restore the backup from just before: deploy/restore.sh $backup" >&2
fi
exit 1
