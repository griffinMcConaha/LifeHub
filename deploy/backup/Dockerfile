# Backup job: pg_dump + a tarball of the data volume, kept locally and (optionally)
# copied off the server with rclone. Runs nightly and whenever the app drops a trigger file.
FROM postgres:17-alpine
RUN apk add --no-cache rclone tzdata
COPY backup.sh restore.sh loop.sh /usr/local/bin/
RUN chmod +x /usr/local/bin/backup.sh /usr/local/bin/restore.sh /usr/local/bin/loop.sh
ENTRYPOINT ["/usr/local/bin/loop.sh"]
