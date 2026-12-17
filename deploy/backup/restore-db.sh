#!/bin/sh
# Restauración DESTRUCTIVA de la base en uso a partir de una copia (lo llama deploy/scripts/restore.sh,
# que antes para la API, el Worker y la web, y después ejecuta el migrador). No lo lances a mano con la
# aplicación en marcha.
set -eu

file="${1:?Uso: restore-db.sh <fichero .dump>}"
db="${PGDATABASE:?}"

if [ -f "${file}.sha256" ]; then
  (cd "$(dirname "$file")" && sha256sum -c "$(basename "$file").sha256")
else
  echo "[restore] AVISO: ${file} no tiene suma SHA-256; se comprueba solo que pg_restore la lee" >&2
fi
pg_restore --list "$file" > /dev/null

psql_admin() { psql --dbname=postgres -v ON_ERROR_STOP=1 -qtAc "$1"; }

echo "[restore] Sustituyendo la base ${db} por $(basename "$file")"
psql_admin "DROP DATABASE IF EXISTS \"${db}\" WITH (FORCE)"
psql_admin "CREATE DATABASE \"${db}\""
pg_restore --dbname="$db" --no-owner --no-acl --exit-on-error --single-transaction "$file"
echo "[restore] Base restaurada. Falta ejecutar el migrador (rol de ejecución y permisos)."
