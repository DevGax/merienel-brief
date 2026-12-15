# Changelog

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/).

## [Sin publicar]

### Añadido
- 2026-12-15 — **M4 Lectura y límite de diez minutos:** modelo de artículos (secciones, fuentes, preguntas, datos clave) y ediciones con `ArticleWorkflow` y puertas de publicación; temporizador con el servidor como única autoridad (latidos, pausa, sesión activa única con «Leer aquí», agotamiento a 600 s, reinicio por zona horaria) y bloqueo de fila; portada, artículo, pantalla de cierre, biblioteca (historial y guardados) y preguntas; temporizador accesible en la cabecera; edición de demostración solo para desarrollo y E2E; E2E de lectura con reloj controlado y lectura real en el stack completo; ADR-023 y ADR-024.
- 2026-12-15 — **M3 Autenticación y cuentas:** registro con verificación por correo, acceso con bloqueo, JWT de 10 min en memoria y refresh rotatorio en cookie `HttpOnly/Secure/SameSite=Strict` con detección de reutilización, recuperación y cambio de contraseña, perfil con zona horaria programada, preferencias de lectura, exportación y borrado de cuenta; deny-by-default con recorrido automático de endpoints; rate limiting por IP; correo con cola y MailKit; Mailpit para desarrollo; páginas de cuenta en Angular; E2E del stack completo en Docker y en CI; ADR-021 y ADR-022.
- 2026-12-15 — **M2 Identidad visual y sistema de diseño:** logotipo tipográfico y monograma en SVG (texto a trazos), favicons e iconos, manifest; Newsreader e Inter autoalojadas (OFL) con preload; 12 acentos de categoría con contraste verificado por script en CI; componentes `wordmark`, `monogram`, `sector-dial`, `category-kicker`, `story-card`, `theme-toggle`, `site-header`, `site-footer`; landing, «El concepto», borradores de privacidad y términos, página 404; prerender estático de las rutas públicas; títulos y descripciones por ruta; pruebas E2E con Playwright + axe a 4 anchos y 2 temas; ADR-020.
- 2026-12-15 — **M1 Cimientos técnicos:** solución .NET 10 (Domain, Application, Infrastructure, Api, Worker), EF Core + PostgreSQL con migración inicial (12 categorías, roles, Identity), API con Serilog, ProblemDetails, health checks, OpenAPI y `GET /api/v1/categories`; frontend Angular 22 con tokens de diseño y portada provisional; Docker Compose (stack y desarrollo) con Caddy; CI de GitHub Actions; pruebas unitarias e integración con Testcontainers.
- 2026-12-15 — ADR-017 (controladores MVC, por decisión del propietario; sustituye a la versión inicial con Minimal APIs), ADR-018 (CSP sin scripts en línea), ADR-019 (Microsoft.Testing.Platform).
- 2026-12-15 — Hito M0: documentación inicial de análisis y planificación (`docs/*`), `CLAUDE.md`, `PROGRESS.md`.

### Cambiado
- 2026-12-15 — Tras entrar, la ruta por defecto es `/hoy` (antes `/perfil`). La navegación con sesión muestra Hoy · Biblioteca · Tu cuenta. El migrador del overlay `docker-compose.mailpit.yml` siembra la edición de demostración. Las factorías de pruebas de integración construyen sus hosts de uno en uno.
- 2026-12-15 — CI: gitleaks marcaba como secreto un JWT falso de un test de autorización. El test ahora genera el token firmado con una clave aleatoria, y el hallazgo del commit `1c590d3` se ignora por huella en `.gitleaksignore`.
- 2026-12-15 — Caddy añade `Strict-Transport-Security` y `Cross-Origin-Opener-Policy`. El job `docker` del CI levanta el stack y ejecuta la E2E de extremo a extremo. Las rutas inexistentes de la API responden 404 ProblemDetails también a anónimos.
- 2026-12-15 — Caddy: rutas prerenderizadas (`{path}/index.html`) con fallback a `index.csr.html`; corregido el patrón de caché de los ficheros con hash (Angular usa `-HASH.js`, el patrón de M1 no coincidía con ninguno); caché para `/fonts` y `/brand`.
- 2026-12-15 — Se elimina la portada provisional de M1 (`features/home`, `masthead`).
- 2026-12-15 — Decisiones del propietario: ADR-005 aceptada (el archivo consume del presupuesto diario), ADR-013 (sin fuente de noticias con licencia; línea editorial de curiosidades y conocimiento retrospectivo), ADR aprobadas. Regla de Git en `CLAUDE.md`: el propietario hace commits y pushes.
