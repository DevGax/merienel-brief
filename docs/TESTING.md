# Estrategia de pruebas

> Estado: **propuesta**. Ninguna prueba existe aún. Regla: ninguna funcionalidad se da por terminada solo porque compila; no se deshabilitan pruebas para que pasen.

## 1. Pirámide

| Nivel | Herramientas | Alcance |
|---|---|---|
| Unitarias backend | xUnit v3 con sus asserts nativos (sin librerías de aserciones adicionales) | Dominio puro: transiciones de `ArticleWorkflow`, cálculo de crédito de lectura, selección de edición, puntuación de calidad, cálculo de `UsageDate` por zona horaria |
| Integración backend | `WebApplicationFactory` + **Testcontainers PostgreSQL** (BD real, no InMemory) | Endpoints, persistencia, migraciones, auth, autorización, rate limiting, ProblemDetails |
| Concurrencia | Tests de integración con `Task.WhenAll` de N latidos en paralelo desde varias "pestañas" | `consumed_seconds` nunca supera el tiempo real transcurrido ni 600; sin deadlocks; idempotencia de `sequence` |
| Quartz / pipeline | Worker con Quartz en JobStore PostgreSQL (Testcontainers) y `FakeAIProvider` + fuentes falsas (feeds locales) | Idempotencia de jobs, doble disparo, clúster con 2 schedulers, publicación única, fallback de edición, presupuesto IA |
| Unitarias frontend | Vitest 5 (runner por defecto del CLI de Angular 22, builder `@angular/build:unit-test`, confirmado en M1) + Angular Testing utilities | Servicios, signals, guards, interceptors, servicio de temporizador/actividad (con fake timers y eventos de visibilidad simulados), componentes |
| E2E | **Playwright** (multi-navegador, múltiples contextos = "dispositivos", control de reloj `page.clock`, `@axe-core/playwright` para accesibilidad) | Flujos completos contra el stack en Docker |
| IA real | Suite `LiveAI` manual | Calidad de prompts; coste aprobado antes |

**Por qué Playwright:** soporta varios contextos aislados (simula dispositivos), emulación de visibilidad/foco, control de tiempo, viewports y axe para accesibilidad en una sola herramienta.

## 2. Pruebas críticas del temporizador

Implementadas en M4: 1–8 en `ReadingTimerTests` (integración, PostgreSQL real, reloj de prueba `TestClock`) y en `DailyUsageTests`/`UsageCalendarTests` (dominio); 9 en `frontend/e2e/reading.spec.ts` (Playwright con `clock` y API simulada con estado). La E2E del stack completo comprueba además un latido real a través de Caddy.

1. Latidos cada 15 s durante 60 s ⇒ ~60 s consumidos (tolerancia ±2 s).
2. Hueco de 5 min sin latidos ⇒ 0 s cobrados por el hueco.
3. Dos sesiones simultáneas latiendo ⇒ se cobra el tiempo real una sola vez.
4. Latido repetido (misma `sequence`) ⇒ sin crédito adicional.
5. 50 latidos concurrentes ⇒ invariantes se mantienen; sin excepciones no controladas.
6. Agotamiento exacto en 600 s ⇒ estado `Exhausted`, 403 en cuerpo de artículo, cierre disponible.
7. Cambio de día en zona horaria del usuario (incl. cambio de horario de verano) ⇒ nuevo `UsageDate`, contador a 0.
8. Cambio de zona horaria ⇒ no permite reinicio inmediato.
9. Frontend: pestaña oculta / sin foco / sin interacción 60 s ⇒ deja de latir; vuelve ⇒ reanuda.

## 2 bis. Pruebas del pipeline (M5)

En `Api.IntegrationTests/Pipeline`, contra PostgreSQL real, con un conector falso (`FakeSourceConnector`) y reloj de prueba:
- **Idempotencia y doble disparo** (`JobIdempotencyTests`): el mismo disparo dos veces y 8 disparos simultáneos ejecutan una vez; ejecución abandonada; paso que falla queda `Failed` con su error.
- **Clúster** (`QuartzClusterTests`): dos schedulers Quartz en el mismo proceso, con distinto `InstanceId` y el mismo JobStore. Un job sonda con 16 disparos ejecuta 16 veces, sin disparos repetidos, sin solaparse y con los dos nodos participando. La prueba **falla si se quita `UseClustering`**: se comprobó con una mutación temporal, 3 de 3 fallos. Además, un disparo manual desde la API lo ejecuta un nodo exactamente una vez, y repetir la clave no lo repite.
- **Ingesta, agrupación y limpieza** (`IngestionTests`, `ClusteringAndCleanupTests`): deduplicación entre fuentes, `MetadataOnly`, backoff y deshabilitado automático auditado, `304`, efemérides a `topic_backlog`, `CHECK` de licencia en BD, `audit_logs` append-only incluso con SQL directo.
- **Administración** (`AdminPipelineApiTests`): roles, ciclo de vida de una fuente con auditoría, validación, paginación de ejecuciones.
- **Conector** (`SourceConnectorTests`): RSS, Atom, XXE, peticiones condicionales, errores HTTP, tamaño máximo, JSON de efemérides de Wikimedia, consulta y resultados de Wikidata (fecha pedida, calendario gregoriano, años antes de Cristo, duplicados, entidades y enlaces no válidos, idioma que intente alterar la consulta), y la defensa SSRF por dirección y con el manejador real.
- **En vivo** (`LiveSourcesTests`): las fuentes del seed y la candidata OWID con el conector real. Solo con `MERIENEL_LIVE_SOURCES=1`; en CI se omiten. Wikidata responde 403 a un User-Agent sin contacto real, así que su caso además necesita `MERIENEL_LIVE_CONTACT_URL` (https) y se omite sin ella.

