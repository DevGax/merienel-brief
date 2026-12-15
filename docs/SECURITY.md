# Seguridad

> Estado: **propuesta**. Cada control se marcará como implementado/verificado en `PROGRESS.md` cuando exista prueba que lo respalde.

## 1. Autenticación

| Decisión | Detalle | Motivo |
|---|---|---|
| ASP.NET Core Identity | Hash de contraseñas (PBKDF2 por defecto de Identity, iteraciones actuales), bloqueo por intentos, tokens de verificación/reset | Implementación mantenida y auditada; evita criptografía propia |
| Access token JWT | 10 min, firmado (HS256 con clave ≥ 256 bits desde secreto, o RS256 si se separan emisores), `iss`/`aud`/`exp` validados, sin datos sensibles en claims | Requisito del brief; API stateless |
| Access token **en memoria** del cliente | Nunca en `localStorage`/`sessionStorage` | Reduce el impacto de XSS |
| Refresh token en cookie | `HttpOnly; Secure; SameSite=Strict; Path=/api/v1/auth`, 30 días, **rotación** en cada uso, almacenado como hash, **detección de reutilización** (si se usa uno ya rotado ⇒ se revoca toda la familia) | Sesión persistente segura sin exponer el token a JS |
| CSRF | Solo los endpoints que leen la cookie (`/auth/refresh`, `/auth/logout`) son vulnerables: `SameSite=Strict` + mismo origen + cabecera obligatoria `X-CSRF` (no enviable cross-site sin preflight CORS) | Defensa en profundidad |
| Verificación de email obligatoria para iniciar sesión | | Evita cuentas con emails ajenos |
| Política de contraseñas | Mín. 12 caracteres, sin reglas de composición arbitrarias, comprobación contra lista de contraseñas comunes (local, sin enviar a terceros) | Recomendaciones NIST 800-63B |
| Respuestas no enumerables | Registro / olvido de contraseña responden igual exista o no el email | |
| Reset de contraseña ⇒ revoca todos los refresh tokens | | |

## 2. Autorización

- Roles `Reader`, `Editor`, `Admin` con políticas nombradas (`RequireEditor`, `RequireAdmin`). **Deny by default**: fallback policy = usuario autenticado; los endpoints públicos se marcan explícitamente `[AllowAnonymous]`.
- Test de integración que recorre **todos** los endpoints registrados y comprueba que ninguno queda expuesto sin política (salvo lista blanca).
- Los guards de Angular son UX; la autorización real está siempre en la API.

## 3. Protección de la aplicación

- **XSS:** Angular escapa por defecto; el cuerpo de artículos se guarda en Markdown, se renderiza a HTML en servidor con sanitizador de lista blanca y se marca como seguro solo tras sanitizar. Prohibido `bypassSecurityTrust*` salvo en el componente de render de artículo (revisado). CSP estricta en Caddy: `default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data: <cdn imágenes>; frame-ancestors 'none'; base-uri 'self'; form-action 'self'` (sin inline; Angular compatible con CSP vía `ngCspNonce` si fuese necesario).
- **Cabeceras:** HSTS, `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy` restrictiva.
- **CORS:** en producción no se habilita (mismo origen). En desarrollo, solo `http://localhost:4200`.
- **Rate limiting:** ASP.NET Core RateLimiter por IP y por usuario (auth, heartbeats, búsqueda, admin).
- **Validación de entrada:** FluentValidation en todos los DTOs; límites de tamaño de cuerpo; paginación acotada.
- **SQL:** solo EF Core / consultas parametrizadas.
- **SSRF:** las URLs de fuentes solo las da de alta un Admin; el cliente HTTP del Worker bloquea IPs privadas/loopback/metadata, solo `https`, tamaño y tiempo máximos.
- **Inyección de prompts:** contenido de feeds tratado como datos (ver `AI_INTEGRATION.md` §5); la salida de IA nunca se ejecuta ni se interpreta como HTML sin sanitizar; los artículos no se publican sin pasar puertas de calidad.
- **Errores:** `ProblemDetails` sin trazas en producción; detalle solo en logs.

## 4. Secretos

- Nunca en el repo. `.env.example` con nombres y sin valores; `.gitignore` cubre `.env`, `appsettings.*.local.json`, `*.pfx`.
- Desarrollo: `dotnet user-secrets` y `.env` local. Producción: variables de entorno / Docker secrets en el servidor, con permisos restringidos.
- Escaneo de secretos (gitleaks) en CI antes de cada merge.
- Clave de firma JWT, clave de API de Anthropic, contraseña de BD y SMTP: rotables sin cambiar código.

## 5. Datos personales (RGPD)

- Datos mínimos: email, nombre visible opcional, zona horaria, preferencias, actividad de lectura.
- Exportación (`/me/export`) y borrado de cuenta (`DELETE /me`) con borrado en cascada; `audit_logs` anonimiza el actor.
- Retención: sesiones de lectura 90 días; `daily_usage` 13 meses (agregado); logs 30 días.
- Sin analítica de terceros ni píxeles; fuentes tipográficas autoalojadas (sin peticiones a Google Fonts).
- Política de privacidad y términos redactados a partir del comportamiento real; **revisión legal recomendada** antes de producción.

## 6. Administración y auditoría

- Toda acción admin (cambios de estado de artículos, publicación manual, configuración, fuentes, roles, disparo de jobs) genera `audit_logs` con before/after.
- `audit_logs` es append-only: el usuario de BD de la aplicación no tiene `UPDATE/DELETE` sobre esa tabla.
- Cambios de umbrales/configuración validados por rango y versionados.

## 7. Límite de lectura: modelo de amenazas

| Amenaza | Mitigación |
|---|---|
| Manipular el temporizador en Angular/devtools | El tiempo restante lo calcula el servidor con su reloj |
| Borrar cookies/localStorage | No se guarda estado de tiempo en el cliente |
| Muchas pestañas o dispositivos | Línea temporal única por usuario |
| Reenviar latidos | `sequence` idempotente + crédito máx. por intervalo |
| Cambiar zona horaria para reiniciar | Cambio efectivo al día siguiente, máx. 1 cada 7 días |
| Crear cuentas nuevas | Verificación de email + rate limit de registro (riesgo residual aceptado: no es un control de pago) |
| Conservar texto ya descargado | **Riesgo aceptado** (contrato de bienestar, no DRM) |

## 8. Revisión de seguridad

Antes de producción (hito M9): revisión de dependencias (`dotnet list package --vulnerable`, `npm audit`), escaneo de imágenes Docker, revisión manual OWASP ASVS nivel 2 de auth/admin, pruebas de autorización automatizadas, y comprobación de cabeceras con el despliegue real.
