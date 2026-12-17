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
- **Consecuencias:** si la API se reinicia con correos en cola, esos correos se pierden; el usuario puede pedir otro enlace. Se revisará al llegar Quartz (M5) para pasarlo a una outbox persistente. Las claves de Data Protection no estaban cifradas en reposo; desde M9 se cifran con certificado (ADR-032).

## ADR-023 — Temporizador de lectura: bloqueo de fila, relevo por pestaña y pausa con `fetch keepalive`
**Estado:** Aceptada · 2026-12-15 (M4)
- **Contexto:** ARCHITECTURE §6 dejaba abiertas la estrategia de concurrencia (`xmin` o `FOR UPDATE`), cuándo empieza a contar el reloj, qué pasa al cambiar de artículo en la misma pestaña y cómo pausar al cerrar la página si el access token solo vive en memoria.
- **Decisión:**
  - **Bloqueo pesimista, sin reintentos.** Cada apertura, latido o pausa es una transacción: `INSERT … ON CONFLICT DO NOTHING` crea la fila de `daily_usage` y `SELECT … FOR UPDATE` la bloquea (SQL escrito a mano con `FromSql`, sin operadores LINQ encima). Latido y pausa bloquean antes la fila de la sesión; el orden es siempre sesión → uso, así que no hay interbloqueos. `daily_usage` y `reading_sessions` no usan `xmin`.
  - **Crédito.** `credit = gap ≤ 25 s ? min(gap, 20 s) : 0`, en segundos enteros. La fracción no cobrada se conserva: `LastCreditedAt` avanza solo los segundos abonados. El abono se recorta a lo que queda y al llegar a 600 s se fija `ExhaustedAt`.
  - **Anclaje al abrir.** Abrir una sesión ancla el reloj si no hay otra sesión viva, así que el primer latido (15 s después) ya cobra. Abrir sesiones en bucle no reinicia el ancla de una lectura en curso.
  - **Sesión activa.** Mientras la sesión activa está viva (latido hace ≤ 25 s), las demás reciben `activeElsewhere` y no cobran. Un latido con `takeOver` («Leer aquí») toma el relevo. Si la sesión activa deja de latir, el siguiente latido de otra sesión la sustituye sin pedirlo. Abrir otro artículo **desde la misma pestaña** (mismo `clientInstanceId`, aleatorio y solo en memoria) hereda el relevo y cobra el tramo leído hasta ese momento.
  - **Pausa.** Solo pausa la sesión activa: abona hasta ese instante y suelta el ancla. Al ocultar o cerrar la página el cliente envía la pausa con `fetch(…, {keepalive: true})` y la cabecera `Authorization`; `sendBeacon` no admite cabeceras y no hay cookie de acceso. Si la pausa se pierde, el servidor deja de cobrar en cuanto faltan latidos.
  - **Secuencia.** Un `sequence` repetido o menor se ignora y devuelve el estado actual.
  - **Reloj de la app en el JWT.** La validación de vida del access token usa el `TimeProvider` de la aplicación (delegado `LifetimeValidator`; la versión 8.19 de IdentityModel no tiene `TokenValidationParameters.TimeProvider`). Así las pruebas que mueven el reloj también caducan tokens.
- **Alternativas:** concurrencia optimista con `xmin` y 3 reintentos (más código y fallos visibles con 50 latidos simultáneos); `sendBeacon` con el token en la URL o en una cookie (lo expone o rompe la regla de «token solo en memoria»); que el primer latido solo ancle (los primeros 15 s de cada lectura no contarían).
- **Consecuencias:** las operaciones de un mismo usuario se serializan en la fila de `daily_usage`, que es justo lo que se quiere; entre usuarios no hay contención. Las pruebas de concurrencia (50 latidos en paralelo) pasan sin reintentos. Leer en dos pestañas a la vez no suma tiempo; la segunda queda en espera con «Leer aquí».

## ADR-024 — Modelo de contenido de M4 y edición de demostración
**Estado:** Aceptada · 2026-12-15 (M4)
- **Contexto:** M4 necesita artículos y ediciones reales en la base de datos antes de que exista el pipeline de M5, sin romper la regla de que nada se publica sin fuentes ni sin pasar por `ArticleWorkflow`.
- **Decisión:**
  - Los enums se guardan como texto con `CHECK` generado desde el enum (`EnumCheck.Sql<T>`), igual que en M3.
  - Las listas cortas que no se consultan por separado (`key_facts`, `options`) son `text[]` y no `jsonb`.
  - `article_sources` guarda la cita completa (editor, título, URL https, fecha de consulta, rol) hasta que M5 añada `source_items`. Un artículo `News` exige una fuente `Primary`.
  - `daily_editions.number` es un correlativo único («Edición nº N»). `reading_sessions.usage_date` fija el día de uso de cada sesión, para la pantalla de cierre.
  - **Edición de demostración:** 6 artículos escritos a mano en `Seed/dev-edition.json`, con fuentes reales. El comando `--seed-dev-edition` los lleva por el workflow (Processing → PendingReview → Approved, nota «Semilla de desarrollo») y publica la edición con `EditionPublisher`. La API lo rechaza en Production (código 2). En Docker solo lo ejecuta el migrador del overlay de desarrollo y E2E (`docker-compose.mailpit.yml`, con `ASPNETCORE_ENVIRONMENT=Staging`).
