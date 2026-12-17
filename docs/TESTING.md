# Estrategia de pruebas

> Estado: **en uso desde M1**; esta página describe lo implementado hasta M8. Regla: ninguna funcionalidad se da por terminada solo porque compila; no se deshabilitan pruebas para que pasen.

## 1. Pirámide

| Nivel | Herramientas | Alcance |
|---|---|---|
| Unitarias backend | xUnit v3 con sus asserts nativos (sin librerías de aserciones adicionales) | Dominio puro: transiciones de `ArticleWorkflow`, cálculo de crédito de lectura, selección de edición, puntuación de calidad, cálculo de `UsageDate` por zona horaria |
| Integración backend | `WebApplicationFactory` + **Testcontainers PostgreSQL** (BD real, no InMemory) | Endpoints, persistencia, migraciones, auth, autorización, rate limiting, ProblemDetails |
| Concurrencia | Tests de integración con `Task.WhenAll` de N latidos en paralelo desde varias "pestañas" | `consumed_seconds` nunca supera el tiempo real transcurrido ni 600; sin deadlocks; idempotencia de `sequence` |
| Quartz / pipeline | Worker con Quartz en JobStore PostgreSQL (Testcontainers) y `FakeAIProvider` + fuentes falsas (feeds locales) | Idempotencia de jobs, doble disparo, clúster con 2 schedulers, publicación única, fallback de edición, presupuesto IA |
| Unitarias frontend | Vitest 5 (runner por defecto del CLI de Angular 22, builder `@angular/build:unit-test`, confirmado en M1) + Angular Testing utilities | Servicios, signals, guards, interceptors, servicio de temporizador/actividad (con fake timers y eventos de visibilidad simulados), componentes |
| E2E | **Playwright** (multi-navegador, múltiples contextos = "dispositivos", control de reloj `page.clock`, `@axe-core/playwright` para accesibilidad) | Flujos completos contra el stack en Docker |
| IA real | `LiveAiEvalTests` (manual, `MERIENEL_LIVE_AI=1`) | Calidad de prompts sobre el conjunto de evaluación; coste aprobado antes |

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

## 2 ter. Pruebas del pipeline de IA (M6)

Ninguna prueba de CI llama a la API de Anthropic. `FakeAIProvider` (en `Api.IntegrationTests/Infrastructure`) responde de forma determinista según la operación:
- usa los ids reales de candidatos y documentos que recibe;
- admite respuestas y fallos programados (`RespondNext`, `FailNext`);
- registra cada llamada.

Va **detrás del decorador de presupuesto y del registro de uso reales**, así que las pruebas ejercitan también el control de gasto.

- **Pipeline completo** (`Pipeline/AiPipelineTests`, PostgreSQL real), triaje → generación → evaluación:
  - trazabilidad afirmación → pasaje → entrada → fuente;
  - documentos solo de fuentes con licencia;
  - aprobación automática solo con la opción activa y nunca de `News`;
  - **un artículo con una afirmación clave sin respaldo no llega a `Approved` ni con la aprobación automática activa**, tanto si la verificación la niega como si falla;
  - reintento ante salida inválida y descarte tras el segundo fallo o un rechazo;
  - paro limpio por cuota, por presupuesto diario y por tope de llamadas, con el candidato intacto;
  - relevancia mínima, temas sensibles, límite diario de artículos e IA desactivada.
- **Componentes** (`AI/AiComponentTests`):
  - lectura de veredictos y citas, incluso partidos entre bloques;
  - reglas de salida;
  - esquemas estrictos (`additionalProperties: false` y todos los campos obligatorios en cada objeto);
  - prompts incrustados y versionados;
  - validador de opciones;
  - cálculo del coste.
- **Límite de la IA** (`AI/AiBoundaryTests`): la API no puede resolver un proveedor de IA, y la composición del Worker (la misma que `Program.cs`) se construye con validación de DI, con la IA desactivada y con Anthropic.
- **Dominio** (`Domain.Tests/Quality`, `Articles/ArticleClaimTests`):
  - puertas y pesos de `QualityScoring`;
  - Fernández-Huerta y sílabas;
  - solapamiento literal;
  - estados de afirmación y evidencia;
  - triaje de historias y temas;
  - próximo aniversario (29 de febrero).
