# syntax=docker/dockerfile:1
FROM node:26-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npx ng build --configuration production

# Caddy sirve los estáticos y hace de proxy inverso de /api (mismo origen, ADR-006).
FROM caddy:2.11-alpine AS web
COPY --from=build /app/dist/frontend/browser /srv
COPY Caddyfile /etc/caddy/Caddyfile
