#!/bin/sh
# One backup run. Records itself in backup_runs so Settings can show it.
#   /backups/<YYYY-MM-DD_HHMM>/db.dump     pg_dump custom format
#   /backups/<YYYY-MM-DD_HHMM>/data.tar.gz covers, photos, data-protection keys
#   /backups/<YYYY-MM-DD_HHMM>/SHA256SUMS
set -eu
# Dumps hold everything: readable by root only.
umask 077
export PGHOST="${PGHOST:-db}" PGUSER="${PGUSER:-lifehub}" PGDATABASE="${PGDATABASE:-lifehub}"
export PGPASSWORD="$(cat "${PGPASSWORD_FILE:-/run/secrets/postgres_password}")"
DATA_DIR="${DATA_DIR:-/data}"
OUT_ROOT="${BACKUP_DIR:-/backups}"
KEEP="${BACKUP_KEEP:-14}"
REMOTE="${RCLONE_REMOTE:-}"

sql() { psql -X -q -t -A -v ON_ERROR_STOP=1 -c "$1"; }
quote() { printf "%s" "$1" | sed "s/'/''/g"; }

if [ -n "$REMOTE" ]; then destination="server + $REMOTE"; else destination="server only (no off-server copy set up)"; fi
run_id=$(sql "INSERT INTO backup_runs (\"StartedAt\", \"Destination\", \"Status\") VALUES (now() at time zone 'utc', '$(quote "$destination")', 'Running') RETURNING \"Id\";" | head -1)

name=$(date +%F_%H%M)
dir="$OUT_ROOT/$name"
fail() {
  echo "backup: FAILED: $1" >&2
  sql "UPDATE backup_runs SET \"Status\"='Failed', \"FinishedAt\"=now() at time zone 'utc', \"Error\"='$(quote "$1" | cut -c1-1900)' WHERE \"Id\"=$run_id;" || true
  rm -rf "$dir.partial"
  exit 1
}

mkdir -p "$dir.partial"
pg_dump -Fc -f "$dir.partial/db.dump" 2>"$dir.partial/err" || fail "pg_dump: $(cat "$dir.partial/err")"
tar -czf "$dir.partial/data.tar.gz" -C "$DATA_DIR" --exclude=./backup-requested . 2>"$dir.partial/err" || fail "tar: $(cat "$dir.partial/err")"
rm -f "$dir.partial/err"
(cd "$dir.partial" && sha256sum db.dump data.tar.gz > SHA256SUMS)
rm -rf "$dir" && mv "$dir.partial" "$dir"

if [ -n "$REMOTE" ]; then
  rclone copy "$dir" "$REMOTE/$name" 2>/tmp/rclone.err || fail "off-server copy: $(tail -3 /tmp/rclone.err)"
fi

# Keep the newest $KEEP locally. The off-server copy keeps its own history (set retention there).
ls -1d "$OUT_ROOT"/????-??-??_???? 2>/dev/null | sort -r | tail -n +$((KEEP + 1)) | xargs -r rm -rf

size=$(( $(wc -c < "$dir/db.dump") + $(wc -c < "$dir/data.tar.gz") ))
sql "UPDATE backup_runs SET \"Status\"='Succeeded', \"FinishedAt\"=now() at time zone 'utc', \"SizeBytes\"=$size WHERE \"Id\"=$run_id;"
echo "backup: $name ok ($size bytes) -> $destination"