- **Alternativas:** `jsonb` para listas (sin ventaja mientras no se consulten); sembrar con una migración (prohibido: los seeds de prueba no van en migraciones, TESTING §4).
- **Consecuencias:** la portada y el temporizador se prueban de extremo a extremo antes de M5. Los textos de demostración no son contenido generado y no deben llegar a producción, cosa que garantiza la comprobación de entorno. M5 sustituirá la cita en línea por la relación con `source_items`.


## ADR-025 — Pipeline en clúster: Quartz con JobStore PostgreSQL y registro de ejecuciones como cerrojo de idempotencia
**Estado:** Aceptada · 2026-12-15 (M5)
- **Contexto:** los jobs del pipeline deben poder correr en varios Workers sin ejecutarse dos veces, sobrevivir a la caída de un nodo y aceptar disparos manuales desde la administración sin que la API ejecute nada pesado ni llame a la IA.
- **Decisión:**
  - Quartz.NET 4 con `AdoJobStore` en PostgreSQL, en clúster: mismo `InstanceName`, `InstanceId` generado, check-in cada 10 s, `[DisallowConcurrentExecution]` en los jobs y misfire `FireAndProceed`. Las tablas `quartz.qrtz_*` se generan con `Quartz.EntityFrameworkCore` dentro de la migración de EF (son idénticas al script oficial) y los schedulers arrancan con `SchemaProvisioning.Validate`.
  - **Doble cerrojo.** Quartz evita que dos nodos tomen el mismo disparo. `content_generation_runs` evita que un mismo trabajo se haga dos veces aunque llegue repetido: UNIQUE(`kind`, `idempotency_key`) e `INSERT … ON CONFLICT DO NOTHING` al empezar. Las claves son `schedule:{trigger}:{disparo UTC}` y `manual:{Idempotency-Key}`. Una fila `Running` de más de 120 min se da por abandonada (`Failed`) antes de cada arranque.
  - La API registra Quartz con el mismo JobStore pero **no arranca el scheduler**: `IJobScheduler` solo encola el disparo (`TriggerJob` con una `TriggerKey` derivada de la clave de idempotencia; si ya existe, `accepted: false`). Si el job aún no está en el JobStore (ningún Worker ha arrancado), responde 503 `scheduler-not-ready`.
  - Quartz usa `TimeProvider.System` aunque la aplicación inyecte otro reloj: el reloj editorial de las pruebas no debe mover los disparos.
  - Modelo: `source_items.cluster_id` en lugar de `story_cluster_items` (un item está en un cluster como mucho). `canonical_url` con índice **no único**: dos efemérides distintas pueden citar la misma página, y en los feeds la deduplicación por URL se hace en la aplicación. Se descarta `scheduled_job_executions`, porque su papel lo cubren `content_generation_runs` y `quartz.qrtz_fired_triggers`.
  - `audit_logs` es append-only por **trigger** (`BEFORE UPDATE OR DELETE OR TRUNCATE` ⇒ `insufficient_privilege`). Protege incluso frente al rol propietario de la aplicación, que es el que usa hoy el stack.
- **Alternativas:** Hangfire (otro almacenamiento y otra semántica de reintentos; el stack de ADR-001 y el Worker de ADR-002 ya son Quartz); `advisory locks` propios (reimplementan lo que Quartz ya hace en clúster); confiar solo en Quartz (un disparo recuperado o un doble clic podrían repetir trabajo); permisos de rol en lugar de trigger (exigen separar el rol de migración del de ejecución, que se hará en el endurecimiento de M9 y es compatible con el trigger).
- **Consecuencias:** con dos Workers no se repite ningún disparo y el job exclusivo nunca se solapa. Lo comprueba una prueba que **falla si se quita la configuración de clúster** (concurrencia 2) y que se validó también en Docker con `--scale worker=2` y la caída de un nodo. La purga de `audit_logs` (RGPD: anonimizar el actor al borrar una cuenta) necesitará una función `SECURITY DEFINER` específica cuando se implemente.

## ADR-026 — Fuentes de M5: conectores oficiales, licencia en el modelo y efemérides solo como metadatos
**Estado:** Aceptada · 2026-12-15 (M5). El origen de las efemérides y la tercera fuente A se revisan en ADR-027.
- **Contexto:** el propietario eligió para M5 fuentes institucionales de nivel A por RSS oficial (Comisión Europea, Eurostat, data.europa.eu) y un conector de efemérides con APIs oficiales que alimente `topic_backlog`, con Wikipedia y Wikidata registradas pero deshabilitadas hasta verificar su licencia.
- **Decisión:**
  - Dos conectores: `Feed` (RSS/Atom) y `WikimediaOnThisDay` (API de Wikimedia, `selected` por día). No hay scraping ni lectura de HTML.
  - La licencia es un dato: `license_type`, URL, nota, quién y cuándo. Habilitar exige licencia verificada, y lo comprueban el dominio y un `CHECK` en BD. El seed registra EC y Eurostat (CC BY 4.0, verificadas el 2026-12-15) y Wikimedia `Unverified` y deshabilitada.
  - data.europa.eu no tiene feed RSS/Atom oficial (todas las URL candidatas dan 404): **no se registra**. La tercera fuente la decide el propietario; candidata probada: Our World in Data (Atom, CC BY).
  - Efemérides: `MetadataOnly`. Se guardan el texto breve del hecho, el año y las páginas de referencia, nunca el `extract` CC BY-SA. Cada hecho propone un tema `Ephemeris` que un editor revisará; no es contenido publicable por sí mismo.
  - `User-Agent` con URL de contacto https obligatoria (`INGESTION_CONTACT_URL`): la exige la política de la API de Wikimedia y es buena práctica con cualquier fuente.
