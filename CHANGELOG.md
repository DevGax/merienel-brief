# Changelog

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/).

## [Sin publicar]

### Añadido
- 2026-12-15 — **M2 Identidad visual y sistema de diseño:** logotipo tipográfico y monograma en SVG (texto a trazos), favicons e iconos, manifest; Newsreader e Inter autoalojadas (OFL) con preload; 12 acentos de categoría con contraste verificado por script en CI; componentes `wordmark`, `monogram`, `sector-dial`, `category-kicker`, `story-card`, `theme-toggle`, `site-header`, `site-footer`; landing, «El concepto», borradores de privacidad y términos, página 404; prerender estático de las rutas públicas; títulos y descripciones por ruta; pruebas E2E con Playwright + axe a 4 anchos y 2 temas; ADR-020.
- 2026-12-15 — **M1 Cimientos técnicos:** solución .NET 10 (Domain, Application, Infrastructure, Api, Worker), EF Core + PostgreSQL con migración inicial (12 categorías, roles, Identity), API con Serilog, ProblemDetails, health checks, OpenAPI y `GET /api/v1/categories`; frontend Angular 22 con tokens de diseño y portada provisional; Docker Compose (stack y desarrollo) con Caddy; CI de GitHub Actions; pruebas unitarias e integración con Testcontainers.
- 2026-12-15 — ADR-017 (controladores MVC, por decisión del propietario; sustituye a la versión inicial con Minimal APIs), ADR-018 (CSP sin scripts en línea), ADR-019 (Microsoft.Testing.Platform).
- 2026-12-15 — Hito M0: documentación inicial de análisis y planificación (`docs/*`), `CLAUDE.md`, `PROGRESS.md`.

### Cambiado
- 2026-12-15 — Caddy: rutas prerenderizadas (`{path}/index.html`) con fallback a `index.csr.html`; corregido el patrón de caché de los ficheros con hash (Angular usa `-HASH.js`, el patrón de M1 no coincidía con ninguno); caché para `/fonts` y `/brand`.
- 2026-12-15 — Se elimina la portada provisional de M1 (`features/home`, `masthead`).
- 2026-12-15 — Decisiones del propietario: ADR-005 aceptada (el archivo consume del presupuesto diario), ADR-013 (sin fuente de noticias con licencia; línea editorial de curiosidades y conocimiento retrospectivo), ADR aprobadas. Regla de Git en `CLAUDE.md`: el propietario hace commits y pushes.
