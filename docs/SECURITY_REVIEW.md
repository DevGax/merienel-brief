# Revisión de seguridad (OWASP ASVS 4.0.3, nivel 2)

> Revisión del hito M9, 2026-12-17, sobre la rama `feature/m9-produccion`. Contrastada contra el código, las pruebas y un despliegue real del stack de producción en local (Caddy con TLS, `docker-compose.prod.yml`). No es una auditoría externa: es una revisión manual capítulo a capítulo con evidencia. Repetirla antes de cada cambio grande de autenticación, administración o despliegue.
>
> **Actualización M10 (2026-12-17, rama `feature/m10-lanzamiento`):** cerrados A1, A2 y A3; A4 queda como riesgo aceptado mientras la base esté en el mismo host.

## Resumen

| Resultado | Cantidad |
|---|---|
| Hallazgos corregidos en M9 | 6 |
| Hallazgos abiertos en M9 (riesgo aceptado o pendiente, con mitigación) | 4 |
| Cerrados en M10 | 3 (A1, A2, A3) |
| Abiertos tras M10 | 1 (A4, riesgo aceptado) |
| Dependencias con vulnerabilidades conocidas | 0 (NuGet y npm, 2026-12-17) |

**Corregidos en M9:**

1. **V3.3.2 — La sesión no caducaba nunca si se usaba.** Cada rotación del refresh token sumaba otros 30 días. Ahora la rotación hereda la caducidad: la sesión dura 30 días desde el login y obliga a autenticarse de nuevo. Prueba: `SessionTests.Rotation_keeps_the_absolute_session_lifetime_from_login`.
2. **V1.4 / V14.1 — La aplicación usaba el propietario de la base.** API y Worker podían alterar el esquema y borrar la auditoría. Ahora conectan con un rol solo de datos, `merienel_app` (ADR-031). Prueba: `DatabaseRoleTests`, 11 sentencias denegadas con `42501`.
3. **V6.4.1 — Claves de Data Protection en claro en la base.** Protegen los tokens de verificación y restablecimiento. Ahora se cifran con un certificado RSA que solo está en el entorno (ADR-032). Prueba: `DataProtectionKeyTests`.
4. **V14.2 — Contenedores sin endurecer.** Ahora tienen sistema de archivos de solo lectura, `cap_drop: ALL`, `no-new-privileges` y límites de memoria en producción. Antes no había comprobación de salud del Worker ni del web; ahora hay latido del Worker (scheduler en marcha y base accesible) y del web.
5. **V10.3 — Sin escaneo de imágenes.** Trivy en CI, como contenedor fijado por digest, sobre las cuatro imágenes desplegadas (API, Worker, web y PostgreSQL). Falla con CRITICAL/HIGH que tengan arreglo publicado. Su primera ejecución encontró CVE altas en la imagen web (paquetes de Alpine y el binario oficial de Caddy, compilado con Go 1.27.3): la imagen actualiza los paquetes y compila Caddy desde su código con Go 1.27.5 y dependencias corregidas (`frontend/Dockerfile`). La imagen de PostgreSQL oficial traía busybox sin parchear y un `gosu` compilado con Go 1.24.6: se usa una derivada que actualiza los paquetes y recompila gosu con Go 1.27.5 (`deploy/postgres/Dockerfile`).
6. **Documentación desalineada.** `SECURITY.md` §3 hablaba de un render HTML con sanitizador en servidor y §5 de «logs 30 días». Ninguna de las dos cosas es así; ver V5.3 y V7.1.

**Cerrados en M10:**

- **A1 — Segundo factor en la administración.** TOTP obligatorio para `Editor` y `Admin`; las políticas exigen el claim `amr=mfa` (ADR-035). Pruebas: `MfaTests` (7), `SettingsAndUsersTests` y la E2E del stack, que activa el segundo factor del Admin desde la interfaz.
- **A2 — Auditoría con datos de cuentas borradas.** Función `app.anonymize_audit_subject` y trigger de fila que solo permite anonimizar (ADR-034). Pruebas: `AuditAnonymizationTests` y `DatabaseRoleTests`.
- **A3 — Caddy como root.** Usuario 10001 sin ninguna capacidad; los puertos bajos se abren con un sysctl del contenedor (ADR-037). Comprobado en un contenedor aislado con la imagen base.

