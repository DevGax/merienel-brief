# Changelog

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/).

## [Sin publicar]

### Notas de actualización (M10)
- Variable nueva `AI_MODEL` (por defecto `claude-opus-5-5`). `init-env.sh` no la necesita: tiene valor por defecto.
- Caddy corre ahora sin root: cambia una vez el dueño de los volúmenes `caddy_data` y `caddy_config` existentes (`OPERATIONS.md` §6).
- Migraciones nuevas: `AuditAnonymization` y `SessionMfa`. Las aplica el migrador.
- Editores y Admins tendrán que activar la verificación en dos pasos la próxima vez que entren en la mesa.

### Añadido
- 2026-12-17 — **M10 Preparación del lanzamiento:**
  - Verificación en dos pasos (TOTP y códigos de recuperación), obligatoria para Editor y Admin: segundo paso en el acceso, gestión en el perfil, restablecimiento por un Admin y secretos cifrados (ADR-035).
  - Anonimización de la auditoría al borrar una cuenta, sin romper el append-only (ADR-034).
  - `AI_MODEL`: modelo de IA para todas las operaciones, con precios de Claude Haiku 5.5 para una primera versión de coste mínimo (ADR-036).
  - Purga diaria de `daily_usage` con más de 13 meses.
  - Caddy corre con un usuario sin privilegios y sin ninguna capacidad (ADR-037).
  - Las rutas de la mesa exigen una sesión con segundo factor (403 `mfa-required` si falta).
  - Seguridad: cerrados los hallazgos A1, A2 y A3 de `SECURITY_REVIEW.md`; A4 queda como riesgo aceptado.
- 2026-12-17 — `docs/MANUAL.md`: cómo ejecutar la aplicación (demo completa con IA guionizada, demo de lectura, desarrollo), las pruebas automáticas y 30 pruebas manuales con su resultado esperado.
- 2026-12-17 — **M9 Producción:**
  - Overlay `deploy/docker-compose.prod.yml`: Production, Caddy con TLS automático (`SITE_ADDRESS`, `ACME_EMAIL`), puertos 80/443/443-udp y límites de memoria.
  - Servicio `backup`: `pg_dump` diario con SHA-256, retención y prueba de restauración de cada copia. Además, `restore.sh` y la prueba de recuperación completa `test-backup-restore.sh`, que corre en CI.
  - Rol de base de datos de ejecución `merienel_app`, solo de datos (ADR-031). Claves de Data Protection cifradas con certificado (ADR-032).
  - Contenedores endurecidos (solo lectura, sin capacidades, `no-new-privileges`), latido de salud del Worker y del web (ADR-033), y escaneo de imágenes con Trivy en CI.
  - `deploy/scripts/init-env.sh`, que genera los secretos sin pisar los existentes.
  - `docs/OPERATIONS.md` (despliegue, copias, actualización, rotación de secretos, incidencias) y `docs/SECURITY_REVIEW.md` (OWASP ASVS nivel 2).
- 2026-12-17 — **M8 Archivo, búsqueda y pulido de experiencia:**
  - Archivo de ediciones anteriores con política configurable desde *Ajustes* (presupuesto diario compartido o sin límite), API `/archive/*` y pantallas `/archivo`.
  - Búsqueda de texto completo en español (raíces, sin tildes) con `search_vector` generada e índice GIN, `GET /search` con límite por usuario y pantalla `/buscar`.
  - Proveedor de IA guionizado (solo fuera de producción), semillas de desarrollo del pipeline y botón «Ejecutar ahora»: el flujo 13 se prueba de extremo a extremo en Docker y CI.
  - Matriz E2E de accesibilidad y diseño adaptable (todas las pantallas, 4 anchos, claro y oscuro) y proyecto de rendimiento (LCP < 2,5 s en Slow 4G, JS ≤ 200 kB).
  - Migración `ArchiveAndSearch` y ADR-030.