- **Mutaciones comprobadas en M6:**
  - Quitar la puerta `unbacked-key-claims` de `ArticleWorkflow` hace fallar su prueba de dominio.
  - Quitarla también de `QualityScoring` hace fallar las dos pruebas de integración «Even_with_auto_approval».
  - El código se restauró después.
- **Con la API real** (`AI/LiveAiEvalTests`):
  - Corre hechos → redacción → verificación sobre `AI/EvalSet/cases.json`.
  - Comprueba las reglas, que las afirmaciones clave estén respaldadas por pasajes literales, que no haya **cifras que no estén en los documentos**, que no haya copia literal, que el tiempo de lectura esté en rango y que el titular no lleve exclamaciones.
  - Solo corre con `MERIENEL_LIVE_AI=1` y credenciales. El gasto lo limita el decorador real (`MERIENEL_LIVE_AI_BUDGET_USD`, 1 USD por defecto) y el total se escribe en la salida de la prueba.

## 2 quater. Ediciones y administración (M7)

- **Dominio:** `EditionComposerTests` (límites, prioridades, reducida, motivos), `EditorialSettingTests` (versión), `DailyEditionTests` (recomponer) y `ArticleWorkflowTests` (edición y bloqueo de publicados).
- **Integración** (`Editorial/`, PostgreSQL real):
  - `EditorialReviewTests`: cola, detalle, decisiones con sus errores, edición, verificación de afirmaciones y auditoría.
  - `EditionLifecycleTests`: revisar → aprobar → preparar → publicar por API; **8 publicaciones simultáneas** (mitad API, mitad servicio) dejan una sola edición publicada y una fila de auditoría; 6 preparaciones simultáneas; jobs de las 21:00 y 00:00; respaldo con poco contenido; edición reducida; caducidad; composición manual; fechas pasadas y ediciones publicadas.
  - `SettingsAndUsersTests`: validación, 409 por versión, efecto inmediato en los jobs, roles, bloqueo con revocación de sesiones y `cannot-modify-self`.
- **Frontend:** `admin-api.spec.ts` (URLs, métodos y cuerpos), `role.guard.spec.ts`; E2E `e2e/admin.spec.ts` con la API simulada de `e2e/admin-fake.ts`: flujo completo del editor con axe, nota obligatoria al rechazar, conflicto de ajustes, menú según rol y sin desbordamiento a 360/1280 px.

## 2 quinquies. Archivo, búsqueda y pulido (M8)

- **Integración** (`Editorial/ArchiveAndSearchTests`, PostgreSQL real):
  - El archivo solo lista ediciones pasadas y pagina por fecha.
  - Con el presupuesto compartido, leerlo abre sesiones `Archive` que gastan los mismos diez minutos (403 al agotarse).
  - Con `unlimited` no hay reloj y el cuestionario se puede contestar.
  - Búsqueda por raíz («acueductos» → «acueducto»), sin tildes, por relevancia y por sección; nunca devuelve cuerpos; consulta corta → 422; anónimo → 401.
  - Semilla de desarrollo → triaje → generación → evaluación con aprobación automática → publicación de hoy, con la edición anterior en el archivo (proveedor guionizado).
- **Proveedor guionizado** (`AI/AiBoundaryTests`): la composición del Worker resuelve el pipeline con `Disabled`, `Anthropic` y `Scripted`; `Scripted` en Production no arranca; sus salidas pasan las reglas de dominio y no cuestan nada.
- **Frontend (unitarias):**
  - `reading.models.spec.ts`: enlaces de lectura y fechas.
  - `reading-api.spec.ts`: cursor, rutas escapadas y parámetros de búsqueda.
  - `reading.guards.spec.ts`: espera a la sesión, no adelanta datos con el tiempo agotado y no llama a la API sin sesión.
