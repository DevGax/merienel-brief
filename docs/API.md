# API (borrador de contrato)

> Estado: **propuesta**. El contrato definitivo lo generará OpenAPI (`Microsoft.AspNetCore.OpenApi`) desde el código; este documento fija rutas, semántica y políticas.

## Convenciones

- Base: `/api/v1`. Versionado por segmento de URL (sencillo y explícito; ADR-010).
- JSON camelCase. Errores con `application/problem+json` (RFC 9457) y `type` estable, p. ej. `https://merienel-brief/problems/daily-limit-reached`.
- Autenticación: `Authorization: Bearer <access token>` (JWT, 10 min). Refresh por cookie `HttpOnly; Secure; SameSite=Strict; Path=/api/v1/auth`.
- Paginación por cursor (`?cursor=&limit=`) en listados largos (historial, archivo, admin).
- Todas las respuestas con datos de usuario: `Cache-Control: private, no-store`.
- Rate limiting (ASP.NET Core `RateLimiter`): `auth-strict` (10/min por IP) y `auth-session` (60/min por IP) implementadas en M3; `heartbeat` (por usuario, ~6/min con ráfaga), `default` y `admin` llegarán en sus hitos. Excedido: 429 con `Retry-After`.
- Errores de validación: 400 `application/problem+json` con `type` `…/problems/validation` y `errors` por campo (nombres en camelCase).
- Deny-by-default: todo endpoint exige `Authorization: Bearer` salvo los marcados como públicos (lista en `EndpointAuthorizationTests`). Rutas inexistentes: 404 ProblemDetails.

## Auth — rol: anónimo salvo indicación

| Método | Ruta | Descripción |
|---|---|---|
| POST | `/auth/register` | `{email, password, displayName?, timeZone}` → 202. Envía email de verificación. Respuesta idéntica si el email existe (no enumeración). 400 con errores por campo si la contraseña no cumple la política; 422 `invalid-time-zone`. |
| POST | `/auth/verify-email` | `{userId, token}` → 204 · 400 `invalid-or-expired-link`. |
| POST | `/auth/resend-verification` | `{email}` → 202 siempre. |
| POST | `/auth/login` | `{email, password}` → 200 `{accessToken, accessTokenExpiresAt, user}` + `Set-Cookie: mb_refresh`. 401 `invalid-credentials` (también si está bloqueada) · 403 `email-not-verified`. |
| POST | `/auth/refresh` | Requiere `X-CSRF: 1` (400 `csrf-header-missing`). Rota el refresh → 200 como login · 204 sin cookie · 401 `session-expired` (reutilización fuera del margen ⇒ revoca la familia y borra la cookie). |
| POST | `/auth/logout` | Requiere `X-CSRF: 1`. Revoca la sesión actual y borra la cookie → 204. |
| POST | `/auth/forgot-password` | `{email}` → 202 siempre. |
| POST | `/auth/reset-password` | `{userId, token, newPassword}` → 204; confirma el email, quita el bloqueo y revoca todas las sesiones. 400 si el enlace no vale o la contraseña no cumple la política. |
| POST | `/auth/change-password` | **Autenticado** + `X-CSRF: 1`. `{currentPassword, newPassword}` → 204; revoca las demás sesiones (no la actual). |

Enlaces de los correos: `{Auth:PublicBaseUrl}/verificar-email?u=<userId>&t=<token>` y `/restablecer-contrasena?u=&t=` (token Base64url, válido 24 h).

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
| GET | `/me` · PATCH `/me` `{displayName?, timeZone?}` (zona horaria: entra en vigor a la medianoche siguiente de la zona actual, máx. 1 cambio cada 7 días → 422 `time-zone-change-too-soon`; pedir la zona actual cancela un cambio pendiente) · DELETE `/me` `{password}` (borrado de cuenta; 400 `wrong-password`) — *implementados en M3* |
| GET/PUT | `/me/preferences` `{theme: system/light/dark, fontScalePercent 90–150, reducedMotion, preferredCategoryIds}` — *M3* |
| GET | `/me/history` |
| GET | `/me/saved` · PUT/DELETE `/me/saved/{articleId}` |
| GET | `/articles/{id}/questions` · POST `/articles/{id}/questions/{qid}/answer` |
| GET | `/me/export` (datos personales, RGPD; JSON descargable) — *M3* |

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
