# Seguridad

> Estado: implementado y verificado hasta M10. Revisión OWASP ASVS nivel 2 con evidencia y hallazgos abiertos en [SECURITY_REVIEW.md](SECURITY_REVIEW.md); operación en [OPERATIONS.md](OPERATIONS.md).

## 1. Autenticación

| Decisión | Detalle | Motivo |
|---|---|---|
| ASP.NET Core Identity | Hash de contraseñas (PBKDF2 por defecto de Identity, iteraciones actuales), bloqueo por intentos, tokens de verificación/reset | Implementación mantenida y auditada; evita criptografía propia |
| Access token JWT | 10 min, firmado (HS256 con clave ≥ 256 bits desde secreto, o RS256 si se separan emisores), `iss`/`aud`/`exp` validados, sin datos sensibles en claims | Requisito del brief; API stateless |
| Access token **en memoria** del cliente | Nunca en `localStorage`/`sessionStorage` | Reduce el impacto de XSS |
| Refresh token en cookie | `HttpOnly; Secure; SameSite=Strict; Path=/api/v1/auth`, 30 días **absolutos desde el login** (la rotación no los alarga, M9), **rotación** en cada uso, almacenado como hash, **detección de reutilización** (si se usa uno ya rotado ⇒ se revoca toda la familia) | Sesión persistente segura sin exponer el token a JS |
| CSRF | Solo los endpoints que leen la cookie (`/auth/refresh`, `/auth/logout` y, desde M10, `/auth/mfa/*` y `/auth/change-password`) son vulnerables: `SameSite=Strict` + mismo origen + cabecera obligatoria `X-CSRF` (no enviable cross-site sin preflight CORS) | Defensa en profundidad |
| Verificación de email obligatoria para iniciar sesión | | Evita cuentas con emails ajenos |
| Política de contraseñas | Entre 12 y 128 caracteres, sin reglas de composición, rechazo de contraseñas comunes (lista local embebida, sin enviar a terceros), de patrones repetitivos y de las que contienen «merienel» o la parte local del email | Recomendaciones NIST 800-63B |
| Respuestas no enumerables | Registro, reenvío de verificación y olvido de contraseña responden igual exista o no el email; el correo se envía fuera de la petición (ADR-022), así que el tiempo de respuesta tampoco lo delata. Si el email ya tiene cuenta confirmada, se avisa al titular por correo | |
| Inicio de sesión | Mismo 401 para contraseña incorrecta, email inexistente y cuenta bloqueada; con email desconocido se verifica igualmente un hash ficticio. Bloqueo de 15 min tras 5 intentos fallidos | Evita enumeración por respuesta o por tiempo |
| Reset de contraseña ⇒ revoca todos los refresh tokens | Cambio de contraseña ⇒ revoca todos salvo la sesión actual. Ambos avisan por correo | |
| Verificación en dos pasos (M10, ADR-035) | TOTP (RFC 6238, apps de autenticación) con 10 códigos de recuperación de un solo uso. **Obligatoria para `Editor` y `Admin`**, opcional para lectores. Con ella activa, la contraseña solo da un reto firmado (Data Protection, 5 min, ligado al sello de seguridad) que se completa en `/auth/login/mfa`. Los códigos erróneos cuentan para el bloqueo por intentos; un código TOTP no se acepta dos veces mientras pueda seguir siendo válido. El secreto y los códigos se guardan cifrados con Data Protection | ASVS V2.8 / V4.3.1 (hallazgo A1) |

**Implementación (M3):** detalles y alternativas en ADR-021. Margen de 30 s para tokens recién rotados (carrera entre pestañas).

## 2. Autorización

