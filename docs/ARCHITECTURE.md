# Arquitectura

> Estado: **propuesta (fase de análisis)**. Versiones verificadas el 2026-12-15 contra npm, NuGet y los metadatos oficiales de .NET.

## 1. Vista general

Monolito modular con **dos procesos** que comparten código y base de datos:

```
                ┌───────────────────────── Servidor propio ──────────────────────────┐
 Navegador ──▶  │  Caddy (TLS, estáticos, /api → proxy)                              │
                │     ├── /            → Angular (build estático + prerender público) │
                │     └── /api/*       → MerienelBrief.Api  (ASP.NET Core, .NET 10)   │
                │                                                                    │
                │  MerienelBrief.Worker (.NET 10, Quartz.NET, sin HTTP público)       │
                │     └── pipeline editorial, llamadas a IA, ingesta de fuentes       │
                │                                                                    │
                │  PostgreSQL  (datos de la app + JobStore de Quartz, esquema propio) │
                └────────────────────────────────────────────────────────────────────┘
                         Worker ──▶ Anthropic API, feeds/APIs de fuentes, SMTP
```

**Por qué dos procesos y no uno:** las llamadas a IA y la ingesta son lentas, costosas y propensas a fallos; aislarlas en el Worker garantiza que la API (lectura de la edición, temporizador) sigue respondiendo aunque el proveedor de IA o una fuente estén caídos, y permite reiniciar/escalar cada uno por separado. Ambos usan las mismas librerías `Domain`/`Application`/`Infrastructure`: no son microservicios, es un despliegue con dos puntos de entrada. (ADR-002)

**Mismo origen:** Caddy sirve el frontend y hace proxy de `/api`. Sin CORS en producción y cookies `SameSite=Strict` sin fricción. (ADR-006)

## 2. Stack y versiones

