# API (borrador de contrato)

> Estado: **propuesta**. El contrato definitivo lo generará OpenAPI (`Microsoft.AspNetCore.OpenApi`) desde el código; este documento fija rutas, semántica y políticas.

## Convenciones

- Base: `/api/v1`. Versionado por segmento de URL (sencillo y explícito; ADR-010).
- JSON camelCase. Errores con `application/problem+json` (RFC 9457) y `type` estable, p. ej. `https://merienel-brief/problems/daily-limit-reached`.
- Autenticación: `Authorization: Bearer <access token>` (JWT, 10 min). Refresh por cookie `HttpOnly; Secure; SameSite=Strict; Path=/api/v1/auth`.
- Paginación por cursor (`?cursor=&limit=`) en listados largos (historial, archivo, admin).
- Todas las respuestas con datos de usuario: `Cache-Control: private, no-store`.
- Rate limiting (ASP.NET Core `RateLimiter`): políticas `auth` (estricta, por IP + email), `heartbeat` (por usuario, ~6/min con ráfaga), `default`, `admin`.

## Auth — rol: anónimo salvo indicación

| Método | Ruta | Descripción |
|---|---|---|
| POST | `/auth/register` | Alta; envía email de verificación. Respuesta idéntica si el email existe (no enumeración). |
| POST | `/auth/verify-email` | `{userId, token}` |
| POST | `/auth/resend-verification` | Limitado por rate limit. |
| POST | `/auth/login` | Devuelve access token + set-cookie refresh. Requiere email verificado. Bloqueo tras intentos fallidos. |
| POST | `/auth/refresh` | Rota refresh token (detección de reutilización → revoca la familia). Requiere cabecera `X-CSRF: 1`. |
| POST | `/auth/logout` | Revoca refresh actual. |
| POST | `/auth/forgot-password` | Respuesta siempre 202. |
| POST | `/auth/reset-password` | `{userId, token, newPassword}`; revoca todas las sesiones. |

## Edición y lectura — rol: `Reader`

| Método | Ruta | Descripción |
|---|---|---|
| GET | `/editions/current` | Edición vigente: metadatos y tarjetas (titular, resumen, categoría, tiempo estimado). Sin cuerpos. |
| GET | `/editions/current/articles/{slug}` | Cuerpo completo. `403 daily-limit-reached` si no queda tiempo. |
| GET | `/reading/status` | `{remainingSeconds, consumedSeconds, state, usageDate, resetsAt}` |
| POST | `/reading-sessions` | Abre sesión `{articleId}` → `{sessionId, remainingSeconds, heartbeatIntervalSeconds, serverTime}` |
| POST | `/reading-sessions/{id}/heartbeats` | `{sequence}` → `{remainingSeconds, state}`. Idempotente por `sequence`. |
| POST | `/reading-sessions/{id}/pause` | Best-effort (sendBeacon). |
| GET | `/reading/closing-summary` | Datos de la pantalla de cierre: artículos leídos hoy, datos clave, próxima edición. |
| GET | `/archive/editions` | Ediciones anteriores (paginado). |
| GET | `/archive/editions/{date}` | Tarjetas de una edición pasada. |
| GET | `/archive/articles/{slug}` | Cuerpo de artículo de archivo; sujeto a `ArchiveReadingPolicy`. |
| GET | `/search?q=&category=` | Búsqueda full-text en edición vigente + archivo (solo titulares/resúmenes en resultados). |
| GET | `/categories` | Categorías habilitadas. |

## Biblioteca y perfil — rol: `Reader`

| Método | Ruta |
|---|---|
| GET | `/me` · PATCH `/me` (nombre, zona horaria con restricción) · DELETE `/me` (borrado de cuenta) |
| GET/PUT | `/me/preferences` |
| GET | `/me/history` |
| GET | `/me/saved` · PUT/DELETE `/me/saved/{articleId}` |
| GET | `/articles/{id}/questions` · POST `/articles/{id}/questions/{qid}/answer` |
| GET | `/me/export` (datos personales, RGPD) |

## Administración — roles `Editor` / `Admin`

| Ruta | Rol | Notas |
|---|---|---|
| `/admin/articles` (GET, filtros por estado) · `/admin/articles/{id}` | Editor | Detalle con fuentes, afirmaciones, evaluaciones, historial de revisiones. |
| `POST /admin/articles/{id}/review` `{action, notes, edits?}` | Editor | Aprobar/editar/rechazar/archivar; valida transición; audita. |
| `/admin/editions` · `POST /admin/editions/{date}/prepare` · `POST …/publish` | Editor | Publicar exige mínimos o confirmación explícita de edición reducida. |
| `/admin/categories` CRUD + reordenar | Admin | |
| `/admin/sources` CRUD | Admin | Habilitar requiere licencia verificada. |
| `/admin/runs` · `/admin/runs/{id}` · `/admin/job-executions` | Editor | |
| `POST /admin/jobs/{jobKey}/trigger` | Admin | Encola ejecución manual; idempotente; auditado. |
| `/admin/settings` GET/PUT | Admin | Versionado + auditoría; validación de rangos. |
| `/admin/ai/status` | Editor | Disponibilidad, coste del día/mes vs. presupuesto, errores recientes. |
| `/admin/users` (listar, cambiar rol, bloquear) | Admin | |
| `/admin/audit-logs` | Admin | Solo lectura. |

## Salud

`GET /health/live`, `GET /health/ready` (no expuestos públicamente con detalle; Caddy solo publica `live`).
