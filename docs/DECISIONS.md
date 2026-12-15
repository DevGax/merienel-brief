# Registro de decisiones (ADR)

Formato: contexto → decisión → alternativas → consecuencias. Estado: `Propuesta` hasta aprobación del propietario; `Aceptada` después.

## ADR-001 — Versiones base
**Estado:** Aceptada · 2026-12-15
- **Decisión:** .NET 10 LTS (10.0.x) con paquetes Microsoft 10.0.x; Angular 22.3.x; PostgreSQL 17; Quartz.NET 4.10.x; SDK oficial `Anthropic` 13.x.
- **Alternativas:** .NET 11 (más reciente, pero STS: menos soporte); Angular 21 (anterior).
- **Consecuencias:** entorno local actualizado por el propietario: SDK .NET 10.0.405 y Node 26.15.0 (compatible con Angular 22). Los paquetes EF/ASP.NET se fijan a la rama 10.x aunque exista 11.x.

## ADR-002 — Monolito modular con dos procesos (Api + Worker)
**Estado:** Aceptada · 2026-12-15
- **Decisión:** una solución, librerías compartidas, dos ejecutables: API HTTP y Worker Quartz.
- **Alternativas:** un único proceso (más simple, pero una caída/saturación del pipeline de IA afectaría a la lectura); microservicios (complejidad injustificada).
- **Consecuencias:** dos contenedores; despliegue y logs separados; código y BD compartidos.

## ADR-003 — Sin CQRS/Mediator/repositorios genéricos
**Estado:** Aceptada · 2026-12-15
- **Decisión:** servicios de aplicación explícitos y `DbContext` vía interfaz.
- **Consecuencias:** menos indirección; si un módulo crece, se reevalúa con ADR.

## ADR-004 — Límite de lectura con latidos y línea temporal única por usuario
**Estado:** Aceptada · 2026-12-15
- **Decisión:** el servidor acredita tiempo en función del intervalo entre latidos de *cualquier* sesión del usuario, con crédito máximo por latido y huecos no cobrados; secuencia idempotente; concurrencia optimista sobre `daily_usage`.
- **Alternativas:** WebSockets/SignalR con presencia (más preciso, más infraestructura y estado en servidor); confiar en tiempos reportados por el cliente (manipulable); "lease" exclusivo por sesión (rechaza pestañas legítimas).
- **Consecuencias:** precisión ±1 intervalo (15 s) a favor del usuario en el peor caso; sin infraestructura adicional.

## ADR-005 — Política del archivo: presupuesto diario compartido
**Estado:** Aceptada · 2026-12-15 (decisión del propietario)
- **Decisión:** leer artículos completos del archivo consume de los mismos 600 s; listados, resúmenes, historial y guardados son libres. Configurable.
- **Alternativa:** archivo ilimitado (riesgo de consumo infinito, contradice la propuesta de valor).

## ADR-006 — Mismo origen con Caddy como proxy inverso
**Estado:** Aceptada · 2026-12-15
- **Decisión:** Caddy sirve estáticos y `/api`; TLS automático.
- **Alternativas:** Nginx (sin TLS automático), API y frontend en dominios distintos (CORS + cookies cross-site).
- **Consecuencias:** cookies `SameSite=Strict`, sin CORS en producción.

## ADR-007 — Prerender solo en rutas públicas, sin SSR en runtime
**Estado:** Aceptada · 2026-12-15
- **Decisión:** prerender estático de landing/legal; zona privada CSR.
- **Consecuencias:** SEO para lo público, sin servidor Node en producción, contenido privado nunca en HTML servido.
- **Implementación (M2):** `@angular/ssr` con `outputMode: "static"`; `app.routes.server.ts` declara `Prerender` para `/`, `/concepto`, `/privacidad`, `/terminos` y `Client` para el resto (shell `index.csr.html`, al que Caddy hace fallback). No se incluye `server.ts` ni Express.

## ADR-008 — FluentValidation para validación de entrada
**Estado:** Aceptada · 2026-12-15
- **Motivo:** reglas expresivas y testeables por DTO; DataAnnotations se queda corto para reglas cruzadas (zona horaria, rangos de configuración).
- **Alternativa:** validación nativa de .NET 10 para minimal APIs; se reevaluará en M1 si cubre los casos y permite eliminar la dependencia.

## ADR-009 — Signals y servicios en lugar de NgRx
**Estado:** Aceptada · 2026-12-15
- **Motivo:** el estado global se limita a sesión, temporizador, tema y preferencias.

## ADR-010 — Versionado de API por URL (`/api/v1`)
**Estado:** Aceptada · 2026-12-15
- **Motivo:** explícito y sin dependencias; un solo cliente (nuestro frontend).

## ADR-011 — Identity de ASP.NET Core + JWT de corta vida + refresh rotatorio en cookie
**Estado:** Aceptada · 2026-12-15
- **Alternativas:** cookie de sesión pura (BFF) — más simple frente a XSS, pero el brief pide JWT; JWT en localStorage — descartado (XSS).

