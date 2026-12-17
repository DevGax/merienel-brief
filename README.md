# MERIENEL BRIEF

> Diez minutos al día. Un mundo más por descubrir.

Publicación digital de microaprendizaje: una edición diaria, la misma para todos, con un límite de diez minutos de lectura. Visión y reglas en [docs/PRODUCT.md](docs/PRODUCT.md); estado real en [PROGRESS.md](PROGRESS.md).

## Requisitos

- SDK de .NET **10.0.405** o posterior en la banda 10.0 (`backend/global.json`)
- Node.js **^22.22.3, ^24.15.0 o ≥ 26** (Angular 22)
- Docker con Compose v2 (las pruebas de integración usan Testcontainers)

## Arranque rápido (stack completo en Docker)

```
bash deploy/scripts/init-env.sh        # crea deploy/.env con contraseñas, clave JWT y certificado; añade INGESTION_CONTACT_URL (https)
docker compose --env-file deploy/.env -f deploy/docker-compose.yml -f deploy/docker-compose.mailpit.yml up -d --build
```

Abre http://localhost:8080. El servicio `migrator` aplica las migraciones y termina; después arrancan `api` y `web` (Caddy). Con `docker-compose.mailpit.yml`, los correos (verificación, contraseña) se ven en http://localhost:8025 y no salen a Internet; en producción se omite y se configuran `SMTP_*` reales.

**Manual de ejecución y pruebas** (demo completa sin coste de IA, pruebas automáticas y lista de pruebas manuales): [docs/MANUAL.md](docs/MANUAL.md).

**Producción** (servidor propio con dominio, TLS automático y copias diarias): [docs/OPERATIONS.md](docs/OPERATIONS.md).

## Desarrollo local

```
docker compose --env-file deploy/.env -f deploy/docker-compose.dev.yml up -d     # PostgreSQL + Mailpit

cd backend
dotnet tool restore
dotnet user-secrets --project src/MerienelBrief.Api set "Database:ConnectionString" "Host=localhost;Port=5432;Database=merienel;Username=merienel;Password=<la de deploy/.env>"
dotnet run --project src/MerienelBrief.Api -- --migrate    # aplica migraciones y sale
dotnet run --project src/MerienelBrief.Api                 # http://localhost:5080 · Swagger en /swagger
# En Development el correo va a Mailpit (localhost:1025) y, sin Auth:Jwt:SigningKey, se usa una clave efímera.

cd frontend
npm ci
npm start                                                  # http://localhost:4200 (proxy de /api a :5080)
```

## Pruebas

```
cd backend  && dotnet test --solution MerienelBrief.slnx
cd frontend && npm test
cd frontend && npm run check:contrast
cd frontend && npx ng build && npm run e2e   # la primera vez: npx playwright install chromium
cd frontend && npm run e2e:fullstack         # contra el stack Docker con Mailpit (ver arriba)
```

Los recursos de marca (logotipo, monograma, favicons) se generan con `tools/brand/build_brand.py`; ver su cabecera.

## Estructura

```
backend/   .NET 10: Domain · Application · Infrastructure · Api · Worker (+ tests)
frontend/  Angular 22 (standalone, signals) + Caddyfile
deploy/    Docker Compose (stack y servicios de desarrollo), .env.example
tools/     Utilidades de desarrollo (generación de recursos de marca)
docs/      Producto, arquitectura, datos, API, UX/UI, marca, pipeline, IA, seguridad, testing, roadmap, ADR
```

## Contribución

Las reglas permanentes del proyecto están en [CLAUDE.md](CLAUDE.md). Los secretos nunca se suben al repositorio (`deploy/.env` está en `.gitignore`).
