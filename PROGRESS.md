# Estado del proyecto

_Última actualización: 2026-12-15_

| Hito | Estado |
|---|---|
| M0 — Análisis y planificación | **Aprobado** por el propietario (2026-12-15) |
| M1 — Cimientos técnicos | **Completado en local**, pendiente de revisión, commit del propietario y primera ejecución del CI en GitHub |
| M2 — Identidad visual y sistema de diseño | Pendiente de aprobación para empezar |

## M1 — Cimientos técnicos (rama `feature/m1-cimientos`)

### Implementado y verificado
- Solución .NET 10 (`backend/MerienelBrief.slnx`): Domain, Application, Infrastructure, Api, Worker + Domain.Tests y Api.IntegrationTests. Versiones de paquetes centralizadas (`Directory.Packages.props`), analizadores con avisos como errores.
- Dominio: `Category` (reglas de nombre, orden, habilitar/deshabilitar, borrado lógico) y `Slug`.
- Persistencia: EF Core 10 + Npgsql + snake_case, esquemas `app` e `identity`, ASP.NET Core Identity (usuario con zona horaria), auditoría `created_at/updated_at` por interceptor con `TimeProvider`, concurrencia `xmin`.
- Migración `InitialCatalogAndIdentity`: 12 categorías y 3 roles (`Reader`, `Editor`, `Admin`) sembrados.
- API: Serilog (JSON compacto en producción), ProblemDetails (incl. 404 y reglas de dominio → 422), Options validadas al arranque (`Database`, `Editorial:TimeZone` IANA), `/health/live` y `/health/ready` (BD), OpenAPI + Swagger UI solo en Development, `CategoriesController` (`GET /api/v1/categories`, ADR-017: controladores), modo `--migrate`.
- Worker: host con Serilog e infraestructura compartida (Quartz llega en M5; no se despliega todavía).
- Frontend Angular 22.3 (zoneless, standalone, signals, Vitest): tokens de diseño claro/oscuro, estilos base, mancheta provisional, portada provisional que lista categorías desde la API, proxy de desarrollo.
- Docker: imagen backend multi-etapa (targets `api`/`worker`, Debian con ICU/tzdata, usuario no root, healthcheck), imagen web (build Node 26 → Caddy 2.11) con cabeceras de seguridad y CSP, Compose del stack (postgres → migrator → api → web) y Compose de desarrollo (PostgreSQL + Mailpit). Logs con rotación.
- CI (`.github/workflows/ci.yml`): build y tests .NET, paquetes vulnerables, formato/tests/build/audit del frontend, build de las 3 imágenes, gitleaks sobre el historial.

### Resultados reales de pruebas (2026-12-15)
- Backend `dotnet test --solution MerienelBrief.slnx` (Debug y Release): **30/30 correctas** (Domain 18, integración 12 con PostgreSQL 17 en Testcontainers), ~34 s.
- Frontend `npm test`: **4/4 correctas** (3 archivos). `ng build` producción sin avisos; 227 kB brutos / 63 kB transferidos.
- Stack Docker desde BD vacía: migrator aplica migraciones y termina; `api` healthy; vía Caddy (`localhost:8080`): `/health/live` 200, `/api/v1/categories` 200 con 12 categorías, `/` 200, fallback SPA 200, cabeceras CSP/nosniff/referrer presentes; consola del navegador sin errores.
- `dotnet list package --vulnerable`: ninguno. `npm audit --omit=dev`: 0 vulnerabilidades.
- gitleaks sobre el árbol de trabajo: solo detecta `deploy/.env` (local, ignorado por git; es lo esperado).

### Pendiente / no verificado
- El workflow de CI no se ha ejecutado en GitHub (requiere el push del propietario).
- `docker-compose.dev.yml` se ha escrito pero solo se ha validado su sintaxis indirectamente; se usará en M3 (Mailpit).

### Riesgos y notas para M3
- **Passkeys de Identity (.NET 10):** el modelo depende de `IdentityOptions.Stores.SchemaVersion`. Al configurar Identity en M3 hay que fijar la versión de esquema explícitamente y comprobar con el test `Model_has_no_changes_missing_from_migrations` que la migración coincide.
- EF Core registra como `Error` la consulta del historial de migraciones en una BD nueva (comportamiento estándar de EF, no es un fallo).
- `GET /api/v1/categories` es anónimo; en M3 se aplicará deny-by-default con lista explícita de endpoints públicos.

## Decisiones abiertas
- ADR-013: detalle de la línea editorial retrospectiva/curiosidades — **discutir antes de M5**.