- **E2E con la API simulada:**
  - `e2e/archive.spec.ts`: archivo con las dos políticas, cierre con el tiempo agotado, paginación, guardados, cuestionario, búsqueda con la consulta en la URL, «Ejecutar ahora» de Admin y política del archivo en ajustes.
  - `e2e/matrix.spec.ts`: matriz de accesibilidad y diseño adaptable.
  - `e2e/performance.spec.ts`: presupuesto de rendimiento.

## 2 sexies. Lanzamiento (M10)

- **Verificación en dos pasos** (`Auth/MfaTests`, PostgreSQL real, 7 pruebas):
  - La mesa exige el segundo factor y un lector puede activarlo.
  - El acceso en dos pasos con reto, la antirrepetición y los códigos de recuperación de un solo uso.
  - Los fallos cuentan para el bloqueo y un cambio de sello anula los retos pendientes.
  - Desactivar exige contraseña y código, y quita la mesa.
  - Renovar los códigos anula los viejos; el restablecimiento por un Admin, nunca sobre sí mismo.
  - El secreto y los códigos se guardan cifrados.
  - El TOTP de las pruebas es propio (`MfaHelpers`, RFC 6238), no el de Identity. Los clientes de la mesa (`ClientWithRoleAsync`) activan el segundo factor por la API.
- **Anonimización** (`Auth/AuditAnonymizationTests`, `DatabaseRoleTests`): al borrar cuentas se anonimizan sus filas y nada más. Ni el propietario con la variable de sesión activa puede cambiar otra columna o borrar, y el rol de ejecución solo lo consigue con la función.
- **IA:** `AiComponentTests` comprueba el modelo global, la prioridad del de cada operación y que el *fallback* de servidor no se envía a Haiku.
- **Limpieza:** `ClusteringAndCleanupTests` purga `daily_usage` de más de 13 meses y conserva el resto.
- **Frontend:** `auth.service.spec.ts` (acceso en dos pasos; el Bearer va a `/auth/mfa`), `mfa.service.spec.ts` y `role.guard.spec.ts`. E2E: `account-pages` (código tras la contraseña, error y entrada; activación con clave, enlace `otpauth` y códigos) y `admin` (sin segundo factor, la mesa lleva al perfil). La E2E del stack (`pipeline-flow`) activa el segundo factor del Admin desde la interfaz con un TOTP de Node (`e2e-fullstack/totp.ts`), comprobado con los vectores del RFC 6238.

## 3. E2E (flujos del brief)

Los 13 flujos y dónde se prueban (en *cursiva*, contra el stack real de Docker):

| # | Flujo | Pruebas |
|---|---|---|
| 1–3 | Registro → verificación por correo → login | *`e2e-fullstack/auth-flow`* (enlace real de Mailpit, cookie real) · `account-pages` |
| 4 | Edición del día | `reading` («portada») · *`auth-flow`* |
| 5 | Consumo de tiempo | `reading` («consumo», reloj acelerado) · *`auth-flow`* (latido abonado por el servidor) |
| 6 | Pausa y reanudación | `reading` («pausa») |
| 7 | Segunda pestaña | `reading` («segunda pestaña») |
| 8 | Agotamiento y cierre | `reading` («agotamiento») · `archive` (archivo compartido → cierre) |
| 9 | Archivo | `archive` (dos políticas, paginación, fecha desconocida) · *`pipeline-flow`* |
| 10 | Guardados | `archive` («guardados», también de una edición archivada) |
| 11 | Cuestionario | `archive` («cuestionario» y archivo sin límite) |
| 12 | Administración | `admin` (revisar, verificar, aprobar, preparar y publicar; rechazo con nota; conflicto de ajustes) · `archive` (ejecución manual, política del archivo) |
| 13 | Generación y publicación automática | *`e2e-fullstack/pipeline-flow`*: un Admin activa la aprobación automática y lanza triaje → generación → evaluación → publicación desde «Ejecuciones» con el proveedor guionizado; la edición nueva sale en `/hoy`, la sembrada de ayer en el archivo y la búsqueda encuentra la pieza |

