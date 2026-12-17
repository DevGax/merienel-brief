# syntax=docker/dockerfile:1
FROM node:26-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npx ng build --configuration production

# Caddy compilado desde su código con un Go y unas dependencias sin vulnerabilidades conocidas: el binario
# de la imagen oficial (v2.11.9) trae Go 1.27.3, golang.org/x/net 0.60.0 y klauspost/compress 1.20.1, con
# CVE altas ya corregidas (lo detecta Trivy en CI). Cuando la imagen oficial las incorpore, esta etapa sobra.
FROM golang:1.27.5-alpine3.24 AS caddy
ARG CADDY_VERSION=v2.11.9
WORKDIR /src
RUN printf '%s\n' \
      'package main' \
      'import (' \
      '	caddycmd "github.com/caddyserver/caddy/v2/cmd"' \
      '	_ "github.com/caddyserver/caddy/v2/modules/standard"' \
      ')' \
      'func main() { caddycmd.Main() }' > main.go \
 && go mod init merienel.local/caddy \
 && go get github.com/caddyserver/caddy/v2@${CADDY_VERSION} \
           golang.org/x/net@v0.65.0 \
           github.com/klauspost/compress@v1.20.5 \
 && go mod tidy \
 && CGO_ENABLED=0 go build -trimpath -ldflags='-s -w' -o /out/caddy .

# Caddy sirve los estáticos y hace de proxy inverso de /api (mismo origen, ADR-006).
FROM caddy:2.11-alpine AS web
# Paquetes de Alpine al día (busybox, openssl) sobre la imagen base.
RUN apk upgrade --no-cache
COPY --from=caddy /out/caddy /usr/bin/caddy
# Igual que la imagen oficial: puede abrir 80/443 sin más capacidades que NET_BIND_SERVICE.
RUN setcap cap_net_bind_service=+ep /usr/bin/caddy && caddy version
COPY --from=build /app/dist/frontend/browser /srv
COPY Caddyfile /etc/caddy/Caddyfile
