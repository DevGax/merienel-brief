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
| POST | `/auth/login` | `{email, password}` → 200 `{accessToken, accessTokenExpiresAt, user, mfa}` + `Set-Cookie: mb_refresh`. Con verificación en dos pasos activa → 200 `{mfaRequired: true, challenge, expiresAt}` sin cookie (el reto vale 5 min). 401 `invalid-credentials` (también si está bloqueada) · 403 `email-not-verified`. `user` incluye `mfaEnabled`; `mfa` dice si la sesión superó el segundo factor. — *M10* |
| POST | `/auth/login/mfa` | `{challenge, code}`: código de 6 dígitos de la app o código de recuperación (`XXXXX-XXXXX`, se consume) → 200 como login con `mfa: true`. 401 `invalid-mfa-code` (también con un reto caducado o manipulado, un código ya usado o la cuenta bloqueada; los fallos cuentan para el bloqueo por intentos). — *M10* |
| POST | `/auth/refresh` | Requiere `X-CSRF: 1` (400 `csrf-header-missing`). Rota el refresh → 200 como login · 204 sin cookie · 401 `session-expired` (reutilización fuera del margen ⇒ revoca la familia y borra la cookie). |
| POST | `/auth/logout` | Requiere `X-CSRF: 1`. Revoca la sesión actual y borra la cookie → 204. |
| POST | `/auth/forgot-password` | `{email}` → 202 siempre. |
| POST | `/auth/reset-password` | `{userId, token, newPassword}` → 204; confirma el email, quita el bloqueo y revoca todas las sesiones. 400 si el enlace no vale o la contraseña no cumple la política. |
| POST | `/auth/change-password` | **Autenticado** + `X-CSRF: 1`. `{currentPassword, newPassword}` → 204; revoca las demás sesiones (no la actual). |
| GET | `/auth/mfa` | **Autenticado.** `{enabled, required, recoveryCodesLeft}`; `required` si el rol es `Editor` o `Admin`. — *M10* |
| POST | `/auth/mfa/setup` | **Autenticado** + `X-CSRF: 1`. Genera un secreto nuevo sin activarlo → 200 `{sharedKey, authenticatorUri}` (`otpauth://totp/…`). 409 `mfa-already-enabled`. — *M10* |
| POST | `/auth/mfa/enable` | **Autenticado** + `X-CSRF: 1`. `{code}` → 200 `{recoveryCodes}` (10, solo se muestran ahora) y marca como verificada la sesión de la cookie: el siguiente `/auth/refresh` da un token con `amr=mfa`. 400 `invalid-mfa-code` · 409 `mfa-already-enabled`. Auditado (`account.mfa-enabled`). — *M10* |
| POST | `/auth/mfa/disable` | **Autenticado** + `X-CSRF: 1`. `{password, code}` → 204; ninguna sesión sigue contando como verificada. 400 `wrong-password` · `invalid-mfa-code` · 409 `mfa-not-enabled`. Auditado (`account.mfa-disabled`). — *M10* |
| POST | `/auth/mfa/recovery-codes` | **Autenticado** + `X-CSRF: 1`. `{code}` (de la app) → 200 `{recoveryCodes}`; los anteriores dejan de valer. Auditado (`account.mfa-recovery-codes`). — *M10* |

Enlaces de los correos: `{Auth:PublicBaseUrl}/verificar-email?u=<userId>&t=<token>` y `/restablecer-contrasena?u=&t=` (token Base64url, válido 24 h).

## Edición y lectura — rol: `Reader`

| Método | Ruta | Descripción |
|---|---|---|
Implementado en M4 (ADR-023). Todas las respuestas llevan `Cache-Control: private, no-store`. Los endpoints de sesiones de lectura tienen un límite por usuario (`reading`, 60/min por defecto). El estado de lectura (`ReadingStatus`) es `{remainingSeconds, consumedSeconds, state: available|active|activeElsewhere|exhausted, usageDate, resetsAt, serverTime}`.

