#!/usr/bin/env bash
# Restore LifeHub from a backup: deploy/restore.sh 2026-12-09   (or: latest)
# Stops the app, restores the database and the covers/photos volume, starts the app again.
# On a brand-new server, set up deploy/.env, secrets and rclone first: the backup is then
# fetched from the off-server copy if it isn't on this machine.
set -euo pipefail
cd "$(dirname "$0")"
want="${1:-}"
if [[ -z "$want" ]]; then
  echo "usage: deploy/restore.sh <YYYY-MM-DD[_HHMM]|latest>" >&2
  echo "backups on this server:" >&2
  ls -1 "${BACKUP_HOST_DIR:-./backups}" 2>/dev/null | grep -E '^[0-9]{4}-' | sort -r | head -10 >&2 || true
  exit 2
fi
compose=(docker compose ${COMPOSE_FILES:-})
"${compose[@]}" up -d db
"${compose[@]}" stop app backup >/dev/null 2>&1 || true
"${compose[@]}" run --rm --no-deps --entrypoint /usr/local/bin/restore.sh backup "$want"
"${compose[@]}" up -d
echo "Restored. Sign in as usual; the library is as it was at that backup."