- Roles `Reader`, `Editor`, `Admin` con políticas nombradas (`RequireEditor`, `RequireAdmin`). **Deny by default**: fallback policy = usuario autenticado; los endpoints públicos se marcan explícitamente `[AllowAnonymous]`.
- Test de integración que recorre **todos** los endpoints registrados y comprueba que ninguno queda expuesto sin política (salvo lista blanca). *(Implementado: `EndpointAuthorizationTests`.)*
- Las rutas inexistentes responden 404 ProblemDetails también a anónimos (endpoint comodín público), para no revelar qué rutas existen.
- Los guards de Angular son UX; la autorización real está siempre en la API. El panel `/admin` (M7) exige `Editor` o `Admin`; ajustes, usuarios y fuentes, `Admin`. Las nuevas rutas las recorre `EndpointAuthorizationTests`.
- Bloqueo administrativo (M7): `users.blocked_at` impide login y refresh y revoca todas las sesiones al bloquear. Nadie puede cambiar su propio rol ni bloquearse (`cannot-modify-self`).
- Segundo factor para la mesa (M10, ADR-035): `RequireEditor` y `RequireAdmin` exigen, además del rol, el claim `amr=mfa`, que el access token solo lleva si la sesión superó la verificación en dos pasos (lo hereda cada rotación del refresh). Sin él, la API responde 403 `mfa-required` y Angular lleva al perfil para activarla. Un Admin puede restablecer el segundo factor de otra cuenta (`user.mfa-reset`, cierra sus sesiones), nunca el propio.

## 3. Protección de la aplicación

- **XSS:** Angular escapa por defecto. El cuerpo de los artículos es Markdown restringido (párrafos, **negrita** y *cursiva*): `restricted-markdown.ts` lo convierte en segmentos de texto que la plantilla interpola escapados, así que nunca se inyecta HTML. No se usa `innerHTML`. La única llamada a `bypassSecurityTrust*` es `bypassSecurityTrustUrl` para el enlace `otpauth://totp/…` del perfil (M10): lo genera el servidor, se comprueba el prefijo y Angular lo bloquearía solo por ser un esquema desconocido. CSP estricta en Caddy: `default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data: <cdn imágenes>; frame-ancestors 'none'; base-uri 'self'; form-action 'self'` (sin inline; Angular compatible con CSP vía `ngCspNonce` si fuese necesario).
- **Cabeceras (Caddy, verificadas en la E2E del stack):** HSTS (efectiva solo con TLS), `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy` restrictiva, `X-Frame-Options: DENY`, `Cross-Origin-Opener-Policy: same-origin`, sin cabecera `Server`. La API añade `Cache-Control: private, no-store` en auth y `/me`.
- **CORS:** no se habilita en ningún entorno: producción es mismo origen (Caddy) y en desarrollo `ng serve` hace de proxy de `/api`. Probado que un preflight de otro origen no recibe `Access-Control-Allow-Origin`.
- **Rate limiting:** ASP.NET Core RateLimiter por IP (ventana fija de 1 min): `auth-strict` 10/min (registro, verificación, reenvío, login, segundo paso del login, olvido, restablecimiento, cambio de contraseña y gestión de la verificación en dos pasos) y `auth-session` 60/min (refresh, logout); configurables en `RateLimiting:*`. Respuesta 429 ProblemDetails con `Retry-After`. La IP real llega de Caddy por `X-Forwarded-For`, en el que solo se confía desde la red interna del stack (`Network:TrustedProxies`). Desde M4, `reading` limita las sesiones de lectura (abrir, latir, pausar) a 60/min **por usuario** (claim `sub`; `RateLimiting:ReadingPermitsPerMinute`). Desde M8, `search` limita la búsqueda a 30/min por usuario (`RateLimiting:SearchPermitsPerMinute`). La consulta va siempre como parámetro de SQL (`websearch_to_tsquery`), nunca concatenada. Pendiente: límites por email.
- **Validación de entrada:** FluentValidation en todos los DTOs (filtro global que responde 400 `application/problem+json` con errores por campo); límites de tamaño de cuerpo; paginación acotada.
- **SQL:** solo EF Core / consultas parametrizadas.
- **SSRF:** las URLs de fuentes solo las da de alta un Admin y deben ser `https` sin credenciales. El cliente HTTP del Worker (`SourceHttpHandler`, M5) resuelve el host en cada conexión, también tras una redirección, y solo se conecta a unicast global. Así bloquea loopback, redes privadas, enlace local (`169.254.169.254`, metadatos de nube), CGNAT, ULA y prefijos IPv6 que encapsulan IPv4, y también el *DNS rebinding*. Va sin proxy, con 5 redirecciones como máximo, 30 s y 5 MB.
- **Consulta SPARQL (Wikidata):** la consulta la genera el código; de la fuente solo entra el idioma, validado contra `^[a-z]{2,3}$`, y la fecha como enteros. El endpoint no puede llevar consulta propia (lo impide el dominio). La respuesta JSON se lee con profundidad máxima 32 y solo se aceptan entidades `http://www.wikidata.org/entity/Q…` y artículos https.
- **XML de terceros (XXE):** los feeds se leen con DTD ignorada, sin resolvedor de entidades externas y con límite de expansión; un XML malformado o no soportado cuenta como fallo de la fuente.
- **Inyección de prompts (M6):** el texto de las fuentes va siempre como documento delimitado y nunca en el prompt de sistema.
  - Cada prompt indica que lo que haya dentro son datos y no órdenes.
  - Los `<` del texto se neutralizan para que no pueda cerrar la etiqueta `<documento>` ni abrir otra.
  - La salida solo se usa tras validarla contra el esquema JSON y las reglas del dominio. Los ids de candidatos y documentos deben existir: una respuesta no puede hacer referencia a algo que no se le dio.
  - Un pasaje citado solo cuenta como evidencia si está literalmente en el documento.
  - El texto generado se trata como Markdown no confiable: se sanitiza al renderizar, como todo el cuerpo de artículo.
  - Ninguna pieza generada se aprueba sola durante la calibración (`AI:Quality:AutoApprove=false`). `News` no se aprueba sola nunca.
  - Riesgo residual: un feed que manipule al modelo para que *valore* mal un candidato en el triaje. Solo puede llevarlo a generación o descartarlo, y nunca a publicación sin pasar las puertas ni la revisión humana.