## ADR-012 — Fuentes con licencia como dato obligatorio
**Estado:** Aceptada · 2026-12-15
- **Decisión:** cada fuente registra licencia, modo de uso y verificación; la BD impide habilitar fuentes no verificadas; sin scraping.
- **Consecuencias:** cobertura de actualidad limitada hasta contratar una fuente de nivel B (ver ADR-013).

## ADR-013 — Sin fuente de noticias de nivel B; enfoque en conocimiento retrospectivo y curiosidades
**Estado:** Aceptada en principio · 2026-12-15 (decisión del propietario; detalle a discutir antes de M5)
- **Contexto:** contratar una agencia o API de noticias no es prioritario.
- **Decisión:** la línea editorial se orienta a piezas de interés con selección variada (aleatoria con reglas): p. ej. un invento de hace 20 años, un suceso interesante ocurrido en un país hace un año, efemérides, descubrimientos, curiosidades. La actualidad inmediata deja de ser un pilar del MVP.
- **Consecuencias:** el pipeline gana peso en `topic_backlog` y fuentes de referencia abiertas (Wikidata/Wikipedia, instituciones, archivos); la ingesta de noticias en tiempo real pierde prioridad. La categoría "Actualidad" y la composición de la edición se revisarán en la discusión previa a M5. No afecta a M1–M4.

## ADR-014 — Modelo de IA por defecto y por operación
**Estado:** Aceptada · 2026-12-15
- **Decisión:** `claude-opus-5-5` para todas las operaciones, configurable por operación; esfuerzo explícito por operación. Cambios a modelos más baratos solo con evaluación medida.

## ADR-015 — Autopublicación desactivada para `News` durante la calibración
**Estado:** Aceptada · 2026-12-15
- **Decisión:** las noticias pasan siempre por revisión humana hasta validar los umbrales con datos; los `Explainer` pueden autopublicarse si superan puertas y umbral.

## ADR-016 — Tipografías Newsreader + Inter (OFL), autoalojadas
**Estado:** Aceptada · 2026-12-15
- **Motivo:** licencia comercial libre, calidad editorial, privacidad (sin CDN de terceros).

## ADR-017 — Controladores MVC (`[ApiController]`)
**Estado:** Aceptada · 2026-12-15 (M1, revisada por decisión del propietario)
- **Decisión:** la API se implementa con controladores (`ControllerBase` + `[ApiController]`), un controlador por recurso, rutas explícitas `api/v1/...` por atributo.
- **Alternativas:** Minimal APIs con grupos de endpoints (implementación inicial de M1, sustituida por preferencia del propietario).
- **Consecuencias:** `[ApiController]` aporta validación automática del modelo con respuestas ProblemDetails 400; filtros y convenciones de MVC disponibles para autorización y auditoría. OpenAPI generado por `Microsoft.AspNetCore.OpenApi`; Swagger UI (`Swashbuckle.AspNetCore.SwaggerUI`, solo la UI) únicamente en Development.

## ADR-018 — CSP sin scripts en línea: se desactiva el "inline critical CSS" de Angular
**Estado:** Aceptada · 2026-12-15 (M1)
- **Contexto:** la optimización `inlineCritical` del build de Angular inserta un `<script>` en línea que la CSP `script-src 'self'` bloquea.
- **Decisión:** `optimization.styles.inlineCritical = false` en producción. `style-src` mantiene `'unsafe-inline'` porque Angular inyecta los estilos de componentes en `<style>`; riesgo bajo (no ejecuta código). Se evaluará `ngCspNonce` en M9.
- **Consecuencias:** CSP estricta para scripts; coste de rendimiento despreciable con una única hoja de estilos global pequeña.

## ADR-020 — Hidratación sin réplica de eventos ni hidratación incremental
**Estado:** Aceptada · 2026-12-15 (M2)
- **Contexto:** en Angular 22, `provideClientHydration()` activa por defecto la hidratación incremental, que incluye la réplica de eventos (`jsaction`). Ambas insertan en el HTML prerenderizado dos `<script>` en línea que la CSP `script-src 'self'` (ADR-018) bloquea. Detectado con Lighthouse sobre el stack Docker; las pruebas E2E sirven ahora la misma CSP y fallan ante cualquier error de consola.
- **Decisión:** `provideClientHydration(withNoIncrementalHydration())` y sin `withEventReplay()`. El tema elegido por el usuario se aplica antes del primer pintado con un script externo (`/theme-init.js`), no en línea.
- **Alternativas:** permitir los scripts por hash en la CSP (el hash cambia con cada versión de Angular y con los tipos de evento; frágil); nonces (exigen un servidor que genere la página en cada petición, descartado por ADR-007).
- **Consecuencias:** un clic hecho antes de que hidrate la página no se reproduce (los enlaces funcionan igualmente, son `<a href>` reales); los bloques `@defer` no se hidratan de forma incremental. Coste despreciable en páginas públicas de texto.