## 3. E2E (flujos del brief)

Registro → verificación (email capturado por Mailpit en el entorno de test) → login → edición del día → consumo de tiempo (reloj acelerado) → pausa/reanudación → segunda pestaña/contexto → agotamiento y cierre → archivo → guardados → cuestionario → administración (revisar/aprobar artículo, publicar edición) → generación y publicación automática (job disparado manualmente con proveedor IA falso).

Más: accesibilidad (axe, 0 violaciones serias/críticas en pantallas principales), responsive (360, 768, 1280, 1920 px), modo oscuro.

## 4. Datos de prueba

- Seeds de test en código de test, nunca en migraciones de producción.
- `FakeAIProvider` determinista con fixtures JSON (incluye casos de salida inválida, rechazo, timeout).
- Feeds RSS de prueba servidos localmente.

## 5. CI (propuesto, GitHub Actions)

`backend: build + unit + integration (Testcontainers)` · `frontend: lint + unit + build` · `e2e: docker compose + Playwright` · `security: gitleaks, dotnet vulnerable packages, npm audit`. Un hito no se cierra con CI en rojo.

## 5 bis. Cómo ejecutar

```
cd backend  && dotnet test --solution MerienelBrief.slnx   # requiere Docker (Testcontainers)
# Ingesta real contra las fuentes (red; Wikidata necesita además $env:MERIENEL_LIVE_CONTACT_URL='https://…'): $env:MERIENEL_LIVE_SOURCES='1'; dotnet test --project tests/MerienelBrief.Api.IntegrationTests -- --filter-class '*LiveSourcesTests'
cd frontend && npm test
cd frontend && npm run check:contrast
cd frontend && npx ng build && npm run e2e     # Playwright + axe sobre el build de producción
# Stack completo (Docker + Mailpit) y E2E de extremo a extremo:
docker compose --env-file deploy/.env -f deploy/docker-compose.yml -f deploy/docker-compose.mailpit.yml up -d --build --wait
cd frontend && npm run e2e:fullstack
```

**E2E (desde M2):** `frontend/e2e/` con Playwright y `@axe-core/playwright`. Sirven `dist/frontend/browser` con `e2e/static-server.mjs`, que reproduce el `try_files` del Caddyfile y envía su misma CSP. Cada prueba falla si la página registra errores en consola (incluidas violaciones de CSP). Cubren las páginas públicas en 360/768/1280/1920 px y temas claro/oscuro: axe sin violaciones `serious`/`critical` (WCAG 2.2 AA), sin desbordamiento horizontal, prerender (sin JavaScript), títulos, tema persistente sin destello, enlace de salto y 404. La API se simula por ruta.

**Cuentas (desde M3):**
- Integración (`MerienelBrief.Api.IntegrationTests/Auth`): flujos completos de registro, verificación, login, refresh (rotación, reutilización, carrera entre pestañas, 8 refresh concurrentes con el mismo token), logout, olvido/restablecimiento, cambio de contraseña, bloqueo, no enumeración, CSRF, atributos de la cookie, `no-store`, perfil y zona horaria, preferencias, exportación, borrado, rate limiting (host aparte con límite 3) y CORS. El correo se captura con `CapturingEmailSender` en lugar de SMTP.
- `EndpointAuthorizationTests` recorre todos los endpoints registrados: cualquiera que no esté en la lista blanca de públicos debe responder 401 sin token.
- E2E de interfaz (`e2e/account-pages.spec.ts`, API simulada): páginas de cuenta a 360/1280 px y 2 temas con axe, `noindex`, guard del perfil, errores por campo, reenvío de verificación, login → perfil → preferencias aplicadas → salida, y comprobación de que el token no se guarda en el almacenamiento del navegador. Las pruebas que provocan un 4xx a propósito lo declaran con `allowFailedRequests`; cualquier otro error de consola las hace fallar.
- **E2E del stack completo** (`e2e-fullstack/`, `npm run e2e:fullstack`): contra Docker (Caddy + API + PostgreSQL + Mailpit). Registro → enlace real leído de la API de Mailpit → verificación → login → atributos reales de la cookie → recarga con sesión recuperada → `no-store` en `/me` → salida; y cabeceras de seguridad en páginas y API. Requiere el stack con `deploy/docker-compose.mailpit.yml`; en CI lo levanta el job `docker` con secretos de un solo uso.

**Lighthouse:** se ejecuta a mano contra el stack Docker (`npx lighthouse@13.8.0 http://localhost:8080/<ruta>`), no en CI.

## 6. Criterio de "hecho" por funcionalidad

Código + pruebas al nivel adecuado + pruebas pasando (resultado real pegado en el informe del hito) + documentación actualizada + entrada en `CHANGELOG.md`.