- **IA solo en el Worker:** la API no registra `IAIProvider` (prueba `AiBoundaryTests`); los botones de administración solo encolan jobs.
- **Gasto de IA:** límites diario, mensual, por ejecución y de artículos por día, comprobados antes de cada llamada. Cada llamada, también las rechazadas por presupuesto, queda en `ai_usage_records`. El Worker no arranca si un modelo configurado no tiene precio.
- **Errores:** `ProblemDetails` sin trazas en producción; detalle solo en logs.

## 4. Secretos

- Nunca en el repo. `.env.example` con nombres y sin valores; `.gitignore` cubre `.env`, `appsettings.*.local.json`, `*.pfx`.
- Desarrollo: `dotnet user-secrets` y `.env` local. Producción: variables de entorno / Docker secrets en el servidor, con permisos restringidos.
- Escaneo de secretos (gitleaks) en CI antes de cada merge, sobre todo el historial. Los falsos positivos ya publicados se ignoran uno a uno por huella en `.gitleaksignore` (commit, archivo, regla y línea), con su justificación; nunca se desactiva una regla ni se excluye un archivo. En código nuevo, los datos de prueba con forma de secreto (p. ej. JWT) se generan en tiempo de ejecución, no como literales.
- Clave de firma JWT, clave de API de Anthropic, contraseña de BD y SMTP: rotables sin cambiar código. La clave de Anthropic (`ANTHROPIC_API_KEY` en `deploy/.env`, o `AI__Anthropic__ApiKey`) solo la recibe el Worker. No se escribe en logs: los errores del proveedor se registran por tipo y mensaje del SDK, nunca con la petición. En el stack: `JWT_SIGNING_KEY`, `SMTP_*` y `POSTGRES_PASSWORD` en `deploy/.env` (no versionado; `INGESTION_CONTACT_URL` va ahí también, aunque no es secreta); el CI genera valores de un solo uso.
- Desde M9:
  - `deploy/scripts/init-env.sh` genera los secretos del `.env` (permisos 600) y nunca sobrescribe uno existente: `POSTGRES_PASSWORD`, `POSTGRES_APP_PASSWORD`, `JWT_SIGNING_KEY` y el certificado de Data Protection.
  - El certificado cifra las claves de Data Protection guardadas en la base (ADR-032).
  - Rotación de cada secreto en `OPERATIONS.md` §8.

## 5. Datos personales (RGPD)

- Datos mínimos: email, nombre visible opcional, zona horaria, preferencias, actividad de lectura.
- Exportación (`/me/export`, JSON descargable sin hashes ni tokens) y borrado de cuenta (`DELETE /me`, exige la contraseña) con borrado físico en cascada (sesiones, preferencias). *(Implementado en M3.)* Desde M10, el borrado anonimiza también la auditoría (ADR-034): `app.anonymize_audit_subject` (`SECURITY DEFINER`, única vía que el trigger append-only permite) quita `actor_id` e IP de las filas en las que actuó y el identificador y los datos antes/después de las filas sobre su cuenta. Queda una fila `account.deleted` sin datos personales con el número de filas anonimizadas.
- Retención: sesiones de lectura 90 días; `daily_usage` 13 meses (agregado); logs de contenedor con rotación por tamaño (10 MB × 5 por contenedor). Desde M10, la limpieza diaria purga `daily_usage` con más de `Pipeline:DailyUsageRetentionMonths` meses (13 por defecto).
- Sin analítica de terceros ni píxeles; fuentes tipográficas autoalojadas (sin peticiones a Google Fonts).
- Política de privacidad y términos redactados a partir del comportamiento real; **revisión legal recomendada** antes de producción.