**Matriz de accesibilidad y diseño adaptable** (`e2e/matrix.spec.ts`, desde M8):
- Pantallas: todas las del lector (`/hoy`, artículo, biblioteca, archivo, edición archivada, artículo archivado, búsqueda y cierre) y las diez de la mesa como Admin.
- Condiciones: 360, 768, 1280 y 1920 px, en claro y oscuro (144 pruebas).
- Criterios: axe sin violaciones `serious` ni `critical` (WCAG 2.2 AA), sin scroll horizontal y `noindex`.
- Las páginas públicas y de cuenta tienen su propia matriz.

**Presupuesto de rendimiento** (`e2e/performance.spec.ts`, proyecto `rendimiento` de Playwright):
- Se ejecuta solo y al final, para que otras pruebas no compitan por la CPU.
- Condiciones: red «Slow 4G» de Lighthouse por CDP (150 ms de RTT, 1,6 Mbit/s) y CPU 4× más lenta.
- Criterios: LCP < 2,5 s en `/`, `/hoy` y un artículo, y el JS que carga `/hoy` ≤ 200 kB gzip.
- El servidor estático de las pruebas comprime con gzip, como Caddy.
- La API simulada responde al instante; la latencia real del backend se suma en producción, aunque los datos de la ruta ya se piden en paralelo con su código.

## 4. Datos de prueba

- Seeds de test en código de test, nunca en migraciones de producción.
- `FakeAIProvider` determinista sobre `ScriptedAIProvider`, con fallos y salidas forzables por operación (salida inválida, rechazo, timeout).
- Stack de la E2E: `--seed-dev-edition` (fechada ayer con `DevSeed:EditionDaysAgo=1`) y `--seed-dev-pipeline` (fuente deshabilitada, cuatro efemérides de hoy y un Admin con contraseña aleatoria de un solo uso), vía `deploy/docker-compose.e2e.yml`.
- Feeds RSS de prueba servidos localmente.

## 5. CI (propuesto, GitHub Actions)

`backend: build + unit + integration (Testcontainers)` · `frontend: lint + unit + build` · `e2e: docker compose + Playwright` · `security: gitleaks, dotnet vulnerable packages, npm audit`. Un hito no se cierra con CI en rojo.

## 5 bis. Cómo ejecutar

```
cd backend  && dotnet test --solution MerienelBrief.slnx   # requiere Docker (Testcontainers)
# Evaluación con la API real de Anthropic (de pago; antes: ant auth login o $env:ANTHROPIC_API_KEY): $env:MERIENEL_LIVE_AI='1'; dotnet test --project tests/MerienelBrief.Api.IntegrationTests -- --filter-class '*LiveAiEvalTests'
# Ingesta real contra las fuentes (red; Wikidata necesita además $env:MERIENEL_LIVE_CONTACT_URL='https://…'): $env:MERIENEL_LIVE_SOURCES='1'; dotnet test --project tests/MerienelBrief.Api.IntegrationTests -- --filter-class '*LiveSourcesTests'
cd frontend && npm test
cd frontend && npm run check:contrast
cd frontend && npx ng build && npm run e2e     # Playwright + axe sobre el build de producción
# Stack completo (Docker + Mailpit + IA guionizada) y E2E de extremo a extremo. Necesita en deploy/.env
# E2E_ADMIN_EMAIL y E2E_ADMIN_PASSWORD, y un stack recién creado (el flujo 13 publica la edición de hoy):
docker compose --env-file deploy/.env -f deploy/docker-compose.yml -f deploy/docker-compose.mailpit.yml -f deploy/docker-compose.e2e.yml up -d --build --wait
cd frontend && npm run e2e:fullstack   # con E2E_ADMIN_EMAIL y E2E_ADMIN_PASSWORD en el entorno
```

