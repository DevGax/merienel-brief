#!/usr/bin/env bash
# Restaura la base de datos desde una copia (docs/OPERATIONS.md §5.3). DESTRUCTIVO: sustituye todos los
# datos actuales por los de la copia. Pide confirmación salvo con --yes.
#
#   deploy/scripts/restore.sh [--yes] merienel-AAAAMMDDTHHMMSSZ.dump
#
# Pasos: comprueba la copia → para web, API y Worker → restaura (servicio backup) → arranca de nuevo; el
# migrador se ejecuta antes que la API y vuelve a crear el rol de ejecución y sus permisos (ADR-031).
# Variables: ENV_FILE (deploy/.env) y COMPOSE_FILES (base + producción).
set -euo pipefail
# En Git Bash (Windows), que no convierta /backup/… ni /backups/… en rutas de Windows (en Linux no influye).
export MSYS_NO_PATHCONV=1

cd "$(dirname "$0")/../.."
ENV_FILE="${ENV_FILE:-deploy/.env}"
COMPOSE_FILES="${COMPOSE_FILES:--f deploy/docker-compose.yml -f deploy/docker-compose.prod.yml}"
# shellcheck disable=SC2086
compose() { docker compose --env-file "$ENV_FILE" $COMPOSE_FILES "$@"; }

yes=false
if [[ "${1:-}" == "--yes" ]]; then
  yes=true
  shift
fi
dump="$(basename "${1:?Uso: restore.sh [--yes] <fichero .dump de la carpeta de copias>}")"

if ! compose exec -T backup test -f "/backups/${dump}"; then
  echo "No existe /backups/${dump} en el servicio backup. Copias disponibles:" >&2
  compose exec -T backup sh -c 'ls -1t /backups/*.dump 2>/dev/null | head -20' >&2 || true
  exit 1
fi

if [[ "$yes" != true ]]; then
  echo "Se van a SUSTITUIR todos los datos actuales por los de ${dump}."
  echo "Antes, haz una copia del estado actual: compose exec backup sh /backup/backup.sh"
  read -r -p "Escribe RESTAURAR para continuar: " answer
  [[ "$answer" == "RESTAURAR" ]] || { echo "Cancelado."; exit 1; }
fi

echo "== Parando web, API y Worker"
compose stop web api worker
echo "== Restaurando"
compose exec -T backup sh /backup/restore-db.sh "/backups/${dump}"
echo "== Arrancando (el migrador va primero)"
compose up -d --wait
echo "== Restauración terminada desde ${dump}"
