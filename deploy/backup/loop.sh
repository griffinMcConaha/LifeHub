#!/bin/sh
# Waits for the nightly time (BACKUP_TIME, local to TZ) or the app's "Back up now" trigger file.
set -eu
TRIGGER="${DATA_DIR:-/data}/backup-requested"
AT="${BACKUP_TIME:-02:00}"
last_day=""
echo "backup: nightly at $AT ($TZ), watching $TRIGGER"
while true; do
  if [ -f "$TRIGGER" ]; then
    rm -f "$TRIGGER"
    echo "backup: requested from the app"
    /usr/local/bin/backup.sh || true
  fi
  today=$(date +%F)
  if [ "$(date +%H:%M)" = "$AT" ] && [ "$last_day" != "$today" ]; then
    last_day="$today"
    /usr/local/bin/backup.sh || true
  fi
  sleep 15
done