**Abiertos (tabla de M9; su estado actual va arriba):**

| # | Requisito | Hallazgo | Mitigación actual | Propuesta |
|---|---|---|---|---|
| A1 | V4.3.1, V2.8 | La administración no exige segundo factor (TOTP o WebAuthn) | Contraseña ≥ 12 sin comunes; bloqueo tras 5 fallos; 10 intentos/min por IP; sesión absoluta de 30 días; auditoría de cada acción; bloqueo de cuentas por un Admin | MFA TOTP para `Editor` y `Admin` en un hito posterior. Mientras tanto, pocas cuentas de administración y contraseñas de gestor |
| A2 | V8.3 (RGPD) | Al borrar una cuenta, `audit_logs` conserva el id del actor y su IP: el trigger append-only impide anonimizarlos | Es un id opaco, no un email; la tabla solo la leen administradores | Función `SECURITY DEFINER` que anonimice al borrar (ya prevista en ADR-025) |
| A3 | V14.2.6 | El contenedor web (Caddy) corre como root dentro del contenedor | Sin capacidades salvo `NET_BIND_SERVICE`, `no-new-privileges`, raíz de solo lectura | Usuario sin privilegios con volúmenes `/data` y `/config` preparados |
| A4 | V9.2.2 | API/Worker ↔ PostgreSQL sin TLS | Red interna del stack; PostgreSQL no publica puertos en producción | TLS en PostgreSQL si la base sale del mismo host |

## Por capítulo

Leyenda: ✅ cumple · ⚠️ cumple con riesgo aceptado · ❌ no cumple (abierto) · — no aplica.

### V1 Arquitectura

| Req. | Estado | Evidencia |
|---|---|---|
| 1.1 Ciclo seguro, modelo de amenazas | ✅ | `SECURITY.md` §7 (límite de lectura), ADRs, revisión por hitos |
| 1.2 Componentes con privilegio mínimo | ✅ | Rol de base solo de datos (ADR-031); la IA solo en el Worker (`AiBoundaryTests`); la clave de Anthropic solo la recibe el Worker |
| 1.4 Control de acceso centralizado | ✅ | Fallback policy = autenticado; políticas `RequireEditor` / `RequireAdmin` (`AuthSetup.cs`) |
| 1.5 Validación en una capa de confianza | ✅ | FluentValidation en todos los DTOs; reglas de dominio en `ArticleWorkflow` |
| 1.6 Gestión de claves | ✅ | Secretos solo en `deploy/.env` (600) o en el entorno; `init-env.sh` los genera; rotación en `OPERATIONS.md` §8 |
| 1.14 Separación de componentes | ✅ | Caddy es el único servicio con puertos; API, Worker y PostgreSQL solo en la red interna |

### V2 Autenticación

| Req. | Estado | Evidencia |
|---|---|---|
| 2.1.1–2.1.9 Contraseñas | ✅ | 12–128 caracteres, sin reglas de composición, lista local de comunes, se puede pegar (`PasswordPolicy.cs`) |
| 2.2.1 Anti-automatización | ✅ | Bloqueo de 15 min tras 5 fallos y `auth-strict` 10/min por IP (`SecurityHeadersAndLimitsTests`, `RegistrationAndLoginTests`) |
| 2.2.3 Aviso de cambios | ✅ | Correo al cambiar o restablecer la contraseña |
| 2.4 Almacenamiento de credenciales | ✅ | PBKDF2 de Identity; refresh tokens guardados como SHA-256 |
| 2.5 Recuperación | ✅ | Token de un solo uso con caducidad (`EmailTokenLifespanHours`); respuesta no enumerable; revoca todas las sesiones |
| 2.8 / 4.3.1 Segundo factor en administración | ✅ | TOTP obligatorio para la mesa, con códigos de recuperación, antirrepetición y secretos cifrados (M10, ADR-035) |

### V3 Sesiones

