# Changelog

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/).

## [Sin publicar]

### Añadido
- 2026-12-15 — **M1 Cimientos técnicos:** solución .NET 10 (Domain, Application, Infrastructure, Api, Worker), EF Core + PostgreSQL con migración inicial (12 categorías, roles, Identity), API con Serilog, ProblemDetails, health checks, OpenAPI y `GET /api/v1/categories`; frontend Angular 22 con tokens de diseño y portada provisional; Docker Compose (stack y desarrollo) con Caddy; CI de GitHub Actions; pruebas unitarias e integración con Testcontainers.
- 2026-12-15 — ADR-017 (controladores MVC, por decisión del propietario; sustituye a la versión inicial con Minimal APIs), ADR-018 (CSP sin scripts en línea), ADR-019 (Microsoft.Testing.Platform).
- 2026-12-15 — Hito M0: documentación inicial de análisis y planificación (`docs/*`), `CLAUDE.md`, `PROGRESS.md`.

### Cambiado
- 2026-12-15 — Decisiones del propietario: ADR-005 aceptada (el archivo consume del presupuesto diario), ADR-013 (sin fuente de noticias con licencia; línea editorial de curiosidades y conocimiento retrospectivo), ADR aprobadas. Regla de Git en `CLAUDE.md`: el propietario hace commits y pushes.
