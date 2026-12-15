# CLAUDE.md — Reglas permanentes de MERIENEL BRIEF

## Qué es
Publicación digital de microaprendizaje: una edición diaria compartida, 600 s de lectura por usuario y día, contenido generado con la API de Anthropic a partir de fuentes con licencia verificada. **No** es un agregador, red social ni demo de IA.

## Documentación de referencia
`docs/PRODUCT.md`, `docs/ARCHITECTURE.md`, `docs/DATABASE.md`, `docs/API.md`, `docs/CONTENT_PIPELINE.md`, `docs/AI_INTEGRATION.md`, `docs/SECURITY.md`, `docs/TESTING.md`, `docs/UX_UI.md`, `docs/BRAND_IDENTITY.md`, `docs/ROADMAP.md`, `docs/DECISIONS.md`. Estado real en `PROGRESS.md`.

## Forma de trabajar
- Trabajo por hitos (`docs/ROADMAP.md`). No empezar el siguiente hito sin aprobación explícita del propietario.
- Al cerrar un hito, entregar el informe de 8 puntos: implementado · archivos/módulos · decisiones · pruebas ejecutadas · resultados reales · problemas · riesgos · siguiente hito.
- Actualizar `PROGRESS.md`, `CHANGELOG.md` y la documentación afectada en el mismo cambio. Las decisiones relevantes van a `docs/DECISIONS.md` como ADR.
- No marcar nada como hecho sin verificarlo con pruebas o ejecución real. No deshabilitar ni debilitar pruebas para que pasen. No ocultar errores.
- No inventar APIs ni capacidades de librerías: consultar documentación oficial o la referencia del SDK.
- Sin operaciones destructivas en el repositorio.
- **Git: el propietario hace todos los commits y pushes.** Claude puede crear ramas locales (`feature/<hito>-<tema>`), pero nunca ejecuta `git commit` ni `git push`: al terminar un bloque, indica los archivos y propone el mensaje de commit. El propietario abre las PR.

## Reglas de dominio que nunca se rompen
- El servidor es la única autoridad del tiempo de lectura. Nada de estado de tiempo en cookies/localStorage que el servidor lea.
- Todos los usuarios ven la misma edición publicada; las preferencias solo filtran la vista.
- Ningún artículo se publica sin fuentes trazables ni sin superar las puertas de calidad.
- Una fuente no verificada (licencia) no se habilita. Sin scraping. No se reproducen textos protegidos.
- Ninguna llamada a IA desde controladores HTTP: solo desde jobs del Worker.
- Toda salida de IA se valida contra esquema y reglas de dominio antes de usarse.
- Las transiciones de estado de artículos pasan por `ArticleWorkflow` y quedan registradas.

## Técnica
- Backend: .NET 10 LTS (paquetes Microsoft en rama 10.x), ASP.NET Core, EF Core + Npgsql, Quartz.NET 4 (AdoJobStore PostgreSQL, clustered), SDK `Anthropic` oficial.
- API con controladores `[ApiController]`, un controlador por recurso (ADR-017).
- Capas: Api → Application → Domain; Infrastructure implementa puertos. Sin CQRS/MediatR/repositorios genéricos salvo ADR.
- `CancellationToken` en toda E/S. Options con `ValidateOnStart`. Errores con ProblemDetails. Logging estructurado con Serilog.
- Frontend: Angular 22, standalone, signals, lazy loading, CSS propio con tokens. Prohibido Angular Material, PrimeNG, Bootstrap y `@merienel/design-system`.
- BD: snake_case, UUID v7, `timestamptz` UTC, migraciones EF explícitas (no automáticas al arrancar en producción).
- Tests de integración contra PostgreSQL real (Testcontainers), nunca EF InMemory.
- Modelo IA por defecto `claude-opus-5-5`, configurable por operación.

## Seguridad
- Secretos solo por variables de entorno / user-secrets / Docker secrets. Nunca en el repo.
- Deny-by-default en autorización. Access token solo en memoria del cliente; refresh en cookie HttpOnly/Secure/SameSite=Strict.
- Toda acción administrativa genera `audit_logs`.

## Idioma
Interfaz y contenido en español. Código, identificadores y nombres de tablas en inglés. Documentación en español.
