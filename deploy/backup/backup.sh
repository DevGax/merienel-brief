#!/bin/sh
# Copia de seguridad de PostgreSQL (docs/OPERATIONS.md §5). Se ejecuta en el servicio `backup`, a diario
# desde backup-loop.sh o a mano:
#   docker compose --env-file deploy/.env -f deploy/docker-compose.yml [-f deploy/docker-compose.prod.yml] exec backup sh /backup/backup.sh
#
# - pg_dump en formato custom, sin propietarios ni permisos (--no-owner --no-acl): al restaurar, el
#   migrador vuelve a crear el rol de ejecución y sus permisos (ADR-031).
# - Se escribe a un .partial y solo se renombra si `pg_restore --list` lo lee entero.
# - Suma SHA-256 al lado. Con BACKUP_VERIFY=true (por defecto) se restaura en una base temporal y se
#   comprueba (verify-restore.sh): cada copia queda probada.
# - Retención: se borran las copias de más de BACKUP_RETENTION_DAYS días.
set -eu

dir="${BACKUP_DIR:-/backups}"
retention="${BACKUP_RETENTION_DAYS:-14}"
verify="${BACKUP_VERIFY:-true}"
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
name="merienel-${stamp}.dump"
file="${dir}/${name}"
partial="${file}.partial"

mkdir -p "$dir"
trap 'rm -f "$partial"' EXIT

echo "[backup] $(date -u +%FT%TZ) Copiando la base ${PGDATABASE} a ${name}"
pg_dump --format=custom --compress=6 --no-owner --no-acl --file="$partial"
pg_restore --list "$partial" > /dev/null
mv "$partial" "$file"
(cd "$dir" && sha256sum "$name" > "${name}.sha256")
echo "[backup] Copia lista: $(du -h "$file" | cut -f1)"

if [ "$verify" = "true" ]; then
  sh /backup/verify-restore.sh "$file"
fi

# Retención por antigüedad (nunca borra la copia recién hecha: tiene minutos).
find "$dir" -maxdepth 1 -name 'merienel-*.dump' -mtime +"$retention" -print -exec rm -f {} \; \
  | sed 's/^/[backup] Borrada por antigüedad: /'
find "$dir" -maxdepth 1 -name 'merienel-*.dump.sha256' -mtime +"$retention" -exec rm -f {} \;
date -u +%FT%TZ > "${dir}/last-success"
echo "[backup] Hecho"
