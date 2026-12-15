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