| Pieza | Versión objetivo | Notas |
|---|---|---|
| .NET | **10.0 LTS** (runtime 10.0.16 / SDK 10.0.405, soporte hasta 2028-11-14) | Requisito del brief. .NET 11 existe pero es STS. |
| ASP.NET Core / EF Core | 10.0.x | Se fija la rama 10.x de todos los paquetes Microsoft. |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.x | |
| EFCore.NamingConventions | 10.0.x | snake_case en PostgreSQL. |
| Quartz.NET + Quartz.EntityFrameworkCore | 4.10.0 | En la v4, hosting, DI y System.Text.Json vienen en el paquete `Quartz`. JobStore ADO.NET con PostgreSQL. |
| System.ServiceModel.Syndication | 10.0.x | Lectura de RSS/Atom (paquete oficial de .NET). |
| Anthropic (SDK oficial C#) | 13.x | Paquete `Anthropic`, repo `anthropics/anthropic-sdk-csharp`. |
| FluentValidation | 12.x | Validación de entrada (justificado en ADR-008). |
| Serilog.AspNetCore | 10.x | Logging estructurado (JSON a stdout). |
| PostgreSQL | 17.x (imagen oficial) | |
| Angular | **22.3.x** | Último estable. Requiere Node `^22.22.3 \|\| ^24.15.0 \|\| >=26`. |
| Playwright | 1.66.x | E2E. |
| Caddy | 2.x | TLS automático en el servidor propio. |

**Entorno local** (2026-12-15, tras M0): SDK .NET 10.0.405, Node 26.15.0, Docker 26 en marcha. Imágenes: `sdk:10.0.405`/`aspnet:10.0.16` (Debian, con ICU y tzdata), `node:26-alpine`, `caddy:2.11-alpine`, `postgres:17.12-alpine3.24`.

## 3. Estructura del repositorio

```
/backend
  MerienelBrief.sln
  /src
    MerienelBrief.Domain          entidades, value objects, reglas puras (sin dependencias)
    MerienelBrief.Application     casos de uso (servicios explícitos), DTOs, puertos (interfaces)
    MerienelBrief.Infrastructure  EF Core, Identity, proveedores IA, conectores de fuentes, email, Quartz jobs
    MerienelBrief.Api             controladores MVC (ADR-017), auth, rate limiting, OpenAPI, ProblemDetails
    MerienelBrief.Worker          host de Quartz (sin endpoints públicos, solo /health interno)
  /tests
    MerienelBrief.Domain.Tests
    MerienelBrief.Api.IntegrationTests       (Testcontainers PostgreSQL + WebApplicationFactory)
    (Los jobs se prueban en Api.IntegrationTests/Pipeline: comparten la base de datos y la factoría, y dos nodos Quartz se montan dentro del mismo proceso)
/frontend                          Angular 22 (standalone, signals, zoneless: el CLI 22 ya no incluye zone.js)
/e2e                               Playwright
/deploy
  docker-compose.yml, docker-compose.dev.yml, Caddyfile, .env.example, backup/
/docs
```

### Dependencias entre capas

`Api` → `Application` → `Domain`; `Infrastructure` → `Application` + `Domain`; `Api`/`Worker` componen `Infrastructure` en el arranque. `Domain` no referencia EF ni ASP.NET.

### Patrones (y los que no)

- **Sí:** servicios de aplicación explícitos (`ReadingTimeService`, `EditionPublisher`…), `DbContext` usado directamente desde Application vía interfaz `IAppDbContext` (EF ya es unidad de trabajo + repositorio), Options pattern, `ProblemDetails`, `CancellationToken` en toda operación de E/S.
- **No por defecto:** CQRS, MediatR, repositorios genéricos, Unit of Work propio, event sourcing. Se justificará en un ADR si aparece una necesidad concreta. (ADR-003)

## 4. Módulos funcionales

| Módulo | Responsabilidad | Proceso |
|---|---|---|
| Identity | Registro, login, verificación, recuperación, refresh tokens, roles | Api |
| Reading | Sesiones de lectura, latidos, `DailyUsage`, política de archivo, cierre | Api |
| Editions | Lectura de edición vigente, archivo, búsqueda | Api |
| Library | Historial, guardados, preguntas/respuestas del usuario | Api |
| Catalog | Categorías, fuentes (CRUD admin) | Api |
| Editorial | Estados de artículo, revisiones, configuración, umbrales | Api (admin) + Worker |
| Ingestion | Conectores de fuentes (RSS/API), normalización, deduplicación | Worker |
| AI | Abstracción de proveedores, presupuestos, registro de uso | Worker |
| Scheduling | Jobs Quartz, registros de ejecución, disparo manual | Worker (+ Api para encolar) |
| Audit | Registro de acciones administrativas | Ambos |

## 5. Frontend

- Angular 22, componentes standalone, **signals** para estado local y servicios con signals para estado compartido (sesión, temporizador, tema). Sin NgRx: no hay estado global lo bastante complejo (ADR-009).
- Organización por funcionalidad: `core/` (auth, http, interceptors, guards), `shared/ui/` (componentes editoriales), `features/{landing, auth, edition, article, archive, library, profile, closing, admin}`.
- Lazy loading por ruta; `admin` en un bundle aparte protegido por guard de rol (la protección real está en la API).
- Interceptors: token de acceso en memoria → `Authorization`; refresco transparente en 401; cabecera anti-CSRF en el endpoint de refresco.
- **SSR/prerender:** solo prerender de rutas públicas (landing, concepto, privacidad, términos) para indexación y primer pintado rápido. La zona privada es CSR: no se indexa y no se expone contenido privado en HTML prerenderizado. Sin servidor Node en producción. (ADR-007)
- CSS propio con tokens (custom properties). Sin Angular Material/PrimeNG/Bootstrap. No se usa `@merienel/design-system`.
- Accesibilidad: WCAG 2.2 AA como objetivo; `prefers-reduced-motion`, foco visible, contraste verificado en ambos temas.

## 6. Límite diario de diez minutos (diseño detallado)

### 6.1 Objetivos

Servidor como autoridad; sin doble contabilización; robusto ante pestañas, dispositivos, reintentos, desconexiones y manipulación del cliente; barato (sin WebSockets ni Redis).

### 6.2 Modelo

- `DailyUsage (UserId, UsageDate)` — PK compuesta. `UsageDate` = fecha local del usuario según su zona horaria efectiva. Campos: `ConsumedSeconds` (0–600), `LastCreditedAt` (timestamptz, reloj del servidor), `ActiveSessionId`, `ExhaustedAt`. Sin `xmin`: la fila se bloquea con `FOR UPDATE` (ADR-023).
- `ReadingSession` — una por (usuario, pestaña/dispositivo, artículo abierto). Campos: `Id`, `UserId`, `ArticleId`, `EditionId`, `Kind` (`DailyEdition | Archive`), `UsageDate`, `StartedAt`, `LastHeartbeatAt`, `LastSequence`, `CreditedSeconds`, `ClientInstanceId` (aleatorio por pestaña, solo en memoria del cliente).

### 6.3 Protocolo

1. **Abrir** `POST /api/v1/reading-sessions {articleId}` → el servidor valida que el artículo pertenece a la edición vigente (o al archivo, según política), que queda tiempo, y devuelve `{sessionId, heartbeatIntervalSeconds: 15, inactivityThresholdSeconds: 60, status}`. No acredita tiempo, pero ancla el reloj si no hay otra sesión viva (el primer latido ya cobra). Si la sesión activa es de la misma pestaña (cambio de artículo), la nueva hereda el relevo.
2. **Latido** `POST /api/v1/reading-sessions/{id}/heartbeats {sequence, takeOver, reachedEnd}` solo cuando el cliente considera al usuario *activo*:
   - `document.visibilityState === 'visible'` **y** ventana con foco **y** interacción (scroll, puntero, tecla, toque) en los últimos 60 s, o el artículo avanzó en pantalla.
   - Si deja de estar activo, el cliente deja de latir y envía `POST …/pause`. Al cerrar la página (`pagehide`) la pausa sale con `fetch(…, {keepalive: true})` y la cabecera `Authorization`: `sendBeacon` no admite cabeceras y el token solo vive en memoria. Al volver a estar activo, late enseguida.
3. **Crédito en servidor** (una única sentencia transaccional por latido):
   ```
   gap    = now_server − DailyUsage.LastCreditedAt
   credit = gap ≤ MaxGap(25 s) ? min(gap, MaxCredit(20 s)) : 0      -- huecos largos = inactividad, no se cobran
   ConsumedSeconds = min(600, ConsumedSeconds + credit)
   LastCreditedAt += credit   -- la fracción de segundo no cobrada se conserva
   ```
   El crédito se calcula contra la **línea temporal del usuario** (`DailyUsage.LastCreditedAt`), no de la sesión: dos pestañas latiendo a la vez **no** suman el doble, porque cada latido solo cobra el tiempo transcurrido desde el último latido de *cualquier* sesión. El primer latido tras un hueco solo "ancla" el reloj.
4. **Idempotencia:** `sequence` monotónica por sesión; latidos con `sequence ≤ LastSequence` se ignoran y devuelven el estado actual. Reintentos de red no cobran dos veces.
5. **Concurrencia (ADR-023):** cada operación es una transacción que crea la fila con `INSERT … ON CONFLICT DO NOTHING` y la bloquea con `SELECT … FOR UPDATE`; latido y pausa bloquean antes la sesión (orden sesión → uso). Sin reintentos. La prueba crítica 5 lanza 50 latidos en paralelo y verifica `ConsumedSeconds ≤ tiempo real transcurrido`.
6. **Sesión activa única:** el latido más reciente fija `ActiveSessionId`. Las demás sesiones reciben `state: "ActiveElsewhere"` y su UI muestra "Lectura en curso en otra pestaña/dispositivo" con botón "Leer aquí" (un latido con `takeOver: true`). Si la sesión activa deja de latir más de 25 s, el siguiente latido de otra sesión toma el relevo sin pedirlo.
7. **Respuesta de latido:** `ReadingStatus` `{remainingSeconds, consumedSeconds, state: available|active|activeElsewhere|exhausted, usageDate, resetsAt, serverTime}`. El temporizador visual del cliente interpola entre latidos, pero **se corrige siempre** con `remainingSeconds` del servidor.
8. **Agotamiento:** al llegar a 600 s, `ExhaustedAt = now`; latidos y aperturas devuelven `Exhausted`; los endpoints de cuerpo de artículo de la edición devuelven `403` con `ProblemDetails` tipo `daily-limit-reached`. El cliente navega a la pantalla de cierre.
9. **Entrega de contenido:** el cuerpo del artículo de la edición solo se sirve vía `GET /api/v1/editions/current/articles/{id}` si quedan segundos; no está en el HTML ni en caché pública (`Cache-Control: private, no-store`).
10. **Reinicio diario:** `UsageDate` se calcula en servidor con la zona horaria del perfil (`TimeZoneInfo` IANA). Cambiar la zona horaria se limita (efectiva desde el día siguiente y como máximo una vez cada 7 días) para impedir "ganar" días.

### 6.4 Lo que el cliente NO puede hacer

Reiniciar el contador (no hay estado de tiempo en cookies/localStorage que el servidor lea), adelantar relojes (solo se usa el reloj del servidor), multiplicar tiempo con pestañas (línea temporal única), repetir latidos (secuencia).

### 6.5 Riesgo aceptado

Un usuario puede conservar en pantalla el texto ya descargado tras agotar el tiempo (o copiarlo). El límite es un **contrato de bienestar**, no DRM: el cliente oculta el contenido al agotarse y no se sirve contenido nuevo. Documentado en `SECURITY.md`.

## 7. Pipeline editorial

Ver `CONTENT_PIPELINE.md`. Resumen: jobs Quartz en el Worker (ingesta → clustering/dedupe → clasificación → extracción de hechos → redacción → evaluación → selección → publicación → archivo), cada paso idempotente y registrado, sin llamadas a IA desde controladores HTTP.

## 8. Quartz.NET

*Implementado en M5 (ADR-025).*

- `AdoJobStore` con el delegado de PostgreSQL, esquema `quartz` (tablas `qrtz_*` generadas con `Quartz.EntityFrameworkCore` en la migración de EF, idénticas al script oficial) y en clúster: todos los Workers comparten `InstanceName` y cada uno genera su `InstanceId`. Los schedulers validan el esquema al arrancar y no lo crean.
- Jobs (`Infrastructure/Scheduling`): `IngestSourcesJob`, `ClusterStoriesJob`, `CleanupJob`, durables y con `[DisallowConcurrentExecution]`. Cada uno delega en `PipelineRunner` (Application), que reserva la ejecución en `content_generation_runs` (`INSERT … ON CONFLICT DO NOTHING` sobre (`kind`, `idempotency_key`)), ejecuta el paso y la cierra con su estado, contadores y `details`. Así la idempotencia no depende solo de Quartz. Los pasos de M6+ que trabajen sobre una clave lógica (p. ej. la fecha de edición) añadirán restricciones únicas propias.
- Disparo manual: la API registra Quartz con el mismo JobStore pero **no arranca el scheduler**. `IJobScheduler.TriggerAsync` inserta un disparo de una sola ejecución con la clave de idempotencia y lo ejecuta un Worker. Verificado con dos nodos en las pruebas de integración (`QuartzClusterTests`).
- Calendario configurable en `Scheduler:*` (cron con validación al arrancar). Quartz usa siempre `TimeProvider.System`.

## 9. Observabilidad

- Serilog → JSON en stdout (Docker recoge y rota logs con `max-size`/`max-file`).
- Correlation ID por petición y por ejecución de job (`RunId`) en todos los logs.
- Health checks: `/health/live` y `/health/ready` en la API (BD). El Worker no expone HTTP; su salud se ve en `quartz.qrtz_scheduler_state` (check-in de cada nodo) y en `/admin/runs`. Desde M9, el Worker escribe un latido en `/tmp/merienel-worker.alive` cada 30 s si el scheduler está en marcha y la base responde, y lo borra si no. El `HEALTHCHECK` del contenedor exige que tenga menos de 120 s (ADR-033). El estado del proveedor IA se muestra en admin, pero **no** hace fallar `ready` de la API.
- Métricas de negocio en BD (consultables en admin): ejecuciones, coste IA, artículos por estado. OpenTelemetry se deja como evolución (ADR futuro), no en MVP.

## 10. Configuración y secretos

Options pattern con validación al arranque (`ValidateOnStart`). Secretos solo por variables de entorno / `docker secrets` / user-secrets en desarrollo. `.env.example` sin valores reales; `deploy/scripts/init-env.sh` genera los secretos. Ver `SECURITY.md`.

Despliegue en producción: `docker-compose.yml` + `docker-compose.prod.yml` (Caddy con TLS automático, copias verificadas, contenedores endurecidos), descrito en `OPERATIONS.md` y ADR-033.

## 11. Evolución prevista (sin hipotecar el futuro)

- Monetización futura: un módulo `Plans` podría añadirse sin tocar `Reading` (el límite es configurable por política).
- Otros proveedores de IA: nueva implementación de `IAIProvider` (ver `AI_INTEGRATION.md`).
- Escala: la API es stateless (tokens + BD); el Worker escala por clúster Quartz. Redis solo si una métrica lo justifica.
