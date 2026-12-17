# syntax=docker/dockerfile:1
# PostgreSQL oficial con dos arreglos que la imagen base aún no trae (lo detecta Trivy en CI):
# paquetes de Alpine al día (busybox) y gosu recompilado. El entrypoint oficial usa gosu para pasar de
# root al usuario postgres, y el de la imagen está compilado con Go 1.24.6, con CVE críticas y altas
# ya corregidas en la biblioteca estándar. Cuando la imagen oficial las incorpore, este archivo sobra.
FROM golang:1.27.5-alpine3.24 AS gosu
# gosu 1.20 por commit: sus etiquetas no siguen el formato vX.Y.Z de los módulos de Go.
RUN CGO_ENABLED=0 go install -trimpath -ldflags='-s -w' \
      github.com/tianon/gosu@29b939aa5bd4dc588af765b8248f6e39150d2565

FROM postgres:17.12-alpine3.24
RUN apk upgrade --no-cache
COPY --from=gosu /go/bin/gosu /usr/local/bin/gosu
RUN gosu nobody true
