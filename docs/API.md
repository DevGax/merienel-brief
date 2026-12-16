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
Implementado en M4 (ADR-023). Todas las respuestas llevan `Cache-Control: private, no-store`. Los endpoints de sesiones de lectura tienen un límite por usuario (`reading`, 60/min por defecto). El estado de lectura (`ReadingStatus`) es `{remainingSeconds, consumedSeconds, state: available|active|activeElsewhere|exhausted, usageDate, resetsAt, serverTime}`.

| Método | Ruta | Descripción |
|---|---|---|
| GET | `/editions/current` | Edición vigente: `{id, editionDate, number, kind, title, editorNote, publishedAt, articles[]}`. Cada tarjeta: titular, subtítulo, resumen, categoría, `slot`, tiempo estimado, `read` y `saved` del usuario. Sin cuerpos. `404 no-edition` si no hay edición publicada. |
| GET | `/editions/current/articles/{slug}` | Cuerpo completo con secciones, contexto, datos clave, fuentes, preguntas (sin la respuesta correcta hasta responder), `saved` y `next`. `403 daily-limit-reached` si no queda tiempo; `404` si no está en la edición. |
| GET | `/reading/status` | `ReadingStatus`. No crea ni cobra nada. |
| POST | `/reading-sessions` | `{articleId, clientInstanceId?}` → `201 {sessionId, heartbeatIntervalSeconds: 15, inactivityThresholdSeconds: 60, status}`. `403 daily-limit-reached` si no queda tiempo; `404 article-not-in-edition`. |
| POST | `/reading-sessions/{id}/heartbeats` | `{sequence (>0), takeOver, reachedEnd}` → `ReadingStatus`. Idempotente por `sequence`. `takeOver` = «Leer aquí». `404` si la sesión es de otro usuario. |
| POST | `/reading-sessions/{id}/pause` | Sin cuerpo → `ReadingStatus`. El cliente la envía con `fetch keepalive` al ocultar o cerrar la página. |
| GET | `/reading/closing-summary` | `{status, articles[], learned[], answers[]}`: artículos con tiempo abonado hoy, hasta 5 datos clave (2 por artículo) y las respuestas del día. |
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
| GET | `/me/history` — artículos leídos, del más reciente al más antiguo (`readSeconds`, `completed`, `inCurrentEdition`) — *M4* |
| GET | `/me/saved` · PUT/DELETE `/me/saved/{articleId}` (idempotentes, 204; 404 si el artículo no está publicado) — *M4* |
| POST | `/articles/{id}/questions/{qid}/answer` `{selectedOption}` → `{selectedOption, isCorrect, correctOption, explanation}`. Exige haber abierto el artículo; solo cuenta la primera respuesta. Las preguntas llegan dentro del cuerpo del artículo (no hay `GET …/questions`) — *M4* |
| GET | `/me/export` (datos personales, RGPD; JSON descargable; desde M4 incluye historial, guardados y respuestas) — *M3* |

## Administración — roles `Editor` / `Admin`

Todas las rutas de administración llevan `Cache-Control: no-store` y un límite por usuario (`RateLimiting:AdminPermitsPerMinute`, 60 por defecto). El primer `Admin` se concede por consola: `dotnet MerienelBrief.Api.dll --grant-role <email> Admin` (auditado con actor `Cli`).

| Ruta | Rol | Notas |
|---|---|---|
| `/admin/articles` (GET, filtros por estado) · `/admin/articles/{id}` | Editor | Detalle con fuentes, afirmaciones, evaluaciones, historial de revisiones. |
| `POST /admin/articles/{id}/review` `{action, notes, edits?}` | Editor | Aprobar/editar/rechazar/archivar; valida transición; audita. |
| `/admin/editions` · `POST /admin/editions/{date}/prepare` · `POST …/publish` | Editor | Publicar exige mínimos o confirmación explícita de edición reducida. |
| `/admin/categories` CRUD + reordenar | Admin | |
| `GET /admin/sources` · `GET /admin/sources/{id}` | Admin | Fuentes con licencia, estado y salud (fallos seguidos, último error, próxima lectura). — *M5* |
| `POST /admin/sources` `{name, connector, endpointUrl, homepageUrl, language, usageMode, reliabilityTier, defaultCategoryId?, fetchIntervalMinutes}` | Admin | → 201 deshabilitada y con licencia `Unverified`. URL https sin credenciales (422 `invalid_endpoint_url`); 422 `source-already-registered` · `invalid-category`. Auditado (`source.create`). — *M5* |
| `POST /admin/sources/{id}/license` `{licenseType, licenseUrl, note}` | Admin | Registra la verificación (quién y cuándo). `Unverified` no se acepta. Auditado con antes/después (`source.license-verified`). — *M5* |
| `POST /admin/sources/{id}/enable` · `…/disable` `{reason}` | Admin | Habilitar sin licencia verificada → 422 `license-not-verified` (y además lo impide un `CHECK` en BD). Auditados. — *M5* |
| `GET /admin/runs?job=&cursor=&limit=` · `GET /admin/runs/{id}` | Editor | Historial de `content_generation_runs`, más reciente primero; `limit` 1–100 (20 por defecto); `job` desconocido → 404 `job-not-found`; cursor inválido → 422 `invalid-cursor`. — *M5* |
| `POST /admin/jobs/{jobKey}/trigger` (cabecera opcional `Idempotency-Key`, 8–64 de `[A-Za-z0-9_-]`) | Admin | `jobKey`: `ingest`, `cluster`, `cleanup`. Encola el disparo en Quartz: lo ejecuta **un** Worker. 202 `{jobKey, requestId, accepted: true}`; la misma clave otra vez → 200 `accepted: false` y no se repite. 404 `job-not-found` · 422 `invalid-idempotency-key` · 503 `scheduler-not-ready` si ningún Worker ha registrado aún el job. Auditado (`job.trigger`). — *M5* |
| `/admin/settings` GET/PUT | Admin | Versionado + auditoría; validación de rangos. |
| `/admin/ai/status` | Editor | Disponibilidad, coste del día/mes vs. presupuesto, errores recientes. |
| `/admin/users` (listar, cambiar rol, bloquear) | Admin | |
| `GET /admin/audit-logs?entityType=&cursor=&limit=` | Admin | Solo lectura, más reciente primero. — *M5* |

## Salud

`GET /health/live`, `GET /health/ready` (no expuestos públicamente con detalle; Caddy solo publica `live`).
