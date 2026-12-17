# Roadmap por hitos

> Cada hito termina con: proyecto compilable, pruebas pasando (resultados reales), documentación actualizada y el informe de 8 puntos del brief. No se pasa al siguiente sin aprobación.

## M0 — Análisis y planificación *(este hito)*
Documentación inicial, arquitectura, modelo de datos, identidad, roadmap.
**Aceptación:** documentos en `/docs`, `CLAUDE.md`, `PROGRESS.md`, `CHANGELOG.md`; decisiones abiertas presentadas; aprobación del propietario.

## M1 — Cimientos técnicos
- Solución .NET 10 (5 proyectos + tests), Angular 22 (esqueleto con tokens base), Docker Compose de desarrollo (PostgreSQL, Mailpit), Caddyfile base.
- EF Core + Npgsql + naming conventions, primera migración (catálogo: categorías semilla, roles).
- Serilog, ProblemDetails, Options con validación, health checks, OpenAPI.
- CI con build + tests + gitleaks.
**Dependencias:** Node ≥ 22.22.3, SDK .NET 10, Docker en marcha.
**Aceptación:** `docker compose up` levanta BD + API + frontend; `/health/ready` OK; test de integración con Testcontainers aplicando migraciones; CI verde.

## M2 — Identidad visual y sistema de diseño
- Tokens CSS (claro/oscuro), fuentes OFL autoalojadas, logotipo y monograma SVG, favicon, componentes editoriales base, landing prerenderizada, páginas legales (borrador).
**Aceptación:** landing responsive en 4 anchos, axe sin violaciones serias, contraste verificado por script, Lighthouse accesibilidad ≥ 95.

## M3 — Autenticación y cuentas
- Identity, JWT + refresh rotatorio en cookie, verificación de email (SMTP/Mailpit), recuperación, roles, rate limiting, perfil/preferencias, borrado/exportación.
**Aceptación:** tests de integración de auth/autorización (incl. test que recorre todos los endpoints), E2E registro→verificación→login, revisión de cookies y cabeceras.

## M4 — Lectura y límite de diez minutos *(núcleo del producto)*
- Modelo de ediciones/artículos (lectura), edición de ejemplo cargada por herramienta de admin/seed de **desarrollo** (no producción), portada, artículo, sesiones de lectura, latidos, detección de actividad, temporizador, cierre, historial, guardados, preguntas.
**Aceptación:** las 9 pruebas críticas de `TESTING.md` §2 pasan, incluidas las de concurrencia; E2E de consumo, pausa, segunda pestaña y agotamiento con reloj controlado.

## M5 — Quartz, fuentes e ingesta
- JobStore PostgreSQL clusterizado, registro de ejecuciones, disparo manual desde admin, conectores RSS/API, alta de fuentes con licencia, clustering y deduplicación, limpieza.
**Aceptación:** tests de idempotencia y doble disparo; 2 schedulers en clúster sin ejecuciones duplicadas; ingesta real de al menos 3 fuentes de nivel A verificadas.

## M6 — Pipeline de IA y calidad editorial
- `IAIProvider` + Anthropic, clasificador, generador, evaluador, verificación con citas, puertas y puntuación, presupuestos, `ai_usage_records`, prompts versionados, conjunto de evaluación.
**Aceptación:** pipeline completo con `FakeAIProvider` en tests; ejecución real controlada (presupuesto aprobado) que produce artículos con trazabilidad afirmación→fuente; ningún artículo sin fuentes llega a `Approved`.

## M7 — Ediciones diarias y administración editorial
- Preparación/publicación/archivo automático, fallbacks, reserva educativa, panel de revisión, ediciones, ajustes con auditoría, estado IA, usuarios, auditoría.
**Aceptación:** E2E de admin (revisar → aprobar → preparar → publicar); prueba de que dos publicaciones simultáneas no crean duplicados; fallback probado con pocos contenidos.

## M8 — Archivo, búsqueda y pulido de experiencia
- Archivo con política configurable, búsqueda full-text en español, modo oscuro completo, accesibilidad y responsive en todas las pantallas, rendimiento.
**Aceptación:** suite E2E completa (13 flujos del brief) verde; axe y responsive en todas las pantallas principales; presupuesto de rendimiento cumplido.

## M9 — Producción
- Docker Compose de producción, Caddy con TLS, backups (`pg_dump` programado + retención + prueba de restauración), rotación de logs, despliegue en servidor propio, revisión de seguridad (ASVS L2), documentación de operación.
**Aceptación:** checklist de "criterios de finalización" del brief completo; restauración de backup probada; sin secretos en el repo; revisión de seguridad documentada.

## M10 — Preparación del lanzamiento
- Cierre de los hallazgos de la revisión de seguridad que no dependen del servidor: verificación en dos pasos (TOTP) obligatoria para la mesa (A1), anonimización de la auditoría al borrar una cuenta (A2) y Caddy sin root (A3). A4 (TLS a PostgreSQL) queda como riesgo aceptado.
- Modelo de IA configurable de forma global para lanzar con coste mínimo (Haiku 5.5) y purga automática de `daily_usage` (13 meses).
- El despliegue en el servidor queda para el final, por decisión del propietario.
**Aceptación:** suites de backend y frontend verdes; segundo factor probado por API, interfaz y E2E; anonimización probada contra PostgreSQL real; Caddy comprobado sin capacidades.

## Dependencias entre hitos

```
M0 → M1 → M2 ─┐
         └→ M3 → M4 → M7 → M8 → M9 → M10
              M1 → M5 → M6 ┘
```
M2 puede avanzar en paralelo a M3. M5–M6 dependen solo de M1 y del modelo de artículos (definido en M4 a nivel de lectura; M6 completa el modelo editorial).

## Riesgos principales

| Riesgo | Impacto | Mitigación |
|---|---|---|
| Sin licencia de noticias de nivel B, la actualidad general queda limitada | Alto (producto) | Decisión temprana del propietario; MVP apoyado en fuentes institucionales abiertas |
| Calidad/veracidad de la IA | Alto | Puertas duras, citas, revisión humana obligatoria al inicio, calibración |
| Coste de IA | Medio | Presupuestos duros, batches, caching, medición por edición |
| Entorno local desactualizado (Node, .NET 10, Docker) | Bloqueante para M1 | Instalación por parte del propietario (ver informe) |
| Complejidad del temporizador (edge cases de zona horaria, red) | Medio | Diseño de línea temporal única + batería de pruebas M4 |
| Requisitos legales (RGPD, términos, licencias) | Medio | Revisión legal antes de M9 |
| Quartz: disparo manual desde la API con scheduler no iniciado | Bajo | **Verificado en M5** (`QuartzClusterTests`: un disparo de la API lo ejecuta un nodo una sola vez) |
