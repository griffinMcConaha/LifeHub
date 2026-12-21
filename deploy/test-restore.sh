#!/usr/bin/env bash
# End-to-end check that a backup can be restored: starts a throwaway stack, takes a backup
# through the app's trigger file, wipes the database and the data volume, runs restore.sh,
# and compares before and after. Used by CI; safe to run locally (separate project name).
set -euo pipefail
cd "$(dirname "$0")"
tmp=$(mktemp -d)
export COMPOSE_PROJECT_NAME=lifehub-restoretest
export LIFEHUB_DOMAIN=localhost ACME_EMAIL=test@example.invalid
export BACKUP_HOST_DIR="$tmp/backups" RCLONE_CONFIG_DIR="$tmp/rclone" TEST_SECRETS="$tmp/secrets"
mkdir -p "$BACKUP_HOST_DIR" "$RCLONE_CONFIG_DIR" "$TEST_SECRETS"
head -c 24 /dev/urandom | base64 | tr -d '/+=' > "$TEST_SECRETS/postgres_password"
: > "$TEST_SECRETS/discogs_token"
: > "$TEST_SECRETS/tmdb_token"
: > "$TEST_SECRETS/finance_key"
: > "$TEST_SECRETS/ntfy_token"
: > "$TEST_SECRETS/smtp_password"
: > "$TEST_SECRETS/spotify_client_secret"
: > "$TEST_SECRETS/steam_api_key"
: > "$TEST_SECRETS/itad_api_key"
: > "$TEST_SECRETS/ebay_client_secret"
: > "$TEST_SECRETS/mail_app_password"
cat > "$tmp/override.yml" <<YAML
services:
  caddy:
    # The test never talks to Caddy. Binding the host's ports 80 and 443 only makes it
    # fail when something else on the machine already holds them.
    ports: !reset []
  app:
    environment:
      # The test needs no internet: sample data and fake metadata clients.
      LifeHub__ExternalClients: Fake
secrets:
  postgres_password:
    file: $TEST_SECRETS/postgres_password
  discogs_token:
    file: $TEST_SECRETS/discogs_token
  tmdb_token:
    file: $TEST_SECRETS/tmdb_token
  finance_key:
    file: $TEST_SECRETS/finance_key
  ntfy_token:
    file: $TEST_SECRETS/ntfy_token
  smtp_password:
    file: $TEST_SECRETS/smtp_password
  spotify_client_secret:
    file: $TEST_SECRETS/spotify_client_secret
  steam_api_key:
    file: $TEST_SECRETS/steam_api_key
  itad_api_key:
    file: $TEST_SECRETS/itad_api_key
  ebay_client_secret:
    file: $TEST_SECRETS/ebay_client_secret
  mail_app_password:
    file: $TEST_SECRETS/mail_app_password
YAML
export COMPOSE_FILES="-f docker-compose.yml -f $tmp/override.yml"
dc() { docker compose $COMPOSE_FILES "$@"; }
cleanup() {
  dc down -v --remove-orphans >/dev/null 2>&1 || true
  # The backup job writes as root; remove its files the same way.
  docker run --rm -v "$tmp:/t" --entrypoint sh lifehub-backup:latest -c 'rm -rf /t/*' >/dev/null 2>&1 || true
  rm -rf "$tmp" 2>/dev/null || true
}
trap cleanup EXIT

psqlq() { dc exec -T db psql -U lifehub -d lifehub -X -t -A -c "$1"; }
wait_healthy() {
  for _ in $(seq 1 90); do
    [[ "$(docker inspect -f '{{.State.Health.Status}}' "$(dc ps -q app)" 2>/dev/null)" == healthy ]] && return 0
    sleep 2
  done
  dc logs app | tail -40; echo "app never became healthy" >&2; return 1
}
fingerprint() {
  echo "releases=$(psqlq 'select count(*) from mv_releases') copies=$(psqlq 'select count(*) from mv_copies') plays=$(psqlq 'select count(*) from mv_plays')"
  echo "files=$(dc exec -T backup sh -c 'cd /data && find . -type f ! -name backup-requested | sort | xargs sha256sum | sha256sum')"
}

if [[ -n "${SKIP_BUILD:-}" ]]; then build=--no-build; else build=--build; fi
dc up -d "$build" db app backup
wait_healthy
before=$(fingerprint)
echo "before: $before"
[[ "$before" != *"releases=0 "* ]] || { echo "expected sample data in a fresh install" >&2; exit 1; }

echo "== Back up now (the same trigger file the Settings button writes)"
dc exec -T backup touch /data/backup-requested
for _ in $(seq 1 60); do
  status=$(psqlq 'select "Status" from backup_runs order by "Id" desc limit 1')
  [[ "$status" == Succeeded || "$status" == Failed ]] && break
  sleep 2
done
[[ "$status" == Succeeded ]] || { dc logs backup; psqlq 'select * from backup_runs'; exit 1; }

echo "== Losing everything"
dc stop app
psqlq 'drop schema public cascade; create schema public;'
dc exec -T backup sh -c 'find /data -mindepth 1 -delete'

echo "== Restoring"
./restore.sh latest
wait_healthy
after=$(fingerprint)
echo "after:  $after"
[[ "$before" == "$after" ]] || { echo "restore did not bring everything back" >&2; exit 1; }
[[ "$(psqlq "select count(*) from backup_runs where \"Status\"='Running'")" == 0 ]] || { echo "a backup run was left Running" >&2; exit 1; }
mode=$(dc run --rm --no-deps --entrypoint sh backup -c 'stat -c %a /backups/*/db.dump' | tail -1 | tr -d '\r')
[[ "$mode" == 600 ]] || { echo "backup files should be private (600), got $mode" >&2; exit 1; }
echo "Restore test passed."
