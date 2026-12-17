#!/bin/sh
# Prueba de restauración sin tocar la base en uso (docs/OPERATIONS.md §5): restaura una copia en una base
# temporal, comprueba que tiene el esquema y los datos esenciales y la borra.
#   docker compose … exec backup sh /backup/verify-restore.sh /backups/merienel-AAAAMMDDTHHMMSSZ.dump
set -eu

file="${1:?Uso: verify-restore.sh <fichero .dump>}"
check_db="${PGDATABASE}_restore_check"

if [ -f "${file}.sha256" ]; then
  (cd "$(dirname "$file")" && sha256sum -c "$(basename "$file").sha256" > /dev/null)
fi

psql_admin() { psql --dbname=postgres -v ON_ERROR_STOP=1 -qtAc "$1"; }
psql_check() { psql --dbname="$check_db" -v ON_ERROR_STOP=1 -qtAc "$1"; }

cleanup() { psql_admin "DROP DATABASE IF EXISTS \"${check_db}\" WITH (FORCE)" > /dev/null 2>&1 || true; }
trap cleanup EXIT

echo "[verify] Restaurando $(basename "$file") en ${check_db}"
cleanup
psql_admin "CREATE DATABASE \"${check_db}\""
pg_restore --dbname="$check_db" --no-owner --no-acl --exit-on-error --single-transaction "$file"

migrations="$(psql_check 'SELECT count(*) FROM app.__ef_migrations_history')"
last_migration="$(psql_check 'SELECT max(migration_id) FROM app.__ef_migrations_history')"
categories="$(psql_check 'SELECT count(*) FROM app.categories')"
users="$(psql_check 'SELECT count(*) FROM identity.users')"
editions="$(psql_check 'SELECT count(*) FROM app.daily_editions')"
articles="$(psql_check 'SELECT count(*) FROM app.articles')"
audit="$(psql_check 'SELECT count(*) FROM app.audit_logs')"
quartz="$(psql_check 'SELECT count(*) FROM quartz.qrtz_job_details')"

echo "[verify] Migraciones: ${migrations} (última ${last_migration}) · categorías: ${categories} · usuarios: ${users} · ediciones: ${editions} · artículos: ${articles} · auditoría: ${audit} · jobs de Quartz: ${quartz}"

if [ "$migrations" -lt 1 ] || [ "$categories" -lt 1 ]; then
  echo "[verify] ERROR: la copia no tiene el esquema o las categorías" >&2
  exit 1
fi

# Si la copia es de esta misma base, debe estar en su misma migración.
live_last="$(psql -qtAc 'SELECT max(migration_id) FROM app.__ef_migrations_history' 2>/dev/null || true)"
if [ -n "$live_last" ] && [ "${VERIFY_SAME_SCHEMA:-true}" = "true" ] && [ "$live_last" != "$last_migration" ]; then
  echo "[verify] AVISO: la copia está en ${last_migration} y la base en uso en ${live_last}" >&2
fi

echo "[verify] Restauración comprobada"