| Método | Ruta | Descripción |
|---|---|---|
| GET | `/editions/current` | Edición vigente: `{id, editionDate, number, kind, title, editorNote, publishedAt, articles[]}`. Cada tarjeta: titular, subtítulo, resumen, categoría, `slot`, tiempo estimado, `read` y `saved` del usuario. Sin cuerpos. `404 no-edition` si no hay edición publicada. |
| GET | `/editions/current/articles/{slug}` | Cuerpo completo con secciones, contexto, datos clave, fuentes, preguntas (sin la respuesta correcta hasta responder), `saved`, `next`, `editionDate` y `metered` (aquí siempre `true`). `403 daily-limit-reached` si no queda tiempo; `404` si no está en la edición. |
| GET | `/reading/status` | `ReadingStatus`. No crea ni cobra nada. |
| POST | `/reading-sessions` | `{articleId, clientInstanceId?}` → `201 {sessionId, heartbeatIntervalSeconds: 15, inactivityThresholdSeconds: 60, status}`. Un artículo de la edición vigente abre una sesión `DailyEdition`; uno del archivo, con la política `sharedDailyBudget`, abre una `Archive` que descuenta del mismo presupuesto (M8). `403 daily-limit-reached` si no queda tiempo; `404 article-not-in-edition` si no está en la edición vigente ni, con esa política, en el archivo. |
| POST | `/reading-sessions/{id}/heartbeats` | `{sequence (>0), takeOver, reachedEnd}` → `ReadingStatus`. Idempotente por `sequence`. `takeOver` = «Leer aquí». `404` si la sesión es de otro usuario. |
| POST | `/reading-sessions/{id}/pause` | Sin cuerpo → `ReadingStatus`. El cliente la envía con `fetch keepalive` al ocultar o cerrar la página. |
| GET | `/reading/closing-summary` | `{status, articles[], learned[], answers[]}`: artículos con tiempo abonado hoy, hasta 5 datos clave (2 por artículo) y las respuestas del día. |
| GET | `/archive/editions?cursor=&limit=` | Ediciones que ya no son la vigente, de la más reciente a la más antigua: `{items[{id, editionDate, number, kind, title, pieces, leadHeadline, leadCategory}], nextCursor, readingPolicy}`. `cursor` es la última fecha recibida (`YYYY-MM-DD`; inválido → 422 `invalid-cursor`); `limit` 1–50 (20 por defecto). — *M8* |
| GET | `/archive/editions/{date}` | Edición archivada con sus tarjetas (mismo formato que `/editions/current`) y `readingPolicy`. `404 edition-not-in-archive` si la fecha no es de una edición archivada (también la de hoy). — *M8* |
| GET | `/archive/articles/{slug}` | Cuerpo de un artículo de una edición archivada, como el de la edición vigente. Con `sharedDailyBudget`: `metered: true` y `403 daily-limit-reached` sin tiempo; con `unlimited`: `metered: false`, sin sesión. `404 article-not-in-archive`. — *M8* |
| GET | `/search?q=&category=&limit=` | Texto completo en español (raíces y sin tildes) sobre piezas publicadas, vigentes o archivadas: `{query, results[{articleId, slug, headline, summary, category, readingTimeSeconds, editionDate, inCurrentEdition}]}`, por relevancia (titular > resumen > cuerpo). Nunca devuelve cuerpos. `q` 2–200 caracteres (422 `invalid-query`); `category` es un slug (desconocido → sin resultados); `limit` 1–50 (20). Límite por usuario `search` (30/min por defecto, `RateLimiting:SearchPermitsPerMinute`). — *M8* |
| GET | `/categories` | Categorías habilitadas. |

## Biblioteca y perfil — rol: `Reader`

| Método | Ruta |
|---|---|
| GET | `/me` · PATCH `/me` `{displayName?, timeZone?}` (zona horaria: entra en vigor a la medianoche siguiente de la zona actual, máx. 1 cambio cada 7 días → 422 `time-zone-change-too-soon`; pedir la zona actual cancela un cambio pendiente) · DELETE `/me` `{password}` (borrado de cuenta; 400 `wrong-password`) — *implementados en M3* |
| GET/PUT | `/me/preferences` `{theme: system/light/dark, fontScalePercent 90–150, reducedMotion, preferredCategoryIds}` — *M3* |
| GET | `/me/history` — artículos leídos, del más reciente al más antiguo (`readSeconds`, `completed`, `inCurrentEdition`, `editionDate` de su edición publicada o `null`; desde M8) — *M4* |
| GET | `/me/saved` · PUT/DELETE `/me/saved/{articleId}` (idempotentes, 204; 404 si el artículo no está publicado). Mismos campos que el historial, con `editionDate` desde M8 — *M4* |
| POST | `/articles/{id}/questions/{qid}/answer` `{selectedOption}` → `{selectedOption, isCorrect, correctOption, explanation}`. Exige haber abierto el artículo (con el archivo `unlimited`, basta con que esté en una edición archivada; M8); solo cuenta la primera respuesta. Las preguntas llegan dentro del cuerpo del artículo (no hay `GET …/questions`) — *M4* |
| GET | `/me/export` (datos personales, RGPD; JSON descargable; desde M4 incluye historial, guardados y respuestas) — *M3* |

