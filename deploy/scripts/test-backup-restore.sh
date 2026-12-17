#!/usr/bin/env bash
# Prueba de recuperación ante desastre (CI y local, M9). SOLO para un stack de pruebas: BORRA su base.
#   1. Lee la edición vigente con el Admin de la E2E.
#   2. Copia de seguridad (con su verificación).
#   3. Destruye el stack con sus volúmenes (la carpeta de copias, en el anfitrión, sobrevive).
#   4. Levanta un stack nuevo: la base vuelve a empezar y la edición vigente ya no es la misma.
#   5. Restaura la copia con deploy/scripts/restore.sh y comprueba que vuelve la edición original.
# Requiere el stack de la E2E (mailpit.yml + e2e.yml) ya levantado y con el flujo 13 ejecutado.
# Variables: ENV_FILE, COMPOSE_FILES, FULLSTACK_URL, E2E_ADMIN_EMAIL, E2E_ADMIN_PASSWORD.
set -euo pipefail
# En Git Bash (Windows), que no convierta /backup/… ni /backups/… en rutas de Windows (en Linux no influye).
export MSYS_NO_PATHCONV=1

cd "$(dirname "$0")/../.."
ENV_FILE="${ENV_FILE:-deploy/.env}"
COMPOSE_FILES="${COMPOSE_FILES:--f deploy/docker-compose.yml -f deploy/docker-compose.mailpit.yml -f deploy/docker-compose.e2e.yml}"
BASE_URL="${FULLSTACK_URL:-http://localhost:8080}"
: "${E2E_ADMIN_EMAIL:?Falta E2E_ADMIN_EMAIL}" "${E2E_ADMIN_PASSWORD:?Falta E2E_ADMIN_PASSWORD}"

if [[ "$COMPOSE_FILES" == *prod* || "$COMPOSE_FILES" != *e2e* ]]; then
  echo "Esta prueba borra la base: solo se ejecuta sobre el stack de la E2E, nunca con docker-compose.prod.yml." >&2
  exit 2
fi

export ENV_FILE COMPOSE_FILES
# shellcheck disable=SC2086
compose() { docker compose --env-file "$ENV_FILE" $COMPOSE_FILES "$@"; }

login() {
  curl -fsS -X POST "${BASE_URL}/api/v1/auth/login" -H 'Content-Type: application/json' \
    --data "{\"email\":\"${E2E_ADMIN_EMAIL}\",\"password\":\"${E2E_ADMIN_PASSWORD}\"}" \
    | grep -o '"accessToken":"[^"]*"' | cut -d'"' -f4
}
current_edition() {
  curl -fsS "${BASE_URL}/api/v1/editions/current" -H "Authorization: Bearer $(login)" \
    | grep -o '"id":"[^"]*"' | head -1 | cut -d'"' -f4
}

before="$(current_edition)"
[[ -n "$before" ]] || { echo "No hay edición vigente antes de la copia" >&2; exit 1; }
echo "== Edición vigente antes de la copia: ${before}"

echo "== Copia de seguridad"
compose exec -T backup sh /backup/backup.sh
dump="$(compose exec -T backup sh -c 'ls -1t /backups/merienel-*.dump | head -1' | tr -d '\r')"
dump="$(basename "$dump")"
echo "== Copia: ${dump}"

echo "== Destruyendo el stack y sus volúmenes"
compose down -v
echo "== Stack nuevo con la base vacía"
compose up -d --wait
fresh="$(current_edition || true)"
echo "== Edición vigente en el stack nuevo: ${fresh:-ninguna}"
[[ "$fresh" != "$before" ]] || { echo "El stack nuevo no empezó de cero: la prueba no demostraría nada" >&2; exit 1; }

echo "== Restaurando ${dump}"
bash deploy/scripts/restore.sh --yes "$dump"

after="$(current_edition)"
echo "== Edición vigente tras restaurar: ${after}"
if [[ "$after" != "$before" ]]; then
  echo "ERROR: tras restaurar, la edición vigente es ${after} y debía ser ${before}" >&2
  exit 1
fi
echo "== Recuperación comprobada: los datos de la copia han vuelto"