- **Alternativas:** raspar el catálogo de data.europa.eu (prohibido por `CLAUDE.md`); usar su API SPARQL o de búsqueda como «feed» (no es un canal de novedades y no hay garantía de estabilidad); guardar el extracto de Wikipedia con atribución CC BY-SA (obligaría a licenciar igual lo derivado).
- **Consecuencias:** hoy hay dos fuentes de nivel A habilitadas. El criterio «≥ 3 fuentes» de M5 queda pendiente de la decisión del propietario. El feed «en español» de la Comisión trae en inglés los textos no traducidos, y Eurostat solo publica en inglés: la redacción de M6 debe partir de fuentes en inglés.

## ADR-027 — Wikidata (CC0) como tercera fuente A y origen de las efemérides
**Estado:** Aceptada · 2026-12-16 (M5)
- **Contexto:** faltaba la tercera fuente A del criterio de M5. El propietario aclaró que la fuente de verdad no tiene que ser una novedad: un hecho del pasado vale si enriquece al lector (`PRODUCT.md` §6 bis). Las efemérides de Wikipedia se basan en texto CC BY-SA, que obligaría a licenciar igual lo derivado, y por eso seguían deshabilitadas.
- **Decisión:**
  - Nuevo conector `WikidataOnThisDay` contra el servicio de consultas SPARQL oficial **v2** (`query-next.wikidata.org`, QLever). v1 (`query.wikidata.org`) estará disponible hasta junio de 2027 y puede degradarse desde febrero de 2027, así que se empieza en v2. La consulta usa solo SPARQL 1.1 estándar (sin `wikibase:label`, que es una extensión).
  - Licencia: los datos estructurados de Wikidata son CC0 ([Wikidata:Copyright](https://www.wikidata.org/wiki/Wikidata:Copyright), leído el 2026-12-16). Se registra `Cc0`, `FullTextAllowed`, nivel 1, verificada y habilitada en el seed (migración `WikidataEphemerides`). Solo se guardan etiqueta, descripción, fecha, número de Wikipedias y enlaces; el artículo de Wikipedia es solo una referencia y no se lee.
  - Consulta por día con dos cupos: hechos con fecha exacta (P585; 30 con ≥ 15 Wikipedias) y nacimientos (P569; 20 con ≥ 60 Wikipedias), con artículo en la Wikipedia del idioma de la fuente. Se descartan los descubrimientos (P575): en la prueba real eran casi todos asteroides.
  - Solo fechas con precisión de día en **calendario gregoriano**: Wikidata normaliza las fechas julianas al gregoriano y la efeméride caería en un día que no es el que se conmemora.
  - El idioma de la fuente se valida antes de entrar en la consulta, y el endpoint no admite consulta propia.
  - La fuente de Wikimedia sigue registrada y deshabilitada, ahora con el motivo «sustituida por Wikidata».
- **Alternativas:** Our World in Data (CC BY, en inglés y más de actualidad que de efemérides; queda como candidata para la sección de fondo); verificar y habilitar Wikipedia (CC BY-SA); Europeana o datos.bne.es (metadatos CC0 declarados, sin verificar; posibles más adelante).
- **Consecuencias:**
  - El criterio «≥ 3 fuentes A» se cumple con EC, Eurostat y Wikidata.
  - El servicio de consultas responde 403 a un User-Agent sin contacto real, así que `INGESTION_CONTACT_URL` debe ser una URL de contacto de verdad.
  - Un hecho con fecha registrada en calendario juliano no aparece en ningún día: se prefiere perderlo a fecharlo mal.
  - Entre los resultados hay temas que no encajan con la línea editorial (sucesos violentos, finales deportivas, páginas «Anexo:»). Filtrarlos es triaje editorial de M6 y M7, no de la ingesta.
  - La mezcla diaria (actualidad, efeméride y fondo) se cierra en M6.

## ADR-028 — Pipeline de IA: triaje, generación con verificación por citas y evaluación determinista
**Estado:** Aceptada · 2026-12-16 (M6)
- **Contexto:** M6 debía convertir las historias y temas de M5 en artículos trazables:
  - sin publicar nada sin fuentes ni con afirmaciones clave sin respaldo;
  - con el gasto acotado;
  - con la IA solo en el Worker;
  - con un modelo por defecto `claude-opus-5-5` configurable por operación.
- **Decisión:**
  - **Tres jobs** (`TriageJob`, `GenerateArticlesJob`, `EvaluateArticlesJob`) sobre el mismo `PipelineRunner` de ADR-025: idempotencia, clúster y registro de ejecuciones.
  - **Una abstracción de transporte** (`IAIProvider`: JSON con esquema y texto con citas) en lugar de tres interfaces por responsabilidad. Las responsabilidades son los tres servicios del pipeline, sin una segunda implementación que justificara las interfaces.
  - **Anthropic por el endpoint beta de Messages** del SDK oficial (13.21.0), por dos motivos:
    - **los *fallbacks* de rechazo del servidor**, activados por defecto (`server-side-fallback-2026-07-01`, `fallbacks: "default"`), que se desactivan con `AI:Anthropic:UseRefusalFallbacks=false`;
    - documentos con citas y `output_config` en la misma superficie.
  - Esfuerzo explícito por operación: `low` en el triaje, `high` en la redacción y `medium` en el resto (el defecto de Opus 5.5 es `medium`).
  - **Generación en tres llamadas:** hechos (estructurada), redacción (estructurada, solo con esos hechos) y verificación (documentos con citas). Citas y salida estructurada no se pueden combinar en una llamada. Una cita solo cuenta como evidencia si su pasaje está literalmente en el documento.
  - **Validación doble:** el esquema JSON estricto en la API, y además `AiOutputRules` en el código (longitudes del dominio, rangos e ids existentes), porque el formato no admite restricciones numéricas ni de longitud. Si no se cumplen, hay un reintento con el problema indicado y después el candidato se descarta.
  - **Presupuesto como decorador** (`BudgetGuardedAIProvider`) sobre cualquier proveedor, con un registro de uso que guarda en su propio contexto de BD. Así cada llamada queda registrada aunque el pipeline no llegue a guardar. Hay límites diario, mensual, por ejecución y de artículos por día.
  - **La decisión de calidad es determinista** (`QualityScoring`, en el dominio). La IA solo aporta cinco valoraciones; las puertas y la trazabilidad se miden en código. El estado se cambia siempre con `ArticleWorkflow`, que añade su propia puerta: ninguna afirmación clave sin respaldo en `Approve`/`Publish`.
  - **Calibración:** `AutoApprove=false` por defecto (todo a revisión humana) y `News` nunca se aprueba sola.
  - Tiempo de lectura por tipo, para que una edición de 6–8 piezas quepa en 600 s:

    | Tipo | Segundos |
    |---|---|
    | `News` | 60–240 |
    | `Explainer` | 90–300 |
    | `Brief` | 20–90 |

  - **Mezcla diaria**, que cierra ADR-027: una pieza de actualidad, una efeméride (que se cumple en los dos días siguientes) y una de fondo por ejecución, con 4 artículos al día como máximo.
- **Alternativas descartadas:**
  - Endpoint GA sin *fallbacks*: un rechazo deja la pieza sin generar.
  - Una sola llamada de redacción con citas: sin salida estructurada habría que interpretar texto libre.
  - Que la IA decida aprobar: no es explicable ni auditable.
  - Message Batches desde el principio: el 50 % más barato, pero sin medir antes la versión síncrona. Queda para M8.
  - Prompt caching: los prompts de sistema están por debajo del mínimo cacheable.
- **Consecuencias:**
  - Coste por artículo de unas 4 llamadas de Opus 5.5. Con los límites por defecto (5 USD/día, 4 artículos), el presupuesto sobra. Se medirá con la ejecución real controlada.
  - Los dossiers son breves (extractos de RSS y etiquetas de Wikidata, sin scraping), así que habrá artículos cortos y afirmaciones que van a revisión. Enriquecer los dossiers con fuentes licenciadas es la mejora de calidad prioritaria.
  - Un tema sin entrada de fuente no se genera: no hay documentos que citar.
  - El presupuesto se cuenta en días UTC, no en horario editorial.
  - Una llamada en curso puede rebasar el límite como mucho en su propio coste.
  - No hay cortacircuitos entre ejecuciones; cada ejecución se detiene ante el primer fallo transitorio.

## ADR-029 — Ediciones automáticas, respaldo y mesa de redacción
**Estado:** Aceptada · 2026-12-16 (M7). Los valores de composición son una decisión de producto que el propietario puede cambiar en `/admin/settings`.
- **Contexto:** M7 debía preparar y publicar cada día una edición única, sin duplicados aunque coincidan jobs y editores, con una alternativa cuando falta contenido, y dar a la redacción un panel para revisar, componer, publicar y ajustar con auditoría.
- **Decisión:**
  - **Composición determinista en el dominio** (`EditionComposer`): efemérides del día, después `News` frescas por calidad y después la reserva educativa (`Explainer` aprobados, por orden de llegada). Límites por defecto alineados con ADR-013: 4–6 piezas (3 para una reducida), 2 por categoría, 2 `News`, 1 `Brief`, 720 s, `News` de ≤ 48 h. Cada pieza y cada exclusión guarda su motivo en `selection_rationale`.
  - **Caducidad antes de componer:** las `News` de más de 48 h y las efemérides pasadas se archivan por `ArticleWorkflow`.
  - **Un único cerrojo global** (`pg_advisory_xact_lock(7400017)`) para toda escritura de ediciones (preparar, componer, publicar), por job o por API. Junto al índice único parcial de «una sola publicada», dos publicaciones simultáneas acaban en una publicada y otra `AlreadyPublished`.
  - **Respaldo:** con menos piezas que el mínimo reducido no se crea edición; sigue vigente la anterior, la ejecución queda `Skipped` («Fallback») y el resumen de administración lo avisa. El job de las 00:00 prepara en el momento si el de las 21:00 no lo hizo.
  - **Desde la administración** solo se publica la edición de hoy; una reducida necesita confirmación explícita. La composición manual exige una única `lead` en primera posición.
  - **Ajustes versionados** en `editorial_settings` (fila `editorial`) con concurrencia optimista: una versión vieja es un 409. Los servicios del pipeline leen los ajustes en cada ejecución, de modo que un cambio se aplica sin reiniciar.
  - **Bloqueo administrativo de usuarios** (`blocked_at`) separado del bloqueo temporal por intentos de Identity: no caduca, revoca las sesiones y se audita.
  - **JSON persistido con enums en texto camelCase**, igual que la API.
  - **Panel Angular en carga diferida:** estilos y guard de rol en el chunk de `/admin`, para que el lector no descargue la mesa de redacción. Aun así, el bundle inicial crece a 350,52 kB y el aviso de presupuesto sube a 360 kB (decisión del propietario; el error sigue en 500 kB).
- **Alternativas descartadas:**
  - Cerrojo por fecha: no cubre publicar hoy mientras se prepara mañana, que también archiva.
  - Publicar una edición con contenido sin revisar para no dejar el día vacío: contradice la regla de puertas.
  - Panel con una librería de componentes: prohibido por CLAUDE.md.
- **Consecuencias:**
  - Con la aprobación automática desactivada (ADR-028), las ediciones dependen de que un editor apruebe a tiempo. El resumen avisa si la reserva baja de 10 o si a las 21:00 no hay edición para mañana.
  - El cerrojo global serializa todas las escrituras de ediciones; con este volumen (pocas por día) no es un coste.
  - Quedan fuera de M7: CRUD de categorías, regeneración de artículos y gestión de fuentes desde el panel (la página de fuentes es de solo lectura).

## ADR-030 — Archivo, búsqueda en español, IA guionizada para la E2E y presupuesto de rendimiento
**Estado:** Aceptada · 2026-12-17 (M8). El propietario eligió el proveedor guionizado solo fuera de producción para el flujo 13.
- **Contexto:** M8 debía abrir el archivo con la política de ADR-005, añadir búsqueda de texto completo en español, cerrar la accesibilidad y el diseño adaptable de todas las pantallas, cumplir el presupuesto de rendimiento y cubrir los 13 flujos E2E. El flujo 13 (generación y publicación) necesitaba IA en el stack completo sin red ni coste.
- **Decisión:**
  - **Política del archivo en los ajustes editoriales** (`archive.readingPolicy`: `sharedDailyBudget` | `unlimited`): editable por un Admin, versionada y auditada como el resto de ajustes. Por defecto se toma de `Archive:ReadingPolicy`, que a su vez vale `SharedDailyBudget`.
    - Con `sharedDailyBudget`, leer el archivo abre sesiones de tipo `Archive` que descuentan del mismo `daily_usage`. Agotado el tiempo, la respuesta es el mismo 403 `daily-limit-reached`.
    - Con `unlimited`, el artículo del archivo no abre sesión ni reloj (`metered: false`). El cuestionario se puede contestar sin historial previo.
  - **El archivo solo contiene ediciones que ya no están vigentes** (`Archived` con `published_at`). La edición de hoy se lee siempre por `/editions/current`.
  - **Búsqueda con PostgreSQL**, sin servicios externos:
    - Configuración `app.es_unaccent` (Snowball español con `unaccent`).
    - Columna generada `articles.search_vector` con pesos A (titular), B (subtítulo y resumen) y C (contexto y cuerpo), e índice GIN.
    - Consulta con `websearch_to_tsquery` y orden por `ts_rank_cd`.
    - La columna no está mapeada en EF y se consulta con SQL parametrizado.
    - Solo busca piezas publicadas (vigentes o archivadas) y nunca devuelve cuerpos.
    - Límite de 30 búsquedas por minuto y usuario.
  - **Proveedor `Scripted`** (`ScriptedAIProvider`): respuestas deterministas, válidas contra los mismos esquemas, coste cero y sin red.
    - Solo se usa en desarrollo y E2E. `AI:Provider=Scripted` en Production falla al arrancar (validación de opciones).
    - El falso de las pruebas de integración delega en él.
  - **Semillas de desarrollo** con `--seed-dev-pipeline`, rechazadas en Production:
    - Una fuente con licencia verificada pero deshabilitada (la ingesta nunca la descarga).
    - Cuatro efemérides de hoy con su extracto.
    - Opcionalmente, un Admin verificado (`DevSeed:AdminEmail` y `DevSeed:AdminPassword`).
    - `DevSeed:EditionDaysAgo` fecha la edición de demostración en el pasado. Todo se activa con `deploy/docker-compose.e2e.yml`.
  - **Disparo manual desde «Ejecuciones»** para Admin, con clave de idempotencia por clic: el flujo 13 se recorre entero por la interfaz.
  - **Rendimiento:**
    - Solo se precarga la tipografía principal (Newsreader), no Inter.
    - `readingAvailableGuard` espera a que la sesión esté restaurada antes de pedir el estado: antes, en carga en frío, iba sin token, recibía 401 y dejaba pasar.
    - Mientras espera, el guard adelanta el código de la ruta y, si queda tiempo, sus datos.
    - Se mide en Playwright con «Slow 4G» y CPU 4× en un proyecto aparte que se ejecuta al final.
- **Alternativas descartadas:**
  - Política fija en configuración: obliga a redesplegar para un cambio de producto.
  - Búsqueda en un motor externo (Elasticsearch, Meilisearch): otro servicio que operar para un volumen pequeño.
  - Mapear `search_vector` en EF: el modelo arrastraría un tipo de PostgreSQL que solo usa una consulta.
  - Llamar a la API real de Anthropic en CI: coste, secretos en CI y resultados no deterministas.
  - Disparar los jobs desde la prueba por API: el flujo 13 pide la administración real.
  - Subir el aviso del bundle o empaquetar las rutas de lectura en el inicial: el presupuesto se cumple sin ello.
- **Consecuencias:**
  - Un cambio de política se aplica en la siguiente petición; las sesiones abiertas terminan con la regla con la que se abrieron.
  - El idioma de búsqueda es solo español; los textos en otros idiomas se buscan sin raíces correctas.
  - La E2E del pipeline necesita un stack recién creado (consume las efemérides y publica la edición de hoy).
  - El LCP de `/hoy` queda en unos 2,3–2,4 s con el perfil estricto: poco margen. Bajar más requiere subconjuntos de fuentes o precargar las dependencias de los chunks diferidos.

## ADR-031 — Rol de base de datos de ejecución, separado del propietario
**Estado:** Aceptada · 2026-12-17 (M9)
- **Contexto:**
  - API y Worker conectaban con el propietario del esquema, que podía alterar tablas, desactivar el trigger append-only de `audit_logs` y borrar el historial de migraciones.
  - Una inyección SQL o un fallo de código tendría todo ese poder.
- **Decisión:**
  - Solo el `migrator` usa el propietario (`POSTGRES_USER`). Tras migrar, `DatabaseRoles.EnsureRuntimeRoleAsync` crea o actualiza el rol de ejecución (`POSTGRES_APP_USER`, `merienel_app` por defecto).
  - Ese rol es `LOGIN` sin superusuario, sin `CREATEDB`, sin `CREATEROLE` y sin `BYPASSRLS`.
  - Tiene `SELECT/INSERT/UPDATE/DELETE` en las tablas y `USAGE/SELECT` en las secuencias de `app`, `identity` y `quartz`. No tiene `CREATE` ni `TEMPORARY`.
  - En `audit_logs` solo puede `SELECT` e `INSERT`; el historial de migraciones solo lo lee.
  - La operación es idempotente y rota la contraseña en cada despliegue; se niega a usar el propietario o una contraseña de menos de 16 caracteres.
  - Las copias se hacen con `--no-owner --no-acl`: al restaurar, el migrador vuelve a conceder los permisos.
- **Alternativas descartadas:**
  - Un script SQL en `docker-entrypoint-initdb.d`: solo corre con el volumen vacío y no sigue las tablas nuevas.
  - `ALTER DEFAULT PRIVILEGES`: no cubre tablas ya creadas ni la revocación selectiva de la auditoría.
  - Seguir con el propietario y confiar en el trigger: el propietario puede desactivarlo.
- **Consecuencias:**
  - Cada migración nueva queda cubierta en el siguiente despliegue, porque el migrador vuelve a conceder sobre todas las tablas.
  - `DatabaseRoleTests` prueba 11 sentencias denegadas.
  - Un `.env` existente necesita `POSTGRES_APP_PASSWORD` (`init-env.sh`).

## ADR-032 — Claves de Data Protection cifradas con certificado
**Estado:** Aceptada · 2026-12-17 (M9)
- **Contexto:**
  - Las claves de Data Protection firman los tokens de verificación de correo y de restablecimiento de contraseña.
  - Se guardaban en claro en `data_protection_keys`: con una copia de la base se podían falsificar enlaces de restablecimiento.
- **Decisión:**
  - Certificado RSA 3072 autofirmado, en el entorno como PFX en Base64 con contraseña (`DATA_PROTECTION_CERT_BASE64` y `_PASSWORD`). `init-env.sh` lo genera.
  - `ProtectKeysWithCertificate` con el actual y `UnprotectKeysWithAnyCertificate` con el actual y, si hay, el anterior (`DATA_PROTECTION_PREVIOUS_CERT_*`): así se rota sin invalidar tokens.
  - En producción el overlay exige el certificado y `DataProtection:RequireKeyEncryption=true`. Sin él la API no arranca.
  - Un Base64 inválido o un certificado que no sea RSA o no tenga clave privada se rechazan al arrancar.
- **Alternativas descartadas:**
  - Claves en un volumen de ficheros: otro volumen que respaldar, y seguirían en claro.
  - Azure Key Vault o similar: dependencia de un proveedor para un despliegue en servidor propio.
  - Docker secrets en ficheros: Compose sin Swarm los monta igual desde el host. La variable de entorno es más simple y está al mismo nivel que la clave JWT.
- **Consecuencias:**
  - Una copia de la base sola ya no basta para falsificar tokens.
  - Perder el certificado solo invalida los enlaces de correo pendientes; hay que guardarlo con el `.env`.
  - Probado en `DataProtectionKeyTests` y en el stack.

## ADR-033 — Despliegue de producción: overlay de Compose, Caddy con TLS, copias verificadas y contenedores endurecidos
**Estado:** Aceptada · 2026-12-17 (M9)
- **Contexto:** el brief exige poder desplegar en un servidor propio, con TLS, copias, logs con retención y una revisión de seguridad.
- **Decisión:**
  - **Compose:** `docker-compose.yml` es la base para todos los entornos. `docker-compose.prod.yml` añade:
    - Production y certificado de Data Protection obligatorio.
    - Límites de memoria.
    - `SITE_ADDRESS` y `ACME_EMAIL` obligatorios.
    - Puertos 80, 443 y 443/udp.
  - **TLS:** Caddy obtiene y renueva el certificado (Let's Encrypt, ACME). Las opciones globales entran por `{$CADDY_GLOBAL_OPTIONS}`, vacías fuera de producción.
  - **Copias:** el servicio `backup` (misma imagen que PostgreSQL, UID 70) hace un `pg_dump` diario con SHA-256 y retención, y prueba cada copia restaurándola en una base temporal. `restore.sh` restaura con confirmación. `test-backup-restore.sh` prueba la recuperación completa en CI.
  - **Endurecimiento:**
    - `read_only`, `tmpfs /tmp`, `cap_drop: ALL` y `no-new-privileges` en todos los servicios menos PostgreSQL, que solo lleva `no-new-privileges`. Caddy recupera `NET_BIND_SERVICE`.
    - Comprobaciones de salud en todos los servicios. La del Worker es un latido en fichero: el scheduler está en marcha y la base responde.
  - **Logs:** `json-file` con 10 MB × 5 por contenedor.
  - **Escaneo:** Trivy fijado por digest en CI.
- **Alternativas descartadas:**
  - Kubernetes o Swarm: demasiado para un servidor.
  - Nginx con certbot: dos piezas que coordinar para lo que Caddy hace solo.
  - Copias con una imagen de terceros: otra dependencia; `pg_dump` y `sh` bastan.
  - Endpoint HTTP de salud en el Worker: abriría un puerto solo para eso.
- **Consecuencias:**
  - La E2E de CI desactiva los disparos programados del Worker. Si no, la agrupación de las :15 podía convertir la semilla en noticias, que nunca se aprueban solas, según la hora a la que corriera la prueba.
  - Las copias externas y cifradas son responsabilidad del propietario (`OPERATIONS.md` §5).
  - Caddy sigue corriendo como root dentro del contenedor, sin capacidades (riesgo A3 de `SECURITY_REVIEW.md`). *Resuelto en M10 (ADR-037).*

## ADR-034 — Anonimizar la auditoría al borrar una cuenta sin romper el append-only
**Estado:** Aceptada · 2026-12-17 (M10)
- **Contexto:** el borrado de cuenta (RGPD) dejaba en `audit_logs` el id del usuario, su IP y, en las filas sobre su cuenta, datos como el motivo de un bloqueo. La tabla es append-only por trigger (ADR-025) y el rol de ejecución no tiene `UPDATE` (ADR-031). Hallazgo A2 de `SECURITY_REVIEW.md`.
- **Decisión:**
  - Función `app.anonymize_audit_subject(uuid)`, `SECURITY DEFINER` con `search_path` fijo y `EXECUTE` revocado a `PUBLIC`; el migrador la concede al rol de ejecución.
  - La función activa la variable de sesión `merienel.audit_anonymize` y hace dos `UPDATE`: en las filas en las que actuó el usuario, `actor_id` e `ip` a NULL (se conservan acción, rol y fecha); en las filas sobre su cuenta, `entity_id` pasa a `anonimizado` y `before`/`after` a NULL.
  - El trigger de sentencia solo deja pasar un `UPDATE` con la variable activa. Un trigger de fila nuevo comprueba que solo cambian esas columnas y a esos valores. `DELETE` y `TRUNCATE` siguen prohibidos.
  - `AccountService.DeleteAccountAsync` anonimiza, borra y deja una fila `account.deleted` (actor `System`, sin datos personales, con el número de filas anonimizadas) en una transacción.
- **Alternativas descartadas:**
  - Borrar las filas del usuario: rompe el append-only y la trazabilidad de lo que hizo un Admin.
  - Seudonimizar con un hash del id: con el id a mano se puede recalcular, así que sigue siendo un dato personal.
  - Dar `UPDATE` al rol de ejecución: cualquier fallo en la aplicación podría reescribir la auditoría.
- **Consecuencias:** activar la variable a mano no da más poder que la función, porque el trigger de fila limita columnas y valores (`AuditAnonymizationTests`, `DatabaseRoleTests`).

## ADR-035 — Verificación en dos pasos (TOTP) obligatoria para la mesa
**Estado:** Aceptada · 2026-12-17 (M10)
- **Contexto:** una contraseña de Editor o Admin robada daba acceso completo a la mesa (hallazgo A1, ASVS V2.8 y V4.3.1).
- **Decisión:**
  - TOTP (RFC 6238) con el proveedor de autenticador de ASP.NET Core Identity y 10 códigos de recuperación de un solo uso. Obligatorio para `Editor` y `Admin`; opcional para lectores.
  - **Sesión verificada:** `refresh_tokens.mfa_verified_at` marca la sesión (la familia) que superó el segundo factor y se hereda en cada rotación. El access token de esa sesión lleva `amr: ["pwd", "mfa"]` (RFC 8176).
  - **Políticas:** `RequireEditor` y `RequireAdmin` exigen el rol y el claim `amr=mfa`. Si solo falta el claim, un `IAuthorizationMiddlewareResultHandler` responde 403 `mfa-required` y Angular lleva al perfil.
  - **Acceso en dos pasos:** con la verificación activa, `/auth/login` devuelve un reto (Data Protection con caducidad de 5 min, ligado al sello de seguridad) en vez de la sesión; `/auth/login/mfa` la completa. Los fallos de código cuentan para el bloqueo por intentos, que no se pone a cero hasta superar los dos pasos.
  - **Antirrepetición:** se guarda el hash de cada código TOTP aceptado durante 5 pasos de 30 s; el mismo código no entra dos veces.
  - **Gestión** en `/auth/mfa` (bajo `/auth` para que llegue la cookie de la sesión actual): configurar, activar (devuelve los códigos y marca la sesión), desactivar (contraseña + código) y renovar códigos. Un Admin puede restablecer el segundo factor de otra cuenta (cierra sus sesiones), nunca el propio.
  - **Cifrado en reposo:** `ProtectedUserStore` cifra con Data Protection los valores de `identity.user_tokens` (secreto, códigos de recuperación y antirrepetición). Una copia de la base sin las claves no sirve para generar códigos.
  - Sin librería de QR: se muestra la clave en grupos y un enlace `otpauth://` que abre la app en el móvil.
- **Alternativas descartadas:**
  - WebAuthn/passkeys: mejor contra el phishing, pero el esquema de Identity está fijado en `Version1` sin passkeys (ADR-021) y exige más trabajo de interfaz. Queda como mejora.
  - Códigos por correo: el correo no es un segundo factor independiente.
  - Pedir el código en cada acción sensible: demasiada fricción para una mesa pequeña; la sesión verificada caduca igualmente a los 30 días.
- **Consecuencias:**
  - Las pruebas de la mesa activan el segundo factor con un TOTP propio (`MfaHelpers`, Node `e2e-fullstack/totp.ts`), comprobado con los vectores del RFC 6238.
  - Una sesión iniciada antes de activar el segundo factor en otro dispositivo no gana acceso a la mesa hasta volver a entrar con código.

## ADR-036 — Modelo de IA configurable de forma global (Opus 5.5 o Haiku 5.5)
**Estado:** Aceptada · 2026-12-17 (M10)
- **Contexto:** la primera versión no tiene presupuesto. La suscripción Pro de claude.ai no sirve para la API. Con Opus 5.5 y 4 piezas al día el gasto ronda los 40 USD/mes; con Haiku 5.5, 1 USD/mes.
- **Decisión:**
  - `AI:Model` (`AI_MODEL` en Compose) fija el modelo de todas las operaciones. `AI:Operations:<Op>:Model` sigue mandando sobre él. Esfuerzo y `max_tokens` se quedan con los valores de cada operación.
  - Precios de Haiku 5.5 incluidos (0,10/0,50 USD por millón; caché 0,01/0,125). El validador sigue exigiendo precio para cualquier modelo configurado.
  - El *fallback* de servidor ante rechazos solo se envía a los modelos que lo admiten (`AiModels.SupportsRefusalFallbacks`). Haiku 5.5 no lo tiene, y enviarlo podía hacer fallar la petición.
  - El valor por defecto sigue siendo `claude-opus-5-5`: pasar a Haiku es decisión del propietario.
- **Alternativas descartadas:**
  - Haiku solo para el triaje: ahorra poco, porque la redacción es la llamada más cara.
  - Un proveedor gratuito o un modelo local: cambiaría la integración y la calidad sin poder medirla.
- **Consecuencias:** la calidad con Haiku está sin medir hasta que se ejecute `LiveAiEvalTests`. La revisión humana sigue siendo obligatoria (`AutoApprove=false`).

## ADR-037 — Caddy sin root y sin capacidades
**Estado:** Aceptada · 2026-12-17 (M10)
- **Contexto:** Caddy corría como root dentro del contenedor, con `NET_BIND_SERVICE` (hallazgo A3).
- **Decisión:**
  - La imagen crea el usuario `caddy` (UID 10001), le da `/data` y `/config` y arranca con `USER caddy`.
  - El servicio `web` ya no añade capacidades: hereda `cap_drop: ALL` y `no-new-privileges`. Abre 80 y 443 con el sysctl `net.ipv4.ip_unprivileged_port_start=0`, que solo afecta al espacio de red de ese contenedor.
  - Se quita el `setcap` del binario: con `no-new-privileges`, las capacidades de fichero no se aplican.
- **Alternativas descartadas:**
  - Escuchar en 8080/8443 y mapear 80/443 en el anfitrión: la redirección automática a HTTPS y la configuración ACME tendrían que conocer los puertos externos.
  - Mantener `NET_BIND_SERVICE` con un usuario sin privilegios: no funciona con `no-new-privileges`, que no se quiere quitar.
- **Consecuencias:**
  - Comprobado en un contenedor aislado: UID 10001, capacidades a cero, sirve en el 80 y escribe en `/data` y `/config`. Sin el sysctl, el arranque falla con `permission denied`.
  - Los volúmenes `caddy_data` y `caddy_config` creados antes de M10 necesitan un `chown` único (`OPERATIONS.md` §6).