| Req. | Estado | Evidencia |
|---|---|---|
| 3.2 Tokens con entropía suficiente | ✅ | Refresh de 256 bits (`RandomNumberGenerator`) |
| 3.3.1 Cierre de sesión | ✅ | `Logout_revokes_the_session_and_clears_the_cookie` |
| 3.3.2 Reautenticación periódica | ✅ | Corregido en M9: 30 días absolutos desde el login; access token de 10 min |
| 3.3.4 Ver y cerrar otras sesiones | ⚠️ | El cambio de contraseña revoca las demás sesiones y un Admin puede bloquear la cuenta; no hay lista de sesiones para el usuario |
| 3.4 Cookies | ✅ | `HttpOnly; Secure; SameSite=Strict; Path=/api/v1/auth` |
| 3.5 Tokens sin estado | ✅ | JWT con `iss`, `aud` y `exp` validados; algoritmo fijado a HS256; desfase de reloj de 30 s |
| 3.7 Reuso de refresh | ✅ | Revoca toda la familia (`Reusing_a_rotated_token_revokes_the_whole_session`) |

### V4 Control de acceso

| Req. | Estado | Evidencia |
|---|---|---|
| 4.1.3 Deny by default | ✅ | `EndpointAuthorizationTests` recorre todos los endpoints |
| 4.2.1 IDOR | ✅ | Lectura, preferencias y exportación por el `sub` del token, nunca por un id del cliente |
| 4.2.2 CSRF | ✅ | `SameSite=Strict` + cabecera `X-CSRF` en refresh y logout |
| 4.3.1 Segundo factor en administración | ✅ | Políticas `RequireEditor`/`RequireAdmin` con `amr=mfa`; 403 `mfa-required` (M10) |
| 4.3.2 Sin listado de directorios ni metadatos | ✅ | `/openapi` da 401 en producción y Caddy no lo expone; rutas inexistentes dan 404 también a anónimos |

### V5 Validación, saneado y codificación

| Req. | Estado | Evidencia |
|---|---|---|
| 5.1 Validación de entrada | ✅ | FluentValidation global; límites de tamaño y paginación |
| 5.2.6 SSRF | ✅ | `SourceHttpHandler`: solo unicast global, comprobado en cada conexión (también tras redirecciones) |
| 5.3.3 Codificación de salida (XSS) | ✅ | El cuerpo de artículo es Markdown restringido (párrafos, negrita y cursiva) convertido en segmentos de texto que Angular interpola escapados (`restricted-markdown.ts`): nunca se inyecta HTML. No hay `innerHTML` ni `bypassSecurityTrust*` |
| 5.3.4 SQL | ✅ | EF Core y SQL parametrizado; la búsqueda usa `websearch_to_tsquery` con parámetro |
| 5.5.2 XXE | ✅ | DTD ignorada y sin resolvedor en los feeds |
| Inyección de prompts | ✅ | `SECURITY.md` §3; salida validada contra esquema y dominio |

### V6 Criptografía

| Req. | Estado | Evidencia |
|---|---|---|
| 6.2 Algoritmos | ✅ | Solo los de .NET: PBKDF2, HMAC-SHA256, SHA-256 y AES (Data Protection) |
| 6.3 Aleatoriedad | ✅ | `RandomNumberGenerator`; `openssl rand` en `init-env.sh` |
| 6.4 Gestión de secretos | ✅ | Claves de Data Protection cifradas con certificado (ADR-032); rotación con certificado anterior |

### V7 Errores y registro

| Req. | Estado | Evidencia |
|---|---|---|
| 7.1.1 Sin credenciales en logs | ✅ | Serilog estructurado; los errores del proveedor de IA se registran sin la petición |
| 7.1.3 Eventos de seguridad | ✅ | Reuso de refresh, bloqueo y cambios de rol (`audit_logs` con actor, IP y `correlation_id`) |
| 7.2 Integridad del registro | ✅ | `audit_logs` append-only por trigger, y el rol de ejecución no tiene `UPDATE` ni `DELETE` |
| 7.3 Retención | ✅ | Docker `json-file` 10 MB × 5 por contenedor; auditoría en la base, con las copias |
| 7.4 Errores | ✅ | ProblemDetails sin trazas en producción, con `traceId` |

### V8 Protección de datos

| Req. | Estado | Evidencia |
|---|---|---|
| 8.1.1 Sin caché de datos sensibles | ✅ | `Cache-Control: private, no-store` en auth, `/me` y administración |
| 8.2.2 Nada sensible en el almacenamiento del navegador | ✅ | Access token solo en memoria; nada de tiempo de lectura en el cliente |
| 8.3 Datos personales | ✅ | Exportación y borrado de cuenta (RGPD). La auditoría se anonimiza al borrar la cuenta (M10, ADR-034). Las copias contienen datos personales: carpeta con permisos 700 y copias externas cifradas (`OPERATIONS.md` §5) |