- 2026-12-16 — **M7 Ediciones diarias y administración editorial:**
  - Jobs `PrepareEditionJob` (21:00) y `PublishEditionJob` (00:00) con composición determinista (`EditionComposer`), motivos de selección guardados, caducidad de noticias y efemérides, reserva educativa, edición reducida y respaldo que mantiene la edición vigente.
  - Cerrojo global de ediciones: publicaciones y preparaciones simultáneas no duplican nada (probado con 8 y 6 a la vez).
  - API de administración: cola y revisión de artículos (decisiones, edición, verificación humana de afirmaciones), ediciones (preparar, componer a mano, publicar), resumen con avisos, estado de la IA, ajustes versionados (409 ante una versión vieja) y usuarios (rol, bloqueo), todo auditado.
  - Panel Angular `/admin` en carga diferida con enlace «Redacción» para editores.
  - Migración `EditorialAdministration` y ADR-029.
- 2026-12-16 — **M6 Pipeline de IA y calidad editorial:**
  - Jobs de triaje, generación y evaluación en el Worker.
  - Proveedor Anthropic (SDK oficial 13.21.0, `claude-opus-5-5`, esfuerzo y `max_tokens` por operación, *fallbacks* de rechazo del servidor activados) tras la abstracción `IAIProvider`.
  - Generación en tres pasos: hechos, redacción y verificación con citas. Afirmaciones y evidencia trazables hasta el pasaje de la fuente (`article_claims`, `claim_evidence`).
  - Evaluación determinista con puertas, puntuación ponderada, legibilidad Fernández-Huerta, anti-copia y rangos de lectura por tipo (`quality_evaluations`).
  - Aprobación automática desactivada durante la calibración, y nunca para `News`.
  - Presupuesto diario, mensual, por ejecución y de artículos por día, con registro de cada llamada (`ai_usage_records`).
  - Prompts versionados por hash.
  - Pruebas con `FakeAIProvider`, y conjunto de evaluación con la API real (`MERIENEL_LIVE_AI=1`).
  - Migración `AiGenerationPipeline` y ADR-028.
