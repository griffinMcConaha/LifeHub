#!/bin/sh
# Restores one backup into the running database and data volume. Called by deploy/restore.sh
# with the app stopped. Usage: restore.sh <YYYY-MM-DD[_HHMM]|latest>
set -eu
export PGHOST="${PGHOST:-db}" PGUSER="${PGUSER:-lifehub}" PGDATABASE="${PGDATABASE:-lifehub}"
export PGPASSWORD="$(cat "${PGPASSWORD_FILE:-/run/secrets/postgres_password}")"
DATA_DIR="${DATA_DIR:-/data}"
OUT_ROOT="${BACKUP_DIR:-/backups}"
REMOTE="${RCLONE_REMOTE:-}"
want="${1:?usage: restore <YYYY-MM-DD[_HHMM]|latest>}"

pick() { ls -1d "$OUT_ROOT"/????-??-??_???? 2>/dev/null | sort -r | { if [ "$want" = latest ]; then cat; else grep "/$want"; fi; } | head -1; }
dir=$(pick || true)
if [ -z "$dir" ] && [ -n "$REMOTE" ]; then
  # Not on this server (for example a brand-new VM): fetch it from the off-server copy.
  name=$(rclone lsf --dirs-only "$REMOTE" | tr -d / | sort -r | { if [ "$want" = latest ]; then cat; else grep "^$want"; fi; } | head -1)
  [ -n "$name" ] || { echo "restore: no backup matching '$want' here or in $REMOTE" >&2; exit 1; }
  mkdir -p "$OUT_ROOT/$name" && rclone copy "$REMOTE/$name" "$OUT_ROOT/$name"
  dir="$OUT_ROOT/$name"
fi
[ -n "$dir" ] || { echo "restore: no backup matching '$want' in $OUT_ROOT" >&2; exit 1; }

echo "restore: checking $dir"
(cd "$dir" && sha256sum -c SHA256SUMS)

echo "restore: database"
pg_restore --clean --if-exists --no-owner --exit-on-error -d "$PGDATABASE" "$dir/db.dump"

# The dump was taken mid-run, so its own backup_runs row still says Running.
psql -X -q -c "UPDATE backup_runs SET \"Status\"='Succeeded', \"FinishedAt\"=\"StartedAt\" WHERE \"Status\"='Running';"

echo "restore: covers, photos and keys"
find "$DATA_DIR" -mindepth 1 -delete
tar -xzf "$dir/data.tar.gz" -C "$DATA_DIR"
# The app runs as the non-root "app" user (uid 1654 in the .NET images).
chown -R "${APP_UID:-1654}:${APP_UID:-1654}" "$DATA_DIR"
echo "restore: done ($(basename "$dir"))"