### V9 Comunicaciones

| Req. | Estado | Evidencia |
|---|---|---|
| 9.1.1 TLS en todo el tráfico externo | ✅ | Caddy redirige HTTP→HTTPS (308) y renueva solo los certificados de Let's Encrypt |
| 9.1.2 / 9.1.3 Versiones y cifrados | ✅ | Comprobado con el stack de producción: TLS 1.3 y HTTP/2 y HTTP/3; TLS 1.0 y 1.1 rechazados |
| HSTS | ✅ | `Strict-Transport-Security` en todas las respuestas HTTPS |
| 9.2.2 TLS interno | ⚠️ | A4 |

### V10 Código malicioso y cadena de suministro

| Req. | Estado | Evidencia |
|---|---|---|
| 10.3.2 Integridad de dependencias | ✅ | `package-lock.json`, versiones de NuGet fijadas, imágenes base con versión exacta, Trivy fijado por digest |
| Vulnerabilidades conocidas | ✅ | `dotnet list package --vulnerable --include-transitive`: ninguna. `npm audit`: 0. Trivy en CI |
| Secretos en el repositorio | ✅ | gitleaks sobre todo el historial en CI; `deploy/.env` y `deploy/backups/` ignorados |

### V11 Lógica de negocio

| Req. | Estado | Evidencia |
|---|---|---|
| 11.1.2 Límites de uso | ✅ | 600 s por usuario y día calculados por el servidor; latidos idempotentes con crédito máximo; pruebas de concurrencia |
| 11.1.4 Anti-automatización | ✅ | Límites por usuario en lectura, búsqueda y administración |
| Gasto de IA | ✅ | Presupuestos diario, mensual y por ejecución, comprobados antes de cada llamada |

### V12 Ficheros

— No hay subida de ficheros. La exportación de cuenta se genera en memoria como JSON.

### V13 API

| Req. | Estado | Evidencia |
|---|---|---|
| 13.1.3 Sin datos sensibles en la URL | ✅ | Tokens en cuerpo o cookie; la búsqueda solo lleva la consulta |
| 13.2.1 Métodos | ✅ | Controladores con verbos explícitos |
| 13.2.5 Content-Type | ✅ | `[ApiController]` solo acepta JSON en los cuerpos (`[FromBody]`) |
| CORS | ✅ | Desactivado; prueba de preflight de otro origen |

### V14 Configuración

| Req. | Estado | Evidencia |
|---|---|---|
| 14.1 Build y despliegue reproducibles | ✅ | Dockerfiles multietapa, Compose versionado, migraciones explícitas en el migrador |
| 14.2 Dependencias y contenedores | ✅ | Raíz de solo lectura, `cap_drop: ALL`, `no-new-privileges`; API y Worker con UID 1654, la copia con UID 70 y Caddy con UID 10001 sin capacidades (M10) |
| 14.3 Sin información de depuración | ✅ | Sin cabecera `Server`; `/openapi` y detalle de errores solo fuera de producción |
| 14.4 Cabeceras HTTP | ✅ | CSP estricta, HSTS, `nosniff`, `X-Frame-Options: DENY`, COOP, `Referrer-Policy` y `Permissions-Policy` (E2E del stack y comprobación con TLS real) |
| 14.5 Host y métodos | ✅ | Caddy solo atiende `SITE_ADDRESS`; `X-Forwarded-For` solo se acepta de la red interna |

## Cómo se comprobó

- Pruebas automáticas: suite de integración completa contra PostgreSQL real, E2E del stack y prueba de recuperación (`deploy/scripts/test-backup-restore.sh`).
- Stack de producción levantado en local con `SITE_ADDRESS=localhost`:
  - `curl -I` en HTTP y HTTPS.
  - `openssl s_client -tls1`, `-tls1_1` y `-tls1_3`.
  - `/health/ready` y `/openapi` desde fuera.
  - Rutas de administración sin token.
  - Logs de arranque.
- Contenedores: `docker inspect` (`ReadonlyRootfs`, `CapDrop`, `SecurityOpt`, `User`).
- Dependencias: `dotnet list package --vulnerable --include-transitive`, `npm audit` (todas y solo producción).
- Escaneo de imágenes: solo en CI (Trivy). No se ha ejecutado en local.