## ADR-019 — Microsoft.Testing.Platform como runner de `dotnet test`
**Estado:** Aceptada · 2026-12-15 (M1)
- **Contexto:** con xUnit v3 y el SDK de .NET 10, `dotnet test` en modo VSTest ya no está soportado.
- **Decisión:** `global.json` declara `"test": { "runner": "Microsoft.Testing.Platform" }`; se ejecuta con `dotnet test --solution MerienelBrief.slnx`.

## ADR-021 — Cuentas y sesiones: Identity como adaptador, JWT corto y refresh rotatorio con margen de carrera
**Estado:** Aceptada · 2026-12-15 (M3)
- **Contexto:** CLAUDE.md fija access token solo en memoria, refresh en cookie `HttpOnly/Secure/SameSite=Strict` y deny-by-default. Hacía falta decidir dónde vive la lógica de cuentas, cómo se firma el token y cómo se rota el refresh sin romper varias pestañas.
- **Decisión:**
  - La lógica de cuentas (`AccountService`, `RefreshTokenService`, `AccessTokenIssuer`) vive en `Infrastructure/Identity` como adaptador sobre ASP.NET Core Identity (`AddIdentityCore`, sin cookies de Identity). Las reglas puras (cambio de zona horaria, preferencias) están en `Domain/Accounts` y tienen pruebas unitarias. Los controladores solo traducen HTTP.
  - JWT HS256 de 10 min con `sub`, `jti` y `role`; sin email ni nombre. Clave `Auth:Jwt:SigningKey` (Base64, ≥ 32 bytes) por variable de entorno; si falta, en Development/Testing se genera una efímera y en producción el arranque falla.
  - Refresh token: 32 bytes aleatorios, se guarda solo su SHA-256, 30 días, por familias. La rotación es un `UPDATE … WHERE revoked_at IS NULL` atómico, así que de N peticiones simultáneas con el mismo token solo una rota. Si se presenta un token ya rotado hace **más de 30 s**, se considera robo y se revoca toda la familia; si hace menos, se trata como una carrera entre pestañas (401 sin revocar). En el cliente, además, el refresh es de uno en uno: una sola promesa por pestaña y Web Locks entre pestañas.
  - Cookie `mb_refresh` con `Path=/api/v1/auth`; `/auth/refresh` y `/auth/logout` exigen `X-CSRF: 1`. Sin cookie, `/auth/refresh` responde 204 (no hay sesión que recuperar) para que las páginas públicas no registren errores.
  - El cambio de contraseña está en `/auth/change-password` (no en `/me`) para que llegue la cookie y se conserve la sesión actual mientras se cierran las demás.
  - `IdentitySchemaVersion` fijada en `Version1` (sin passkeys), que coincide con la migración de M1.
- **Alternativas:** JWT RS256 (útil si hubiera varios emisores; hoy no); refresh en `localStorage` (descartado, expuesto a XSS); revocar la familia ante cualquier reutilización sin margen (cerraba la sesión al abrir dos pestañas a la vez).
- **Consecuencias:** un atacante que reutilice un token robado en los 30 s siguientes a su rotación no dispara la revocación, aunque tampoco obtiene sesión (recibe 401). La rotación de la clave JWT invalida todos los access tokens (10 min como máximo); los refresh tokens no dependen de ella.

## ADR-022 — Correo saliente: cola en memoria con reintentos, SMTP con MailKit y Mailpit en desarrollo
**Estado:** Aceptada · 2026-12-15 (M3)
- **Contexto:** el registro y la recuperación de contraseña no deben revelar si un email existe. Enviar el correo dentro de la petición haría que el tiempo de respuesta lo delatara, y un fallo de SMTP devolvería un 500.
- **Decisión:** los casos de uso encolan el mensaje en un `Channel` acotado (1000) y un `BackgroundService` lo envía por SMTP con MailKit, con 3 reintentos (2 s, 10 s, 30 s). Plantillas en español, texto plano + HTML. En desarrollo y en las E2E, Mailpit captura todo (`deploy/docker-compose.mailpit.yml`, `deploy/docker-compose.dev.yml`). Las claves de Data Protection (firman los enlaces de verificación y restablecimiento) se guardan en PostgreSQL (`app.data_protection_keys`), para que los enlaces sigan valiendo tras reinicios o con varias instancias.
- **Alternativas:** outbox persistente en BD con un job de Quartz (más robusto, pero Quartz llega en M5); proveedor transaccional por API (dependencia externa innecesaria por ahora).
- **Consecuencias:** si la API se reinicia con correos en cola, esos correos se pierden; el usuario puede pedir otro enlace. Se revisará al llegar Quartz (M5) para pasarlo a una outbox persistente. Las claves de Data Protection no están cifradas en reposo (dependen de la protección de la BD); pendiente de revisar en M9.