## Administración — roles `Editor` / `Admin`

Desde M10, todas exigen además una sesión con verificación en dos pasos (claim `amr=mfa`): sin ella, 403 `mfa-required` (ADR-035). Todas las rutas de administración llevan `Cache-Control: no-store` y un límite por usuario (`RateLimiting:AdminPermitsPerMinute`, 60 por defecto). El primer `Admin` se concede por consola: `dotnet MerienelBrief.Api.dll --grant-role <email> Admin` (auditado con actor `Cli`).

| Ruta | Rol | Notas |
|---|---|---|
| `GET /admin/articles?status=&cursor=&limit=` · `GET /admin/articles/{id}` | Editor | Cola por estado, más reciente primero (`limit` 1–100). El detalle trae fuentes con su extracto, afirmaciones con evidencia, evaluaciones, historial de revisiones, `blockers` (lo que impide aprobar), `allowedDecisions` y `canEdit`. — *M7* |
| `POST /admin/articles/{id}/review` `{decision, notes}` | Editor | `decision`: `approve` · `reject` · `returnToReview` · `archive`, siempre por `ArticleWorkflow`. 422 `notes-required` (rechazar y archivar exigen nota) · `invalid-transition` · `article-in-edition` (no se retira un artículo de una edición `Draft`/`Ready`) · las puertas del flujo (`unbacked-key-claims`…). Auditado (`article.approve`, `article.reject`…). — *M7* |
| `PUT /admin/articles/{id}` `{headline, subheadline, summary, bodyMarkdown, context, keyFacts}` | Editor | Solo `PendingReview`/`Approved` (422 `article_locked`); recalcula el tiempo de lectura; auditado con antes/después (`article.edit`). — *M7* |
| `POST /admin/articles/{id}/claims/{claimId}/verify` `{sourceItemId, quote?, note}` | Editor | Verificación humana de una afirmación en `PendingReview`: la cita, si se da, debe estar en el extracto de una fuente del artículo que permita citas. 422 `claim-not-found` · `source-not-in-article` · `quote-not-allowed` · `quote-not-found`. Auditado (`article.claim-verified`). — *M7* |
| `GET /admin/editions?cursor=&limit=` · `GET /admin/editions/{date}` | Editor | Lista por fecha descendente. El detalle de un día incluye piezas, motivos de selección (`rationale`), candidatos aprobados disponibles, reglas de composición vigentes y `canPrepare`/`canPublish`. — *M7* |
| `POST /admin/editions/{date}/prepare` | Editor | Recompone la edición de ese día (no pasada, no publicada) con el compositor automático. 422 `edition-in-past`. Auditado (`edition.prepare`). — *M7* |
| `PUT /admin/editions/{date}/articles` `{pieces: [{articleId, slot}]}` | Editor | Composición manual: un único `lead` y en primera posición, entre el mínimo reducido y 10 piezas (422 `invalid-composition`), artículos aprobados que no estén en otra edición (`article-in-other-edition`). Auditado (`edition.compose`). — *M7* |
| `POST /admin/editions/{date}/publish` `{confirmReduced}` | Editor | Solo la edición de hoy (`edition-not-today`), en `Ready` (`edition-not-ready`); una reducida exige `confirmReduced: true` (`reduced-confirmation-required`). Archiva la anterior en la misma transacción; si ya estaba publicada responde 200 con `alreadyPublished: true`. Auditado (`edition.publish`). — *M7* |
| `GET /admin/overview` | Editor | Edición vigente, hoy y mañana, artículos por estado, reserva educativa (objetivo 10), gasto de IA y avisos (sin edición, edición de respaldo, mañana sin preparar tras las 21:00, reserva baja, revisiones pendientes, gasto ≥ 80 %). — *M7* |
| `/admin/categories` CRUD + reordenar | Admin | Pendiente (no entra en M7). |
| `GET /admin/sources` · `GET /admin/sources/{id}` | Admin | Fuentes con licencia, estado y salud (fallos seguidos, último error, próxima lectura). — *M5* |
| `POST /admin/sources` `{name, connector, endpointUrl, homepageUrl, language, usageMode, reliabilityTier, defaultCategoryId?, fetchIntervalMinutes}` | Admin | → 201 deshabilitada y con licencia `Unverified`. URL https sin credenciales (422 `invalid_endpoint_url`); 422 `source-already-registered` · `invalid-category`. Auditado (`source.create`). — *M5* |
| `POST /admin/sources/{id}/license` `{licenseType, licenseUrl, note}` | Admin | Registra la verificación (quién y cuándo). `Unverified` no se acepta. Auditado con antes/después (`source.license-verified`). — *M5* |
| `POST /admin/sources/{id}/enable` · `…/disable` `{reason}` | Admin | Habilitar sin licencia verificada → 422 `license-not-verified` (y además lo impide un `CHECK` en BD). Auditados. — *M5* |
| `GET /admin/runs?job=&cursor=&limit=` · `GET /admin/runs/{id}` | Editor | Historial de `content_generation_runs`, más reciente primero; `limit` 1–100 (20 por defecto); `job` desconocido → 404 `job-not-found`; cursor inválido → 422 `invalid-cursor`. — *M5* |
| `POST /admin/jobs/{jobKey}/trigger` (cabecera opcional `Idempotency-Key`, 8–64 de `[A-Za-z0-9_-]`) | Admin | `jobKey`: `ingest`, `cluster`, `cleanup`, `triage`, `generate`, `evaluate`, `prepare-edition`, `publish-edition`. En la interfaz, botón «Ejecutar ahora» de *Ejecuciones* (M8). Encola el disparo en Quartz: lo ejecuta **un** Worker. 202 `{jobKey, requestId, accepted: true}`; la misma clave otra vez → 200 `accepted: false` y no se repite. 404 `job-not-found` · 422 `invalid-idempotency-key` · 503 `scheduler-not-ready` si ningún Worker ha registrado aún el job. Auditado (`job.trigger`). — *M5* |
| `GET /admin/settings` · `PUT /admin/settings` `{values, version}` | Admin | Composición, calidad, presupuesto, generación y, desde M8, `archive.readingPolicy` (`sharedDailyBudget` · `unlimited`; por defecto `Archive:ReadingPolicy`), con los valores por defecto al lado. Validación de rangos (422 `invalid-settings`); concurrencia optimista: una versión distinta de la guardada → **409** `settings-version-conflict`. Auditado con antes/después (`settings.update`); los jobs leen el valor nuevo sin reiniciar. — *M7* |
| `GET /admin/ai/status` | Editor | Gasto del día y del mes frente al presupuesto, llamadas, fallos y rechazos por presupuesto del día, uso por operación y errores recientes (de `ai_usage_records`). — *M7* |
| `GET /admin/users?query=&cursor=&limit=` · `PUT /admin/users/{id}/role` `{role}` · `POST …/block` `{reason}` · `POST …/unblock` · `POST …/mfa/reset` | Admin | `role`: `Reader`, `Editor` o `Admin` (el rol `Reader` se conserva siempre). Bloquear revoca todas las sesiones y hace fallar login y refresh; es distinto del bloqueo temporal por intentos de Identity. `mfa/reset` (M10) quita la verificación en dos pasos de otra cuenta y cierra sus sesiones. Cada usuario lleva `mfaEnabled`. 422 `cannot-modify-self` · `invalid-role` · 404 `user-not-found`. Auditados (`user.role-changed`, `user.blocked`, `user.unblocked`, `user.mfa-reset`). — *M7, M10* |
| `GET /admin/audit-logs?entityType=&cursor=&limit=` | Admin | Solo lectura, más reciente primero. — *M5* |

## Salud

`GET /health/live`, `GET /health/ready` (no expuestos públicamente con detalle; Caddy solo publica `live`).