- 2026-12-16 — **M5, tercera fuente A:** conector `WikidataOnThisDay` (SPARQL 1.1 contra el servicio de consultas v2 de Wikidata, datos CC0) con hechos y nacimientos de cada día en calendario gregoriano para `topic_backlog`; fuente sembrada, verificada y habilitada (migración `WikidataEphemerides`); ADR-027. Las efemérides de Wikimedia (texto CC BY-SA) quedan deshabilitadas, sustituidas por Wikidata.
- 2026-12-15 — **M5 Quartz, fuentes e ingesta:** Worker con Quartz.NET 4 en clúster sobre PostgreSQL (esquema `quartz`, escalable con `--scale worker=N`); jobs de ingesta, agrupación de historias y limpieza con registro de ejecuciones (`content_generation_runs`) que hace de cerrojo de idempotencia; conectores RSS/Atom y de efemérides de Wikimedia con peticiones condicionales, backoff y deshabilitado automático; fuentes con licencia en el modelo (EC y Eurostat habilitadas, CC BY 4.0; Wikimedia registrada y deshabilitada); deduplicación por id y URL canónica; efemérides a `topic_backlog`; API de administración de fuentes, ejecuciones, disparo manual idempotente y auditoría; `audit_logs` append-only por trigger; `--grant-role` por consola; defensa SSRF por dirección en el cliente de ingesta; ADR-025 y ADR-026.
- 2026-12-15 — **M4 Lectura y límite de diez minutos:** modelo de artículos (secciones, fuentes, preguntas, datos clave) y ediciones con `ArticleWorkflow` y puertas de publicación; temporizador con el servidor como única autoridad (latidos, pausa, sesión activa única con «Leer aquí», agotamiento a 600 s, reinicio por zona horaria) y bloqueo de fila; portada, artículo, pantalla de cierre, biblioteca (historial y guardados) y preguntas; temporizador accesible en la cabecera; edición de demostración solo para desarrollo y E2E; E2E de lectura con reloj controlado y lectura real en el stack completo; ADR-023 y ADR-024.
- 2026-12-15 — **M3 Autenticación y cuentas:** registro con verificación por correo, acceso con bloqueo, JWT de 10 min en memoria y refresh rotatorio en cookie `HttpOnly/Secure/SameSite=Strict` con detección de reutilización, recuperación y cambio de contraseña, perfil con zona horaria programada, preferencias de lectura, exportación y borrado de cuenta; deny-by-default con recorrido automático de endpoints; rate limiting por IP; correo con cola y MailKit; Mailpit para desarrollo; páginas de cuenta en Angular; E2E del stack completo en Docker y en CI; ADR-021 y ADR-022.
- 2026-12-15 — **M2 Identidad visual y sistema de diseño:** logotipo tipográfico y monograma en SVG (texto a trazos), favicons e iconos, manifest; Newsreader e Inter autoalojadas (OFL) con preload; 12 acentos de categoría con contraste verificado por script en CI; componentes `wordmark`, `monogram`, `sector-dial`, `category-kicker`, `story-card`, `theme-toggle`, `site-header`, `site-footer`; landing, «El concepto», borradores de privacidad y términos, página 404; prerender estático de las rutas públicas; títulos y descripciones por ruta; pruebas E2E con Playwright + axe a 4 anchos y 2 temas; ADR-020.
- 2026-12-15 — **M1 Cimientos técnicos:** solución .NET 10 (Domain, Application, Infrastructure, Api, Worker), EF Core + PostgreSQL con migración inicial (12 categorías, roles, Identity), API con Serilog, ProblemDetails, health checks, OpenAPI y `GET /api/v1/categories`; frontend Angular 22 con tokens de diseño y portada provisional; Docker Compose (stack y desarrollo) con Caddy; CI de GitHub Actions; pruebas unitarias e integración con Testcontainers.
- 2026-12-15 — ADR-017 (controladores MVC, por decisión del propietario; sustituye a la versión inicial con Minimal APIs), ADR-018 (CSP sin scripts en línea), ADR-019 (Microsoft.Testing.Platform).
- 2026-12-15 — Hito M0: documentación inicial de análisis y planificación (`docs/*`), `CLAUDE.md`, `PROGRESS.md`.

### Notas de actualización (M9)
- **Un `deploy/.env` existente necesita variables nuevas.** Ejecuta `bash deploy/scripts/init-env.sh`: añade `POSTGRES_APP_PASSWORD` y el certificado de Data Protection y no toca lo que ya tiene valor. Sin `POSTGRES_APP_PASSWORD`, Compose no arranca.
- En Linux, crea la carpeta de copias antes de arrancar: `sudo install -d -o 70 -g 70 -m 700 deploy/backups`.
- Las sesiones abiertas antes de actualizar conservan su caducidad actual.

### Corregido
- 2026-12-17 — Trivy bloqueaba la imagen web con 20 CVE altas con arreglo publicado: busybox y openssl de Alpine, y en el binario de Caddy 2.11.9 oficial Go 1.27.3, `golang.org/x/net` 0.60.0 y `klauspost/compress` 1.20.1. Ahora Caddy 2.11.9 se compila desde su código con Go 1.27.5 y dependencias corregidas, y los paquetes de Alpine se actualizan en la imagen. El escaneo revisa todas las imágenes antes de fallar, y así salió también la de PostgreSQL oficial: busybox y un `gosu` compilado con Go 1.24.6 (una CVE crítica y 30 altas). Ahora `postgres` y `backup` usan `merienel/postgres:local` (`deploy/postgres/Dockerfile`), que actualiza los paquetes de Alpine y recompila gosu 1.20 con Go 1.27.5.
- 2026-12-17 — La E2E de conflicto de ajustes escribía antes de que terminara la recarga y fallaba de forma intermitente en CI.
- 2026-12-17 — El guard de lectura ya no consulta el estado antes de restaurar la sesión (antes, en carga en frío, dejaba pasar sin comprobar el agotamiento).
- 2026-12-17 — La cabecera desbordaba a 768 px, la mesa a 360 px, y las tablas desplazables no eran accesibles con teclado.
- 2026-12-17 — La prueba de publicaciones simultáneas dependía del orden de ejecución.