**E2E (desde M2):** `frontend/e2e/` con Playwright y `@axe-core/playwright`. Sirven `dist/frontend/browser` con `e2e/static-server.mjs`, que reproduce el `try_files` del Caddyfile y envía su misma CSP. Cada prueba falla si la página registra errores en consola (incluidas violaciones de CSP). Cubren las páginas públicas en 360/768/1280/1920 px y temas claro/oscuro: axe sin violaciones `serious`/`critical` (WCAG 2.2 AA), sin desbordamiento horizontal, prerender (sin JavaScript), títulos, tema persistente sin destello, enlace de salto y 404. La API se simula por ruta.

**Cuentas (desde M3):**
- Integración (`MerienelBrief.Api.IntegrationTests/Auth`): flujos completos de registro, verificación, login, refresh (rotación, reutilización, carrera entre pestañas, 8 refresh concurrentes con el mismo token), logout, olvido/restablecimiento, cambio de contraseña, bloqueo, no enumeración, CSRF, atributos de la cookie, `no-store`, perfil y zona horaria, preferencias, exportación, borrado, rate limiting (host aparte con límite 3) y CORS. El correo se captura con `CapturingEmailSender` en lugar de SMTP.
- `EndpointAuthorizationTests` recorre todos los endpoints registrados: cualquiera que no esté en la lista blanca de públicos debe responder 401 sin token.
- E2E de interfaz (`e2e/account-pages.spec.ts`, API simulada): páginas de cuenta a 360/1280 px y 2 temas con axe, `noindex`, guard del perfil, errores por campo, reenvío de verificación, login → perfil → preferencias aplicadas → salida, y comprobación de que el token no se guarda en el almacenamiento del navegador. Las pruebas que provocan un 4xx a propósito lo declaran con `allowFailedRequests`; cualquier otro error de consola las hace fallar.
- **E2E del stack completo** (`e2e-fullstack/`, `npm run e2e:fullstack`): contra Docker (Caddy + API + PostgreSQL + Mailpit). Registro → enlace real leído de la API de Mailpit → verificación → login → atributos reales de la cookie → recarga con sesión recuperada → `no-store` en `/me` → salida; y cabeceras de seguridad en páginas y API. Desde M8, `pipeline-flow` recorre el flujo 13 con el Worker en `AI:Provider=Scripted`. Requiere el stack con `deploy/docker-compose.mailpit.yml` y `deploy/docker-compose.e2e.yml`, en un solo worker de Playwright y en orden; en CI lo levanta el job `docker` con secretos de un solo uso.

**Producción (desde M9):**
- `DatabaseRoleTests`: el rol de ejecución hace DML en los tres esquemas y escribe auditoría, pero 11 sentencias se rechazan con `42501`:
  - DDL, `TRUNCATE`, `CREATE SCHEMA` y `DROP TRIGGER`.
  - `UPDATE`, `DELETE` y `TRUNCATE` en `audit_logs`.
  - Escritura en el historial de migraciones.

  La operación es idempotente y la contraseña vieja deja de valer.
- `DataProtectionKeyTests`: claves guardadas cifradas; sin el certificado no se descifran; rotación con el certificado anterior; arranque rechazado sin certificado o con Base64 inválido.
- `QuartzClusterTests`: el latido del Worker sigue al scheduler y a la base.
- `SessionTests.Rotation_keeps_the_absolute_session_lifetime_from_login`.
- **Recuperación ante desastre** (`deploy/scripts/test-backup-restore.sh`, en CI tras la E2E del stack): copia verificada → `down -v` → stack nuevo con otra edición → `restore.sh` → vuelve la edición original.
- **Escaneo de imágenes** con Trivy en CI.
- La E2E del stack corre con el rol de ejecución, las claves cifradas y los contenedores endurecidos.

**Lighthouse:** se ejecuta a mano contra el stack Docker (`npx lighthouse@13.8.0 http://localhost:8080/<ruta>`), no en CI.

## 6. Criterio de "hecho" por funcionalidad

Código + pruebas al nivel adecuado + pruebas pasando (resultado real pegado en el informe del hito) + documentación actualizada + entrada en `CHANGELOG.md`.