## 6. Administración y auditoría

- Toda acción admin (cambios de estado de artículos, publicación manual, configuración, fuentes, roles, disparo de jobs) genera `audit_logs` con before/after.
- `audit_logs` es append-only: un trigger rechaza `UPDATE`, `DELETE` y `TRUNCATE` incluso al propietario de la tabla (M5, ADR-025). Desde M9, API y Worker conectan con un rol solo de datos sin `UPDATE`/`DELETE` en `audit_logs` ni DDL; solo el migrador usa el propietario (ADR-031, `DatabaseRoleTests`).
- Auditado desde M5: alta, licencia, habilitar y deshabilitar fuentes; deshabilitado automático por fallos (actor `System`); disparo manual de jobs; concesión de rol por consola (`--grant-role`, actor `Cli`). Cada fila lleva actor, rol, IP y `correlation_id`.
- Auditado desde M7: decisiones y ediciones de artículos, verificación humana de afirmaciones, preparación, composición y publicación de ediciones, cambios de ajustes y de rol, bloqueos y desbloqueos, todos con antes/después cuando hay cambio de estado.
- Auditado desde M10: activar y desactivar la verificación en dos pasos y renovar los códigos (`account.mfa-*`), su restablecimiento por un Admin (`user.mfa-reset`) y el borrado de cuentas (`account.deleted`, actor `System`).
- Rutas de administración con `Cache-Control: no-store` y límite por usuario (`RateLimiting:AdminPermitsPerMinute`).
- Cambios de umbrales/configuración validados por rango y versionados (409 ante una versión vieja, M7). La política del archivo (M8) es un ajuste más: se audita con antes/después.
- **Solo desarrollo y E2E (M8, ADR-030):**
  - `--seed-dev-edition` y `--seed-dev-pipeline` terminan con error en Production.
  - El Worker no arranca con `AI:Provider=Scripted` en Production.
  - La cuenta Admin de la semilla solo se crea si se configuran `DevSeed:AdminEmail` y `DevSeed:AdminPassword`. En CI la contraseña es aleatoria, de un solo uso y enmascarada en los logs.
  - La fuente de la semilla tiene licencia registrada pero está deshabilitada: la ingesta nunca la descarga.

## 7. Límite de lectura: modelo de amenazas

| Amenaza | Mitigación |
|---|---|
| Manipular el temporizador en Angular/devtools | El tiempo restante lo calcula el servidor con su reloj; el cliente solo interpola y se corrige con cada respuesta. La caducidad del JWT también se valida con el reloj de la aplicación (ADR-023) |
| Borrar cookies/localStorage | No se guarda estado de tiempo en el cliente |
| Muchas pestañas o dispositivos | Línea temporal única por usuario |
| Reenviar latidos | `sequence` idempotente + crédito máx. por intervalo |
| Cambiar zona horaria para reiniciar | Cambio efectivo al día siguiente, máx. 1 cada 7 días |
| Crear cuentas nuevas | Verificación de email + rate limit de registro (riesgo residual aceptado: no es un control de pago) |
| Conservar texto ya descargado | **Riesgo aceptado** (contrato de bienestar, no DRM) |

## 8. Revisión de seguridad

Hecha en M9 (2026-12-17): [SECURITY_REVIEW.md](SECURITY_REVIEW.md).
- Revisión OWASP ASVS nivel 2 capítulo a capítulo, con 6 hallazgos corregidos y 4 abiertos con mitigación. El más relevante abierto es la falta de segundo factor en la administración.
- Dependencias sin vulnerabilidades conocidas (`dotnet list package --vulnerable`, `npm audit`).
- Imágenes escaneadas con Trivy en CI.
- TLS y cabeceras comprobados contra el stack de producción.

Repetirla ante cambios de autenticación, administración o despliegue.
