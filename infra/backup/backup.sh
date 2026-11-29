#!/bin/sh
# Database backups for the production stack (runs inside the "backup" service of infra/docker-compose.yml).
# Every KIY_BACKUP_EVERY_HOURS (default 6) a compressed pg_dump goes to /backups:
#   kiy-YYYYMMDD-HHMM.dump   kept KIY_BACKUP_KEEP_DAYS days (default 14)
#   weekly/kiy-YYYY-WW.dump  the first dump of each week, kept KIY_BACKUP_KEEP_WEEKS weeks (default 12)
# Each dump is checked with pg_restore --list before it counts. Optional off-site copy: set KIY_BACKUP_RSYNC to an
# rsync target (e.g. u123@u123.your-storagebox.de:kiy) and mount an SSH key at /root/.ssh (see docs/LAUNCH.md §3).
set -eu
EVERY=${KIY_BACKUP_EVERY_HOURS:-6}
KEEP_DAYS=${KIY_BACKUP_KEEP_DAYS:-14}
KEEP_WEEKS=${KIY_BACKUP_KEEP_WEEKS:-12}
mkdir -p /backups/weekly

once() {
  stamp=$(date -u +%Y%m%d-%H%M)
  file=/backups/kiy-$stamp.dump
  tmp=$file.part
  if ! pg_dump -h "${KIY_BACKUP_HOST:-db}" -U "${KIY_BACKUP_USER:-kiy}" -d "${KIY_BACKUP_DB:-kiy}" -Fc -Z 6 -f "$tmp"; then echo "backup FAILED at $stamp"; rm -f "$tmp"; return 1; fi
  if ! pg_restore --list "$tmp" > /dev/null; then echo "backup UNREADABLE at $stamp"; rm -f "$tmp"; return 1; fi
  mv "$tmp" "$file"
  week=/backups/weekly/kiy-$(date -u +%G-%V).dump
  [ -f "$week" ] || cp "$file" "$week"
  find /backups -maxdepth 1 -name 'kiy-*.dump' -mtime +"$KEEP_DAYS" -delete
  find /backups/weekly -name 'kiy-*.dump' -mtime +$((KEEP_WEEKS * 7)) -delete
  echo "backup ok: $file ($(du -h "$file" | cut -f1))"
  if [ -n "${KIY_BACKUP_RSYNC:-}" ]; then
    rsync -a --delete -e "ssh -o StrictHostKeyChecking=accept-new" /backups/ "$KIY_BACKUP_RSYNC/" && echo "off-site copy ok" || echo "off-site copy FAILED"
  fi
}

if [ "${1:-}" = "--once" ]; then once; exit $?; fi
while true; do
  once || true
  sleep $((EVERY * 3600))
done
