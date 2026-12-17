#!/usr/bin/env bash
# Prepara deploy/.env con secretos aleatorios (docs/OPERATIONS.md §3). Crea el fichero desde .env.example
# si no existe y solo rellena los secretos VACÍOS: nunca sobrescribe un valor ya puesto. Permisos 600.
#   deploy/scripts/init-env.sh [ruta del .env]        (por defecto deploy/.env)
# Requiere openssl. Los secretos no se imprimen.
set -euo pipefail
# En Git Bash (Windows), que no convierta el sujeto /CN=… en una ruta de Windows (en Linux no influye).
export MSYS2_ARG_CONV_EXCL="/CN="

cd "$(dirname "$0")/../.."
env_file="${1:-deploy/.env}"
umask 077
if [[ ! -f "$env_file" ]]; then
  cp deploy/.env.example "$env_file"
  echo "Creado ${env_file} desde deploy/.env.example"
fi
chmod 600 "$env_file"

# Sustituye o añade KEY=VALUE sin sed (los valores Base64 llevan / y +).
put() {
  local key="$1" value="$2" tmp
  tmp="$(mktemp "${env_file}.XXXXXX")"
  awk -v k="$key" -v v="$value" 'BEGIN { done = 0 } index($0, k "=") == 1 { print k "=" v; done = 1; next } { print } END { if (!done) print k "=" v }' "$env_file" > "$tmp"
  mv "$tmp" "$env_file"
}
is_empty() { ! grep -qE "^$1=.+" "$env_file"; }

fill() {
  local key="$1" value="$2"
  if is_empty "$key"; then
    put "$key" "$value"
    echo "· ${key}: generado"
  else
    echo "· ${key}: ya tenía valor, no se toca"
  fi
}

fill POSTGRES_PASSWORD "$(openssl rand -hex 24)"
fill POSTGRES_APP_PASSWORD "$(openssl rand -hex 24)"
fill JWT_SIGNING_KEY "$(openssl rand -base64 48 | tr -d '\n')"

# Certificado RSA que cifra las claves de Data Protection en la base (ADR-032). Autofirmado: no se presenta
# a nadie, solo cifra. Va en el .env como PFX en Base64 con su contraseña; los ficheros temporales se borran.
if is_empty DATA_PROTECTION_CERT_BASE64; then
  work="$(mktemp -d)"
  trap 'rm -f "${work}/key.pem" "${work}/cert.pem" "${work}/dp.pfx" "${work}/openssl.log"; rmdir "${work}" 2>/dev/null || true' EXIT
  password="$(openssl rand -hex 24)"
  openssl req -x509 -newkey rsa:3072 -sha256 -days 3650 -nodes -subj "/CN=merienel-data-protection" \
    -keyout "${work}/key.pem" -out "${work}/cert.pem" 2> "${work}/openssl.log" \
    || { cat "${work}/openssl.log" >&2; echo "No se pudo generar el certificado de Data Protection" >&2; exit 1; }
  openssl pkcs12 -export -inkey "${work}/key.pem" -in "${work}/cert.pem" -out "${work}/dp.pfx" \
    -certpbe AES-256-CBC -keypbe AES-256-CBC -macalg sha256 -passout "pass:${password}"
  put DATA_PROTECTION_CERT_BASE64 "$(base64 < "${work}/dp.pfx" | tr -d '\n')"
  put DATA_PROTECTION_CERT_PASSWORD "$password"
  echo "· DATA_PROTECTION_CERT_BASE64: generado (válido 10 años; rotación en docs/OPERATIONS.md)"
else
  echo "· DATA_PROTECTION_CERT_BASE64: ya tenía valor, no se toca"
fi

echo "Listo. Revisa a mano el resto de ${env_file} (dominio, correo, SMTP, IA) y guarda una copia de los secretos fuera del servidor."
