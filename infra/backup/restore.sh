#!/bin/sh
# Restores a backup into the production database. STOPS THE GAME SERVER first, and replaces every table.
#   docker compose -f infra/docker-compose.yml run --rm backup /backup/restore.sh /backups/kiy-20270101-0600.dump
# Run with no argument to list the backups.
set -eu
if [ $# -eq 0 ]; then ls -lh /backups /backups/weekly; exit 0; fi
file=$1
[ -f "$file" ] || { echo "no such backup: $file"; exit 1; }
pg_restore --list "$file" > /dev/null
echo "Restoring $file into database kiy on db. Stop the server first: docker compose -f infra/docker-compose.yml stop server"
printf "Type RESTORE to continue: "
read -r answer
[ "$answer" = "RESTORE" ] || { echo "cancelled"; exit 1; }
pg_restore -h db -U kiy -d kiy --clean --if-exists --no-owner "$file"
echo "restored. Start the server again: docker compose -f infra/docker-compose.yml start server"
