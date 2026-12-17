#!/bin/sh
# Programador mínimo del servicio `backup`: una copia al día a BACKUP_TIME_UTC (HH:MM, UTC).
# Sin cron ni privilegios: el contenedor corre como el usuario postgres con la raíz en solo lectura.
set -eu

at="${BACKUP_TIME_UTC:-02:30}"
case "$at" in
  [0-2][0-9]:[0-5][0-9]) ;;
  *) echo "[backup] BACKUP_TIME_UTC debe ser HH:MM (UTC), no '${at}'" >&2; exit 2 ;;
esac

echo "[backup] Copia diaria a las ${at} UTC en ${BACKUP_DIR:-/backups}; se conservan ${BACKUP_RETENTION_DAYS:-14} días; verificación: ${BACKUP_VERIFY:-true}"
last=""
while true; do
  today="$(date -u +%F)"
  if [ "$(date -u +%H:%M)" = "$at" ] && [ "$last" != "$today" ]; then
    if sh /backup/backup.sh; then
      last="$today"
    else
      echo "[backup] ERROR: la copia de ${today} ha fallado (se reintenta dentro de este minuto; si no, mañana). Revisa los logs" >&2
    fi
  fi
  sleep 20
done