### Cambiado
- 2026-12-17 — **M9:**
  - La sesión (refresh token) dura 30 días absolutos desde el login: la rotación ya no la alarga (ASVS 3.3.2).
  - `--grant-role` con una cuenta o un rol inexistentes termina con un error claro, sin traza.
  - En la E2E del stack, el Worker no tiene disparos programados.
- 2026-12-16 — `EditionPublisher` carga las afirmaciones antes de publicar (en M6, sin cargarlas, la puerta de afirmaciones clave sin respaldo no veía ninguna y dejaba pasar la publicación). Los servicios del pipeline leen composición, calidad y presupuesto de los ajustes editoriales en cada ejecución. Login y refresh rechazan a los usuarios bloqueados. En móvil estrecho la navegación de la cabecera se parte en dos filas. El aviso de presupuesto del bundle inicial sube de 350 a 360 kB (decisión del propietario).
- 2026-12-16 — `ArticleWorkflow` no aprueba ni publica artículos con afirmaciones clave sin respaldo. Nuevas variables opcionales del Worker en `deploy/.env`: `AI_PROVIDER` (`Disabled` por defecto), `ANTHROPIC_API_KEY` y `AI_BUDGET_*`/`AI_MAX_ARTICLES_PER_DAY`. `PROGRESS.md`: se retiran líneas de M5 que se habían copiado por error en las secciones de M1–M4.
- 2026-12-15 — `EditorialOptions` pasa de la API a `Application/Common` (la usan también los jobs) con la interfaz `IEditorialCalendar`. El log de peticiones se registra antes del manejador de excepciones, de modo que anota el código real (404, 422…) y no un 500 por cada excepción de dominio traducida. Nueva variable obligatoria `INGESTION_CONTACT_URL` (https) en `deploy/.env`; el CI la rellena.
- 2026-12-15 — Tras entrar, la ruta por defecto es `/hoy` (antes `/perfil`). La navegación con sesión muestra Hoy · Biblioteca · Tu cuenta. El migrador del overlay `docker-compose.mailpit.yml` siembra la edición de demostración. Las factorías de pruebas de integración construyen sus hosts de uno en uno.
- 2026-12-15 — CI: gitleaks marcaba como secreto un JWT falso de un test de autorización. El test ahora genera el token firmado con una clave aleatoria, y el hallazgo del commit `1c590d3` se ignora por huella en `.gitleaksignore`.
- 2026-12-15 — Caddy añade `Strict-Transport-Security` y `Cross-Origin-Opener-Policy`. El job `docker` del CI levanta el stack y ejecuta la E2E de extremo a extremo. Las rutas inexistentes de la API responden 404 ProblemDetails también a anónimos.
- 2026-12-15 — Caddy: rutas prerenderizadas (`{path}/index.html`) con fallback a `index.csr.html`; corregido el patrón de caché de los ficheros con hash (Angular usa `-HASH.js`, el patrón de M1 no coincidía con ninguno); caché para `/fonts` y `/brand`.
- 2026-12-15 — Se elimina la portada provisional de M1 (`features/home`, `masthead`).
- 2026-12-15 — Decisiones del propietario: ADR-005 aceptada (el archivo consume del presupuesto diario), ADR-013 (sin fuente de noticias con licencia; línea editorial de curiosidades y conocimiento retrospectivo), ADR aprobadas. Regla de Git en `CLAUDE.md`: el propietario hace commits y pushes.
