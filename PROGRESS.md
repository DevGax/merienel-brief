# Estado del proyecto

_Última actualización: 2026-12-17_

| Hito | Estado |
|---|---|
| M0 — Análisis y planificación | **Aprobado** por el propietario (2026-12-15) |
| M1 — Cimientos técnicos | **Completado** y fusionado en `main` (PR #1, CI en verde) |
| M2 — Identidad visual y sistema de diseño | **Completado** y fusionado en `main` (PR #2) |
| M3 — Autenticación y cuentas | **Completado** y fusionado en `main` (PR #3) |
| M4 — Lectura y límite de diez minutos | **Completado** y fusionado en `main` (PR #4) |
| M5 — Quartz, fuentes e ingesta | **Completado** y fusionado en `main` (PR #5). Fuentes A: EC, Eurostat y Wikidata (ADR-027) |
| M6 — Pipeline de IA y calidad editorial | **Completado** y fusionado en `main` (PR #6) con `FakeAIProvider`. **La ejecución real controlada queda aplazada** por decisión del propietario (coste) |
| M7 — Ediciones diarias y administración editorial | **Completado** y fusionado en `main` (PR #7) |
| M8 — Archivo, búsqueda y pulido de experiencia | **Completado** y fusionado en `main` (PR #8) |
| M9 — Producción | **Completado** y fusionado en `main` (commit `cd26247` y PR #9 con las correcciones de CI: imágenes web y PostgreSQL sin CVE altas, E2E de ajustes estable). CI en verde |
| M10 — Preparación del lanzamiento | **Completado** en la rama `feature/m10-lanzamiento`, pendiente de revisión y PR del propietario |

## Después de M9

- 2026-12-17 — `docs/MANUAL.md`: manual de ejecución y pruebas. La preparación del entorno de la demo y su `docker compose config` se han comprobado en local; el stack que levanta es el mismo de la E2E del CI (en verde), con otro nombre, puertos y subred.
- Decisiones del propietario sobre lo que quedaba: Haiku 5.5 configurable como IA de coste mínimo; cerrar A1, A2 y A3; aceptar A4; purgar `daily_usage`. Es el hito M10. El despliegue real, al final.

## M10 — Preparación del lanzamiento (rama `feature/m10-lanzamiento`)

### Implementado y verificado
- **Verificación en dos pasos (A1, ADR-035):**
  - TOTP con 10 códigos de recuperación, obligatorio para `Editor` y `Admin` y opcional para lectores.
  - Acceso en dos pasos con reto firmado de 5 min. Los fallos cuentan para el bloqueo y hay antirrepetición.
  - Sesión verificada (`refresh_tokens.mfa_verified_at`) y claim `amr=mfa` que exigen las políticas de la mesa, con 403 `mfa-required`.
  - Secretos cifrados con Data Protection (`ProtectedUserStore`). Restablecimiento por un Admin, auditado.
  - Interfaz: segundo paso en `/entrar`, sección «Verificación en dos pasos» en el perfil (clave, enlace `otpauth`, códigos descargables, renovar, desactivar), guard de la mesa que lleva al perfil y «Restablecer dos pasos» en *Usuarios*.
- **Anonimización de la auditoría (A2, ADR-034):** al borrar una cuenta, `app.anonymize_audit_subject` quita actor, IP y datos de sus filas sin romper el append-only. Queda una fila `account.deleted` sin datos personales.
- **Caddy sin root (A3, ADR-037):** UID 10001, sin ninguna capacidad, puertos bajos por sysctl del contenedor. Comprobado en un contenedor aislado con la imagen base (UID, capacidades a cero, sirve en el 80, escribe en `/data` y `/config`; sin el sysctl falla). El `chown` de los volúmenes antiguos (`OPERATIONS.md` §6) también se comprobó en un volumen desechable.
- **IA de coste mínimo (ADR-036):** `AI_MODEL` cambia el modelo de todas las operaciones (precios de Haiku 5.5 incluidos). El *fallback* de servidor solo va a los modelos que lo admiten. Estimación: ≈ 40 USD/mes con Opus frente a ≈ 1 USD/mes con Haiku (`AI_INTEGRATION.md` §3).
- **Purga de `daily_usage`** a 13 meses en la limpieza diaria.
- **Pruebas (2026-12-17, en local):**
  - Backend: 399 correctas, 0 errores, 8 omitidas (IA real y las que ya se omitían).
  - Frontend: formato, contraste (76 combinaciones), 58 pruebas unitarias, compilación de producción dentro del presupuesto (359,68 kB de 360 kB) y 228 E2E correctas.
  - Los dos TOTP de prueba (C# y Node) coinciden con los vectores del RFC 6238.

### Sin verificar todavía
- **Imágenes Docker reales y E2E del stack** (`pipeline-flow` con el alta del segundo factor): exigen descargar `golang:1.27.5-alpine3.24` para compilar Caddy. Correrán en el CI de la PR, igual que Trivy.
- La calidad de los textos con Haiku 5.5: la ejecución real con la API sigue aplazada.
- Revisión legal de privacidad y términos.

### Riesgos
- Si se pierden el móvil y los códigos de recuperación del único Admin, hay que crear otro Admin por consola (`--grant-role`) para restablecerlo (`OPERATIONS.md` §3).
- Al actualizar un despliegue anterior hay que cambiar el dueño de los volúmenes de Caddy una vez (`OPERATIONS.md` §6); si no, Caddy no puede guardar certificados.
- A4 (sin TLS entre API/Worker y PostgreSQL) queda como riesgo aceptado mientras la base esté en el mismo host.
- El presupuesto de carga inicial queda casi al límite (359,68 de 360 kB): lo próximo que entre en la carga inicial obligará a recortar o a revisar el presupuesto.

## M9 — Producción

### Implementado y verificado
- **Despliegue de producción** (ADR-033):
  - Overlay `deploy/docker-compose.prod.yml` con Production, TLS automático de Caddy (`SITE_ADDRESS`, `ACME_EMAIL`), puertos 80/443/443-udp y límites de memoria.
  - Comprobado en local con `SITE_ADDRESS=localhost`: HTTP da 308 a HTTPS; TLS 1.3 con HTTP/2 y `alt-svc h3`; TLS 1.0 y 1.1 rechazados; HSTS y todas las cabeceras.
  - `/openapi` y `/health` no salen por Caddy; la administración da 401 sin token.
- **Copias** (servicio `backup`): `pg_dump` diario con SHA-256, retención y restauración de prueba de cada copia; además `restore.sh` y `test-backup-restore.sh`, que corre en CI.
- **Rol de ejecución** `merienel_app`, solo de datos (ADR-031); el migrador es el único que usa el propietario.
- **Claves de Data Protection cifradas** con certificado, con rotación (ADR-032).
- **Contenedores endurecidos:** solo lectura, `cap_drop: ALL` y `no-new-privileges`. Salud del Worker (latido) y del web.
- **`init-env.sh`**: genera secretos y certificado sin pisar valores. CI lo usa.
- **Revisión OWASP ASVS nivel 2** (`docs/SECURITY_REVIEW.md`):
  - 6 hallazgos corregidos, entre ellos la sesión que no caducaba si se usaba: ahora dura 30 días absolutos.
  - 4 abiertos con mitigación (A1: sin segundo factor en la administración).
- **Trivy** en CI, fijado por digest.
- **`docs/OPERATIONS.md`**: requisitos, primer despliegue, IA, copias y restauración, actualización y vuelta atrás, logs, rotación de secretos, incidencias y retención.

### Resultados reales de pruebas (2026-12-17)
- Backend Release: **391 pruebas, 383 correctas, 0 fallidas, 8 omitidas** (las mismas de M8: API real de Anthropic y fuentes en vivo). Compilación sin avisos.
- Nuevas:
  - `DatabaseRoleTests` 14/14.
  - `DataProtectionKeyTests` 3/3.
  - Latido del Worker en `QuartzClusterTests`.
  - `SessionTests.Rotation_keeps_the_absolute_session_lifetime_from_login`.
- Stack E2E recreado desde cero, con rol de ejecución, claves cifradas y contenedores endurecidos:
  - Todos los servicios `healthy`.
  - **E2E del stack 3/3.**
  - La única clave de Data Protection en la base está cifrada (`encryptedSecret`).
- **Recuperación ante desastre** (`test-backup-restore.sh`):
  - Copia de 156 KB verificada (8 migraciones, 12 categorías, 2 usuarios, 2 ediciones, 10 artículos, 5 auditorías, 8 jobs).
  - Tras `down -v`, el stack nuevo publicó otra edición (`01a28385…`).
  - Al restaurar volvió la original (`01a28384…`).
- Stack de producción en local con el certificado obligatorio:
  - Todos los servicios `healthy` y sin el aviso de claves sin cifrar.
  - Copia manual verificada.
  - `--grant-role` con una cuenta o un rol inexistentes da un error claro y código 1.
- Dependencias: `dotnet list package --vulnerable --include-transitive` sin vulnerabilidades; `npm audit` 0.
- `init-env.sh`: crea el fichero con permisos 600 y rellena los 5 secretos. La segunda pasada no cambia nada (`cmp`). El PFX generado lo carga .NET en el stack.

### Problemas encontrados y resueltos
- **La sesión no caducaba si se usaba:** cada rotación del refresh token sumaba 30 días. Ahora la rotación hereda la caducidad del login.
- **E2E del pipeline dependiente de la hora:**
  - Si la prueba arrancaba cerca de las :15, la agrupación programada convertía una efeméride de la semilla en historia.
  - El triaje la generaba como `News`, que nunca se aprueba sola, y la edición salía reducida.
  - Solución: en la E2E el Worker no tiene disparos programados; solo los manuales de la prueba.
- **Git Bash convertía `/CN=…` en una ruta de Windows** y `openssl req` fallaba. Ahora va `MSYS2_ARG_CONV_EXCL` en `init-env.sh` y `MSYS_NO_PATHCONV` en los scripts de copia. En Linux no influye.
- **El primer latido del Worker** se emitía antes de arrancar Quartz y registraba un falso «no sano». Ahora espera al primer intervalo.
- **`--grant-role` con datos erróneos** terminaba como fallo inesperado con traza. Ahora da un mensaje claro.
- **Documentación desalineada:** `SECURITY.md` describía un render HTML con sanitizador que no existe y una retención de logs de 30 días; ahora describe el render real y la rotación por tamaño. También se corrigió la purga «pendiente» de `DATABASE.md`.

### Pendiente / no verificado
- **Despliegue en el servidor real del propietario:** no hay acceso desde aquí. Está verificado en local con el overlay de producción y `localhost`, pero no con un dominio real ni Let's Encrypt.
- **Trivy no se ha ejecutado en local** (exigía descargar su imagen). Correrá en el primer CI de esta rama; si encuentra CRITICAL/HIGH con arreglo, el job falla.
- La sintaxis del workflow de CI no se validó con un parser YAML en local.
- Abiertos de la revisión: A1 (segundo factor en la administración), A2 (anonimizar la auditoría al borrar una cuenta), A3 (Caddy como root sin capacidades) y A4 (sin TLS interno con PostgreSQL).
- No hay purga automática de `daily_usage` (objetivo de 13 meses).
- Sigue aplazada la ejecución real con la API de Anthropic (M6).
- Revisión legal de privacidad y términos.

### Riesgos
- Copias externas: el stack solo guarda copias en el propio servidor. Sacarlas fuera y cifradas es responsabilidad del propietario (`OPERATIONS.md` §5).
- Perder `deploy/.env` (certificado de Data Protection) solo invalida los enlaces de correo pendientes, pero hay que guardarlo cifrado aparte.
- Hasta que haya MFA, una contraseña de Admin robada da acceso completo a la administración. Lo limitan el bloqueo, los límites de intentos, la auditoría y la sesión absoluta.

## M8 — Archivo, búsqueda y pulido de experiencia (rama `feature/m8-archivo-busqueda`)

### Implementado y verificado
- **Archivo:**
  - Política `sharedDailyBudget` | `unlimited` en los ajustes editoriales (auditada; por defecto `Archive:ReadingPolicy`).
  - API `GET /archive/editions`, `/archive/editions/{date}` y `/archive/articles/{slug}`.
  - Sesiones `Archive` que descuentan del mismo presupuesto, o lectura sin reloj con `unlimited`.
  - Pantallas `/archivo`, `/archivo/:fecha` y `/archivo/:fecha/:slug`.
  - Biblioteca y cierre enlazan al archivo.
- **Búsqueda:**
  - Texto completo en español con raíces y sin tildes: `search_vector` generada, GIN, `unaccent`.
  - `GET /search` con límite por usuario.
  - Pantalla `/buscar` con la consulta en la URL.
- **Flujo 13 de extremo a extremo:**
  - Proveedor `Scripted` (sin red ni coste; prohibido en Production).
  - Semillas `--seed-dev-pipeline` y `DevSeed:EditionDaysAgo`.
  - Botón «Ejecutar ahora» para Admin en *Ejecuciones*.
  - `deploy/docker-compose.e2e.yml` y `e2e-fullstack/pipeline-flow.spec.ts`. En CI, Admin con contraseña aleatoria de un solo uso.
- **Accesibilidad, diseño adaptable y modo oscuro:**
  - Matriz E2E de todas las pantallas del lector y de la mesa a 4 anchos y 2 temas.
  - Corregidos: la cabecera a 768 px, la mesa a 360 px y las tablas desplazables sin acceso por teclado.
- **Rendimiento:**
  - Proyecto Playwright `rendimiento` (Slow 4G + CPU 4×).
  - Precarga solo de Newsreader.
  - El guard de lectura adelanta el código y los datos de la ruta.
- **Documentación:**
  - ADR-030.
  - `API.md`, `DATABASE.md`, `AI_INTEGRATION.md`, `CONTENT_PIPELINE.md`, `PRODUCT.md`, `SECURITY.md`, `TESTING.md` (tabla de los 13 flujos) y `UX_UI.md` actualizados.

### Resultados reales de pruebas (2026-12-17)
- `dotnet build MerienelBrief.slnx -c Release`: 0 errores.
- `dotnet test --solution MerienelBrief.slnx -c Release`: **372 pruebas, 364 correctas, 0 errores, 8 omitidas** (por diseño: fuentes en vivo e IA real).
  - Integración: 217, de ellas 9 nuevas (archivo, búsqueda, semilla → pipeline → publicación, y proveedor guionizado).
- Frontend:
  - `npm test`: 53/53 (16 ficheros).
  - `ng build`: inicial 352,33 kB (95,71 kB transferidos), sin avisos.
  - `npx playwright test`: **225/225**.
    - 221 funcionales, de ellas 144 de la matriz y 10 del archivo y la búsqueda.
    - 4 de rendimiento.
  - `check:contrast` correcto.
  - Prettier sin cambios (`--end-of-line auto` en Windows).
  - `npm audit --omit=dev`: 0 vulnerabilidades.
  - `dotnet list package --vulnerable`: ninguno.
- **Stack completo** en un proyecto Docker aislado: `npm run e2e:fullstack` **3/3**.
  - Registro → correo → acceso.
  - Cabeceras de seguridad.
  - Flujo 13: triaje → generación → evaluación → publicación desde la interfaz, con la edición de ayer en el archivo y la búsqueda encontrando la pieza nueva.
- **Presupuesto de rendimiento** (3 ejecuciones aisladas):

  | Medida | Resultado |
  |---|---|
  | LCP de `/` | 860–904 ms |
  | LCP de `/hoy` | 2316–2432 ms |
  | LCP de un artículo | 2280–2384 ms |
  | JS de `/hoy` | 114 kB gzip (límite 200 kB) |

### Problemas encontrados y resueltos
- **Error real anterior a M8:** en carga en frío, el guard de lectura pedía `/reading/status` antes de restaurar la sesión, recibía 401 y dejaba pasar sin comprobar el agotamiento. Ahora espera a la sesión.
- **Proveedor guionizado:**
  - Todos los temas caían en la misma sección: las secciones ahora rotan.
  - Los borradores eran idénticos y la evaluación los marcaba como duplicados: titular y resumen dependen ahora del documento.
- `DevPipelineSeeder` necesita `UserManager`, que el Worker no registra: se registra con las cuentas, solo en la API.
- **Prueba de M7 dependiente del orden:** `Eight_simultaneous_publications…` contaba una fila de auditoría de otra prueba de su clase (la auditoría no se borra) y fallaba solo en Release. Ahora cuenta solo las filas creadas durante la prueba, con la misma exigencia.
- **LCP de `/hoy`** en 2,7 s:
  - Quitar la precarga de Inter lo bajó a 2,45 s.
  - Adelantar código y datos desde el guard, a 2,3–2,4 s.
  - Se probó `font-display: optional` en la itálica: sin mejora, revertido.

### Pendiente / no verificado
- gitleaks no está instalado en local: lo ejecuta CI. Revisión manual de los ficheros cambiados sin hallazgos.
- Lighthouse a mano contra el stack de Docker: no ejecutado en M8. El presupuesto se mide con Playwright.
- Ejecución real de M6 con la API de Anthropic: sigue aplazada.

### Riesgos
- El LCP de `/hoy` tiene poco margen (70–180 ms) y la API simulada responde al instante: puede fallar de forma intermitente en un runner de CI más lento. Siguiente palanca: subconjuntos de las fuentes.
- La búsqueda solo entiende español.
- La E2E del pipeline necesita un stack recién creado: consume las efemérides de hoy y publica la edición.

## M7 — Ediciones diarias y administración editorial (rama `feature/m7-revision-editorial`)

### Implementado y verificado
- **Dominio:** `EditionComposer` (reglas de composición, prioridades, motivos), `DailyEdition.RecordRationale`/`ResetComposition`, `Article.Edit` y `ArticleWorkflow.RecordEdit`, `EditorialSetting` versionado, `JobKind.PrepareEdition`/`PublishEdition`.
- **Aplicación:** `EditionPreparationService` y `EditionScheduleService` (caducidad, composición, reducida, respaldo), `EditionPublisher` con cerrojo global y afirmaciones cargadas, `EditorialSettingsStore` leído por todo el pipeline, servicios de administración de artículos, ediciones, ajustes y resumen.
- **Infraestructura:** jobs Quartz `prepare-edition` (21:00) y `publish-edition` (00:00), `AdminUsersService` (rol, bloqueo con revocación de sesiones), login/refresh rechazan bloqueados, migración `EditorialAdministration`.
- **API:** controladores de artículos, ediciones, resumen/IA, ajustes y usuarios (ver `docs/API.md`); `settings-version-conflict` → 409.
- **Frontend:** panel `/admin` en carga diferida (resumen, artículos y revisión, ediciones y detalle, ejecuciones, IA, auditoría, fuentes en solo lectura, ajustes, usuarios), `roleGuard`, enlace «Redacción».
- **Documentación:** ADR-029; `API.md`, `CONTENT_PIPELINE.md`, `DATABASE.md`, `SECURITY.md`, `TESTING.md` y `UX_UI.md` actualizados.

### Resultados reales de pruebas (2026-12-16)
- `dotnet build MerienelBrief.slnx -c Release`: 0 advertencias, 0 errores.
- `dotnet test --solution MerienelBrief.slnx`: **363 pruebas, 355 correctas, 0 errores, 8 omitidas** (las 8 por diseño: fuentes en vivo e IA real). Dominio 155; integración 208, de ellas 33 nuevas en `Editorial/`.
- **Criterio «revisar → aprobar → preparar → publicar»:** cumplido por API (`An_editor_reviews_approves_prepares_and_publishes_todays_edition`) y por interfaz (`e2e/admin.spec.ts`, API simulada).
- **Criterio «dos publicaciones simultáneas no duplican»:** cumplido con 8 simultáneas (4 por API y 4 por el servicio del job): una edición publicada, cada artículo publicado una vez y una sola publicación auditada o registrada. Además, 6 preparaciones simultáneas crean una sola edición.
- **Criterio «fallback con pocos contenidos»:** cumplido (`With_too_little_content_yesterdays_edition_stays_and_the_desk_is_warned`, y la reducida con 3 piezas).
- Frontend: `npm test` 44/44 (13 ficheros); `npx playwright test` **73/73** (6 nuevas del panel, con axe); `check:contrast` correcto; Prettier sin cambios de estilo; `npm audit --omit=dev`: 0 vulnerabilidades.

### Problemas encontrados y resueltos
- En M6 `EditionPublisher` no cargaba las afirmaciones: la puerta de afirmaciones clave sin respaldo no veía ninguna. Corregido y cubierto.
- El JSON guardado (ajustes, motivos, detalles de jobs) escribía enums como números; ahora como texto camelCase.
- El bundle inicial pasó de 348,80 kB a 350,52 kB (carga diferida del router y enlace de la cabecera) y superó el aviso de 350 kB. Por decisión del propietario, el aviso sube a 360 kB (el error sigue en 500 kB); `ng build` ya no avisa.
- La E2E a 360 px detectó que el cuarto enlace de la cabecera («Redacción») sacaba de pantalla el selector de tema; la navegación se parte en dos filas en móvil estrecho.

### Pendiente / no verificado
- CRUD de categorías, regeneración de artículos y gestión de fuentes desde el panel (la página de fuentes es de solo lectura).
- La E2E del stack completo no recorre aún el panel; el flujo con backend real está cubierto en integración.
- Ejecución real de M6 con la API de Anthropic: sigue aplazada.

### Riesgos
- Con la aprobación automática desactivada, sin un editor no hay ediciones nuevas: se mantiene la vigente y el panel lo avisa.
- Los valores de composición son una decisión de producto (ADR-029) y conviene revisarlos con contenido real.

## M6 — Pipeline de IA y calidad editorial (rama `feature/m6-generacion`)

### Implementado y verificado
- **Dominio:**
  - `ArticleClaim`/`ClaimEvidence`: estados `Pending/Supported/Partial/Unsupported/Contradicted`. Un «respaldada» sin evidencia pasa a `Unsupported`.
  - `Article`: origen (historia o tema), versión de prompts, sensibilidad, puntuación y fuentes enlazadas a su entrada.
  - `ArticleWorkflow` no deja aprobar ni publicar con afirmaciones clave sin respaldo (`unbacked-key-claims`).
  - Triaje en `StoryCluster` y `TopicBacklogItem`, y próximo aniversario con 29 de febrero.
  - `QualityScoring`: puertas, pesos, umbrales y rangos de lectura por tipo.
  - `TextMetrics`: Fernández-Huerta y solapamiento literal.
  - `QualityEvaluation`, `AiUsageRecord`, y `Slug.FromText`.
- **Aplicación:**
  - `IAIProvider` (JSON con esquema y texto con citas) y `IAiUsageLedger`.
  - `BudgetGuardedAIProvider`: límites diario, mensual, por ejecución y aviso al 80 %.
  - `AiSchemas`/`AiOutputRules`: esquemas estrictos y reglas del dominio.
  - `AiCalls`: un reintento ante salida inválida y lectura de veredictos con citas.
  - Prompts versionados por hash e incrustados (`triage`, `facts`, `draft`, `verify`, `evaluate`), con instrucción anti-inyección.
  - Servicios `TriageService`, `GenerationService` y `EvaluationService`.
- **Infraestructura:**
  - `AnthropicAIProvider` con el SDK oficial 13.21.0, por el endpoint beta, con esfuerzo y `max_tokens` por operación.
  - Documentos con citas en la verificación y *fallbacks* de rechazo del servidor activados.
  - Rechazo, truncado y errores del SDK traducidos a resultados tipados.
  - `AiUsageLedger` en su propio contexto.
  - `AddAiProvider` con `ValidateOnStart` (solo el Worker), y tres jobs Quartz con cron configurable.
- **Persistencia:** migración `AiGenerationPipeline`: `article_claims`, `claim_evidence`, `quality_evaluations`, `ai_usage_records`, columnas de triaje, y origen y calidad de los artículos.
- **Despliegue:** variables `AI_PROVIDER` (`Disabled` por defecto), `ANTHROPIC_API_KEY` y límites de presupuesto en compose y `.env.example`, solo para el Worker.
- **Documentación:** ADR-028; `AI_INTEGRATION.md` reescrito con el estado real; `CONTENT_PIPELINE.md`, `DATABASE.md`, `SECURITY.md` y `TESTING.md` actualizados.

### Resultados reales de pruebas (2026-12-16)
- `dotnet build MerienelBrief.slnx -c Release`: 0 advertencias, 0 errores (`TreatWarningsAsErrors`).
- `dotnet test --solution MerienelBrief.slnx`, dos ejecuciones seguidas: **313 pruebas, 305 correctas, 0 errores y 8 omitidas**.
  - Las 8 omitidas lo son por diseño: 5 de fuentes en vivo y 3 de IA real.
  - Dominio: 138 (34 nuevas). Integración: 175.
  - Las de M6 en integración son 29: pipeline 15, componentes 7, límite de IA y composición del Worker 3, y conjunto de evaluación 4 (1 se ejecuta y 3 se omiten sin `MERIENEL_LIVE_AI`).
- **Criterio «pipeline completo con `FakeAIProvider`»:** cumplido. `AiPipelineTests` recorre triaje → generación → evaluación sobre PostgreSQL real. Comprueba la trazabilidad afirmación → pasaje → entrada → fuente, el presupuesto (diario y por ejecución), los fallos y los descartes.
- **Criterio «ningún artículo sin fuentes llega a `Approved`»:** cumplido y probado en tres capas.
  - Las puertas de `ArticleWorkflow` (de M4 y la nueva de afirmaciones clave).
  - El rechazo de `QualityScoring` sin fuentes.
  - Dos pruebas de integración en las que el artículo no se aprueba ni con `AutoApprove` activo, cuando la verificación niega el respaldo o cuando falla.
  - **Mutación:** quitar la puerta de `ArticleWorkflow` hace fallar su prueba de dominio. Quitar también la de `QualityScoring` hace fallar las dos de integración. Restaurado después.
- **Criterio «ejecución real controlada con trazabilidad»:** **no ejecutado**. Hace falta la aprobación de presupuesto y credenciales del propietario. La prueba está lista (`LiveAiEvalTests`, coste estimado de menos de 0,5 USD y tope duro de 1 USD).
- `dotnet list package --vulnerable --include-transitive`: ninguna.
- gitleaks 8.30.1 sobre `backend/src`, `backend/tests`, `docs`, `deploy/docker-compose.yml` y `deploy/.env.example`: sin hallazgos.
- `docker compose config` con `.env.example`: las variables de IA del Worker se resuelven (`AI__Provider: Disabled`).

### Problemas encontrados y resueltos
- Nombres del SDK distintos de lo esperado (`BetaUserMessageParam`, `Effort.Xhigh`, `ApiEnum` en `Anthropic.Core`): comprobados compilando contra el paquete.
- La migración generaba `triage_status DEFAULT ''`, que viola su CHECK: corregido a `'Pending'`.
- El registro de uso de la verificación apuntaba a un artículo aún sin guardar (FK): el artículo se guarda antes de verificar.
- Si el presupuesto cortaba la verificación, la ejecución contaba 0 artículos creados: se separan el resultado y la parada.
- La prueba de clúster de M5 fallaba porque sus nodos no registraban el proveedor de IA que ahora necesita el pipeline: se añade `AddAiProvider` como en el Worker.
- Además, una prueba nueva comprueba que la composición del Worker se construye con validación de DI.
- Una ejecución que solo encontraba el presupuesto agotado terminaba `Failed`. `CONTENT_PIPELINE.md` §8 pide `Skipped` con motivo: corregido y probado.

### Pendiente / no verificado
- **Ejecución real con la API de Anthropic** (criterio de aceptación de M6): pendiente de aprobación de presupuesto y credenciales.
- Conjunto de evaluación de unos 50 dossiers reales revisados por personas: necesario antes de activar `AutoApprove`. Hoy hay 3 casos.
- Message Batches, prompt caching y un cortacircuitos entre ejecuciones (M8).
- Aviso de presupuesto en el panel de administración (M7); hoy solo va al log.
- Sigue lo pendiente de M5: outbox del correo, anonimizar el actor de `audit_logs`, salud del Worker y el aviso de `data_protection_keys`.

### Riesgos
- **Dossiers breves:** los extractos de RSS y las etiquetas y descripciones de Wikidata, sin scraping, dan pocos hechos. Muchas piezas pueden quedar cortas para su rango de lectura o ir a revisión por afirmaciones sin respaldo. Enriquecer el dossier con fuentes licenciadas es la mejora prioritaria.
- Un tema sin entrada de fuente no se genera.
- El presupuesto es un límite blando por llamada (una llamada puede rebasarlo como mucho en su coste) y se cuenta en días UTC.
- Con `AutoApprove=false`, nada llega a `Approved` sin un editor. El panel de revisión llega en M7, así que hasta entonces no habrá ediciones automáticas con contenido generado.
- Las fuentes A están sobre todo en inglés: la calidad de la redacción en español solo se sabrá con la ejecución real.

## M5 — Quartz, fuentes e ingesta (rama `feature/m5-ingesta`)

### Implementado y verificado
- **Dominio:** `ContentSource` (licencia como dato, habilitar exige licencia verificada, intervalo de 15 a 1440 min, backoff exponencial hasta 24 h, deshabilitado automático al 5.º fallo), `SourceItem` (URL canónica, texto plano, huella SHA-256, sin cuerpo en `MetadataOnly`), `StoryCluster` (ventana de 72 h), `JobRun`, `AuditLog`/`AuditActor`, `TopicBacklogItem` (efemérides con fecha validada y referencias https).
- **Persistencia:** migraciones `IngestionAndScheduling` y `WikidataEphemerides` (conector nuevo en el `CHECK` y fuente sembrada). La primera crea `content_sources`, `source_items`, `story_clusters`, `content_generation_runs`, `audit_logs` (append-only por trigger), `topic_backlog` (GIN `pg_trgm`), las tablas `quartz.qrtz_*` (idénticas al script oficial: columnas y 16 índices) y el seed de fuentes.
- **Pipeline (Application):** `IngestionService`, `ClusteringService` (hash idéntico o similitud de titular ≥ 0,5), `CleanupService` (items > 30 d no usados, clusters vacíos, sesiones de lectura > 90 d, refresh tokens caducados), `PipelineRunner` + `JobRunLedger` (reserva con `INSERT … ON CONFLICT DO NOTHING`, ejecuciones abandonadas, cierre siempre registrado).
- **Quartz (ADR-025):** `AdoJobStore` PostgreSQL en clúster, tres jobs `[DisallowConcurrentExecution]` con cron configurable, misfire `FireAndProceed`. El Worker ejecuta; la API solo encola (scheduler no iniciado; 503 si ningún Worker registró el job).
- **Conectores (ADR-026):** `HttpSourceConnector` (User-Agent con contacto, condicionales, 5 MB, 30 s), `FeedReader` (RSS/Atom sin DTD ni entidades externas), `OnThisDayReader` (sin el extracto CC BY-SA), `WikidataOnThisDayReader` (ADR-027: SPARQL 1.1 contra WDQS v2, hechos y nacimientos del día solo en calendario gregoriano, idioma validado), `SourceHttpHandler` (solo direcciones públicas en cada conexión: defensa SSRF y frente a DNS rebinding).
- **Fuentes:** EC sala de prensa y Eurostat (CC BY 4.0) y Wikidata efemérides (CC0, leída en su aviso oficial el 2026-12-16), las tres verificadas y habilitadas. Las efemérides de Wikimedia (texto CC BY-SA) siguen registradas y **deshabilitadas**, sustituidas por Wikidata.
- **API de administración:** `/admin/sources` (alta, licencia, habilitar y deshabilitar), `/admin/runs`, `/admin/jobs/{jobKey}/trigger` (`Idempotency-Key`), `/admin/audit-logs`. Políticas Admin/Editor, límite por usuario, `no-store`, auditoría con actor, rol, IP y correlación. Comando `--grant-role <email> <Rol>` (auditado).
- **Stack:** servicio `worker` en compose (escalable, `INGESTION_CONTACT_URL` obligatoria, parada ordenada de 60 s); CI actualizado.

### Resultados reales de pruebas (2026-12-15; Wikidata, 2026-12-16)
- `dotnet build -c Release`: 0 advertencias, 0 errores (`TreatWarningsAsErrors`).
- `dotnet test --solution MerienelBrief.slnx` tras añadir Wikidata: **250 pruebas, 245 correctas, 0 errores y 5 omitidas** (las 5 en vivo, por diseño) en 2 ejecuciones seguidas. Dominio 104 e integración 146. Las de M5 en integración son 79: idempotencia 5, ingesta 10, agrupación/limpieza/auditoría 4, API de administración 9, clúster 4, conector 42 y en vivo 5. Antes de Wikidata eran 237/233/0/4 en 3 ejecuciones.
- **Clúster:** prueba con dos schedulers en el mismo proceso y el mismo JobStore: 16 disparos ejecutados 16 veces, ningún disparo repetido, concurrencia máxima 1 y ambos nodos participando. **Prueba de mutación:** sin `UseClustering` falla 3 de 3 veces (concurrencia 2); con él pasa 3 de 3.
- **Ingesta real en Docker** (stack aislado `merienel-m5e2e`, imágenes con nombre propio para no tocar las locales, 2 Workers, cron de prueba cada minuto): EC 10 items y Eurostat 11; 21 items agrupados en 21 clusters (noticias distintas); 0 ejecuciones duplicadas; ambos nodos en `qrtz_scheduler_state`. Al parar un Worker, el otro siguió ejecutando todos los ciclos y el nodo caído salió del clúster. Stack retirado con `down -v` e imágenes de prueba borradas.
- **En vivo con el conector real** (`MERIENEL_LIVE_SOURCES=1`): 4/4 (EC, Eurostat, efemérides de Wikimedia y la candidata Our World in Data), también tras añadir la defensa SSRF.
- **Wikidata contra el servicio real:** la consulta exacta que genera el código (extraída de `WikidataOnThisDayReader.BuildUri`) se ejecutó contra `query-next.wikidata.org` desde el navegador el 2026-12-16: HTTP 200, 0,66 s, 16,8 KB y 30 resultados (18 hechos y 12 nacimientos, de Beethoven al Motín del té). El fixture de la prueba reproduce la forma de esa respuesta. Con un contacto genérico (`example.org`), el servicio responde **403** («Please give a real contact address in your User-Agent»).
- **En vivo con el conector real y Wikidata** (2026-12-16, con la URL del repositorio como contacto, autorizado por el propietario): **5/5** (EC, Eurostat, Wikidata, Wikimedia y Our World in Data). Todas las entradas de Wikidata llegan con fecha y pasan las reglas de `SourceItem`.
- `dotnet list package --vulnerable --include-transitive`: ninguna. gitleaks 8.30.1 sobre `backend/src`, `backend/tests` y `docs`: sin hallazgos (en `deploy/` solo marca `deploy/.env`, local e ignorado por git). Frontend sin cambios en este hito.

### Problemas encontrados y resueltos
- Nombres de la API de Quartz 4 distintos de los recordados (`IQuartzBuilder`, `Exists`, `CronExpression.TryParse`, `WithMisfireInstruction`, `ScheduleJob(…, ScheduleJobOptions, …)`, `GetMetadata`): se comprobaron en la documentación XML del paquete 4.10.0.
- Quartz tomaba el `TimeProvider` de DI, que en pruebas es el reloj editorial manipulado: se fija `TimeProvider.System`.
- `ChangeTracker.Clear()` tras un fallo desconectaba las demás fuentes pendientes y la ejecución en curso: cada fuente se recarga por id y la ejecución se vuelve a adjuntar antes de cerrarla.
- `MaxCharactersFromEntities = 0` significa «sin límite» en `XmlReaderSettings`: se fija a 1024.
- Un índice único en `canonical_url` habría descartado efemérides distintas que citan la misma página: índice no único y deduplicación por URL solo en feeds.
- Una prueba nueva destapó que un RSS sin versión lanzaba `NotSupportedException` y la ejecución acababa en error en lugar de contar como fallo de la fuente: se traduce a `SourceFetchException`.
- El log de peticiones anotaba 500 en errores ya traducidos a 404/422: se registra antes del manejador de excepciones.
- SECURITY.md prometía un bloqueo de IPs privadas en el cliente de ingesta que no existía: se implementó (`SourceHttpHandler`) en lugar de rebajar el documento.
- La primera versión de la prueba de clúster pasaba también sin clúster (no detectaba nada): se rehízo para que el segundo nodo arranque mientras el primero ejecuta, y se comprobó con la mutación.

### Pendiente / no verificado
- Panel de administración en Angular: no forma parte de M5. Solo existe la API; el panel llega con la revisión editorial (M7).
- Outbox persistente del correo con Quartz (ADR-022 lo dejaba para M5): no se ha hecho; sigue la cola en memoria.
- Anonimizar el actor de `audit_logs` al borrar una cuenta: necesita una función `SECURITY DEFINER` (ADR-025).
- Salud del Worker: sin endpoint HTTP; se observa por `qrtz_scheduler_state` y `/admin/runs`.
- El aviso «relation app.data_protection_keys does not exist» en el arranque de las pruebas sigue sin investigar (ruido de M3).

### Riesgos
- Wikidata: los hechos con fecha registrada en calendario juliano no aparecen en ningún día (se prefiere perderlos a fecharlos mal), y entre los resultados hay temas que no encajan con la línea editorial (sucesos violentos, finales deportivas, páginas «Anexo:») que el triaje de M6 y M7 tendrá que filtrar. WDQS v1 se retira en junio de 2027; ya se usa v2.
- Las fuentes A disponibles publican sobre todo en inglés (el feed «es» de la Comisión trae en inglés lo no traducido): la redacción de M6 trabajará a partir del inglés.
- Si una fuente cambia de formato, se deshabilita sola al 5.º fallo: hay que vigilar `/admin/sources`, porque todavía no hay alertas.
- La similitud de titulares es léxica: noticias de un mismo tema con titulares muy distintos quedan en clusters separados hasta el triaje con IA (M6).

## M4 — Lectura y límite de diez minutos (rama `feature/m4-lectura`)

### Implementado y verificado
- **Dominio:** `Article` (secciones, fuentes https, preguntas, datos clave, tiempo de lectura a 200 ppm), `ArticleWorkflow` con tabla de transiciones y puertas de publicación (sin muestra, con fuentes, `News` con fuente principal, con datos clave), `EditorialReview`, `DailyEdition` (un solo `Lead`, solo artículos aprobados/publicados), `DailyUsage` (abono con hueco máximo de 25 s y tope de 20 s por latido, sesión activa única, relevo, pausa, agotamiento), `ReadingSession` (secuencia idempotente), `UsageCalendar` (día de uso y reinicio por zona horaria efectiva), historial, guardados y respuestas.
- **Persistencia:** migración `ReadingAndEditions` (12 tablas nuevas, enums como texto con `CHECK`, `text[]`, índice parcial «una sola edición publicada»). Concurrencia con `INSERT … ON CONFLICT` + `SELECT … FOR UPDATE` en orden sesión → uso (ADR-023).
- **API:** `GET /editions/current`, `GET /editions/current/articles/{slug}`, `GET /reading/status`, `GET /reading/closing-summary`, `POST /reading-sessions`, `…/heartbeats`, `…/pause`, `GET /me/history`, `GET/PUT/DELETE /me/saved`, `POST /articles/{id}/questions/{qid}/answer`. Política `RequireReader`, límite `reading` por usuario, `no-store`, 403 `daily-limit-reached`, 404 sin revelar recursos ajenos. La exportación de datos incluye la lectura.
- **Edición de demostración:** 6 artículos en español con fuentes reales (`Seed/dev-edition.json`), publicados por `ArticleWorkflow` y `EditionPublisher` con `--seed-dev-edition` (rechazado en Production con código 2, comprobado). En Docker la ejecuta el migrador del overlay de desarrollo/E2E (ADR-024).
- **Frontend:** `/hoy` (portada con fecha, nº de edición, pieza principal, rejilla, filtro por categoría que solo cambia la vista, marca de leído, estado vacío), `/hoy/:slug` (Markdown restringido sin `innerHTML`, contexto, datos, fuentes, preguntas con primera respuesta, guardar, siguiente pieza, banda «Estás leyendo en otro lugar · Leer aquí»), `/cierre`, `/biblioteca` (historial y guardados). Temporizador en la cabecera (`role="timer"`, anuncios a 5 min, 1 min y al agotar), navegación de lector, guard que lleva a `/cierre` con el tiempo agotado y redirección a `/hoy` tras entrar. Sesión de lectura: latido cada 15 s solo con la pestaña visible, con foco e interacción en los últimos 60 s; pausa al dejar de estarlo y con `fetch keepalive` al cerrar; latido inmediato al volver.

### Resultados reales de pruebas (2026-12-15)
- `dotnet build -c Release`: 0 advertencias, 0 errores (`TreatWarningsAsErrors`).
- `dotnet test --solution MerienelBrief.slnx`: **141/141** (dominio 74, integración 67) en 3 ejecuciones seguidas. Pruebas críticas 1–8 de `TESTING.md` §2 en verde, incluida la de 50 latidos concurrentes.
- Frontend: `ng test` **34/34**; `ng build` sin errores; Playwright **67/67** en 3 ejecuciones completas (9 nuevas de lectura: portada, consumo, pausa por pestaña oculta / sin foco / 60 s sin interacción = prueba crítica 9, segunda pestaña con relevo, agotamiento y cierre, axe y desbordamiento a 360 y 1280 px en claro y oscuro); contraste 76/76; Prettier sin cambios pendientes.
- E2E del stack completo en Docker (stack aislado `merienel-m4e2e`): **2/2**, incluido registro → verificación → entrar → edición sembrada → abrir la pieza principal → latido real abonado.
- `npm audit --omit=dev`: 0 vulnerabilidades. `dotnet list package --vulnerable --include-transitive`: ninguna. gitleaks 8.30.1 sobre las carpetas cambiadas: sin hallazgos.
- Prueba de mutación manual: con la detección de actividad anulada, la E2E de pausa falla (se restauró el código).

### Problemas encontrados y resueltos
- EF no podía enlazar constructores con listas o con parámetros de nombre distinto: constructores privados sin parámetros y renombrado a `firstReadAt`.
- IdentityModel 8.19 no tiene `TokenValidationParameters.TimeProvider`: la caducidad del JWT se valida con el reloj de la aplicación mediante `LifetimeValidator`.
- La prueba crítica 3 esperaba 60 s; lo correcto eran 65 s (tiempo real transcurrido) y 70 s tras el relevo. Se corrigió la expectativa, no el servidor.
- Fallos intermitentes de toda la integración a 0 ms («The logger is already frozen»): con dos factorías de prueba, dos hosts arrancaban a la vez y se pisaban el logger estático de arranque de Serilog. La factoría construye ahora los hosts de uno en uno.
- Una E2E de pausa era inestable bajo carga: adelantar 61 s de golpe disparaba los ticks con un latido aún en vuelo. Avanza ahora segundo a segundo y espera los latidos exactos.
- Al cambiar de artículo en la misma pestaña, la nueva sesión quedaba «en otro lugar» hasta 25 s: ahora hereda el relevo (mismo `clientInstanceId`) con prueba de dominio e integración.
- Espacios espurios en el texto («matiz .») por la interpolación suelta en la plantilla: el texto va en `<ng-container>`, con prueba unitaria.

### Pendiente / no verificado
- Archivo (`/archive/*`) y búsqueda: fuera de M4 (ROADMAP).
- La purga de `reading_sessions` a 90 días llega con los jobs (M5/M9). → **Hecho en M5** (`CleanupJob`).
- El log de arranque en pruebas muestra «relation app.data_protection_keys does not exist» antes de aplicar las migraciones; es ruido de M3, no rompe nada, sin investigar.
- Revisión visual en dispositivos reales (solo navegador headless).

### Riesgos
- La sesión activa se decide por latidos: si una pestaña en segundo plano sigue latiendo por un navegador que no informa bien de la visibilidad, la otra verá «Leer aquí». El botón lo resuelve.
- El texto ya descargado puede conservarse tras agotar el tiempo (riesgo aceptado, SECURITY.md).
- Los artículos de demostración no deben llegar a producción: lo impide la comprobación de entorno y el comando solo existe en el overlay de desarrollo.

## M3 — Autenticación y cuentas (rama `feature/m3-autenticacion`)

### Implementado y verificado
- **Dominio:** `TimeZoneSchedule` (cambio de zona horaria a la medianoche siguiente, como mucho uno cada 7 días, salta huecos de horario de verano; pedir la zona actual cancela el cambio pendiente) y `UserPreferences` (tema, tamaño de letra 90–150 %, movimiento reducido, categorías).
- **Identity y sesiones (ADR-021):** `AddIdentityCore` con roles, política de contraseñas NIST (12–128, lista local de comunes, patrones repetitivos, sin «merienel» ni la parte local del email), mensajes en español, bloqueo 5 intentos / 15 min, verificación de email obligatoria. JWT HS256 de 10 min (`sub`, `jti`, `role`). Refresh token rotatorio por familias, guardado como hash, rotación atómica, detección de reutilización con margen de 30 s, cookie `mb_refresh` (`HttpOnly; Secure; SameSite=Strict; Path=/api/v1/auth`), cabecera `X-CSRF`.
- **Correo (ADR-022):** cola en memoria con `BackgroundService` y reintentos, SMTP con MailKit, plantillas en español (verificar, cuenta ya existente, restablecer, contraseña cambiada). Claves de Data Protection en PostgreSQL.
- **API:** `AuthController` (register, verify-email, resend-verification, login, refresh, logout, forgot-password, reset-password, change-password) y `MeController` (GET/PATCH/DELETE `/me`, GET/PUT `/me/preferences`, GET `/me/export`). Deny-by-default (fallback policy) con políticas `RequireEditor`/`RequireAdmin`, 404 ProblemDetails para rutas inexistentes, rate limiting por IP (`auth-strict` 10/min, `auth-session` 60/min), `ForwardedHeaders` con redes de confianza, filtro FluentValidation con `application/problem+json`, `Cache-Control: private, no-store`.
- **BD:** migración `AccountsAndSessions` (`refresh_tokens`, `user_preferences`, `user_preferred_categories`, `data_protection_keys`, dos columnas en `users`). Comprobado que no toca nada más y que se aplica sobre la BD de M2.
- **Frontend:** `AuthService` (token solo en memoria, recuperación de sesión al arrancar sin bloquear el pintado, refresh de uno en uno con Web Locks entre pestañas, renovación 1 min antes de caducar, cierre de sesión propagado a otras pestañas), interceptor (Bearer + un reintento tras 401), guards, `safeReturnUrl` contra redirecciones abiertas. Páginas `/registro`, `/entrar`, `/verificar-email`, `/recuperar-contrasena`, `/restablecer-contrasena` y `/perfil` (datos y zona horaria, preferencias de lectura aplicadas al instante, cambio de contraseña, descarga de datos, borrado de cuenta). Todas solo en cliente y con `robots: noindex`. Cabecera con «Entrar» / «Tu cuenta»; en móvil estrecho la navegación pasa a su propia fila.
- **Stack:** variables `PUBLIC_BASE_URL`, `JWT_SIGNING_KEY`, `SMTP_*` e `INTERNAL_SUBNET` en compose y `.env.example`; `deploy/docker-compose.mailpit.yml` para desarrollo/E2E; Caddy añade HSTS y `Cross-Origin-Opener-Policy`. CI: el job `docker` levanta el stack con secretos de un solo uso y ejecuta la E2E de extremo a extremo.

### Resultados reales de pruebas (2026-12-15)
- `dotnet test` (Release): **78/78 correctas** (Domain 33, integración 45 contra PostgreSQL real con Testcontainers), tres ejecuciones seguidas sin fallos intermitentes. Incluye el recorrido de **todos** los endpoints (deny-by-default + lista blanca exacta de 12 públicos), 8 refresh concurrentes con el mismo token (rota exactamente uno), reutilización y carrera entre pestañas, y el test de coherencia del modelo EF con las migraciones.
- `dotnet list package --vulnerable --include-transitive`: ningún paquete vulnerable (se fijó `Microsoft.Bcl.Cryptography` 10.0.16 por GHSA-jhxf-6qff-p2jg, que llegaba vía `Microsoft.IdentityModel` 8.19.2).
- `npm test`: **30/30 correctas** (nuevas: sesión, refresh compartido, reintento tras 401, `whenReady`, redirecciones seguras).
- `npm run e2e`: **58/58 correctas** (37 de M2 + 21 de cuenta: axe sin violaciones serias, sin desbordamiento a 360 y 1280 px, `noindex`, flujos con API simulada, token fuera del almacenamiento del navegador).
- `npm run e2e:fullstack` contra Docker: **2/2 correctas** (registro → correo real en Mailpit → verificación → login → cookie con `HttpOnly`, `Secure`, `SameSite=Strict` y `Path=/api/v1/auth` → sesión recuperada al recargar → `no-store` → salida; cabeceras de seguridad en páginas y API).
- `ng build`: inicial 338 kB brutos / **92 kB transferidos** (87 kB en M2); `npm audit --omit=dev`: 0 vulnerabilidades; `check:contrast`: 76/76.
- Comprobado en Docker que la API registra la IP real del cliente (puerta de enlace) y no la de Caddy, así que el rate limiting es por cliente.

### Problemas encontrados y resueltos
- `[Produces("application/json")]` en los controladores sobrescribía el `Content-Type` de los errores (`problem+json`); se quitó en los controladores de cuenta.
- La política por defecto respondía 401 a rutas inexistentes (revela qué rutas existen); se añadió un endpoint comodín público que responde 404.
- `whenReady()` del frontend devolvía siempre el primer estado: tras iniciar sesión, el guard del perfil seguía viendo «anónimo». Lo detectó la E2E; corregido y con prueba unitaria.
- MailKit 5 cambió la firma de `SendAsync` (ahora recibe `SmtpSendRequest`); se consultó la documentación XML del paquete.
- La cabecera desbordaba a 360 px con el nuevo enlace; la navegación pasa a una segunda fila en pantallas estrechas.

### Pendiente / no verificado
- **Lista de contraseñas comunes:** hoy es una lista propia breve (≈60 entradas de 12+ caracteres). Para cumplir bien NIST conviene una lista pública (p. ej. de SecLists, licencia MIT); requiere tu permiso para descargarla.
- **`audit_logs`** (borrado de cuenta, cambios de rol) llega en M7 con la administración; hoy esos eventos quedan solo en el log estructurado.
- **Creación del primer administrador:** pendiente de un comando explícito (no hay ningún Admin sembrado).
- Rate limiting por email/usuario (además de por IP) y los límites de latidos, búsqueda y admin, en sus hitos.
- La E2E del stack en GitHub Actions se ha preparado pero aún no se ha ejecutado allí (se verá en la PR).

### Riesgos
- Cola de correo en memoria: si la API se reinicia con mensajes pendientes, se pierden (ADR-022); pasará a outbox persistente con Quartz (M5).
- Claves de Data Protection sin cifrar en reposo (dependen de la protección de la BD).
- Margen de 30 s ante reutilización de un refresh rotado (ADR-021): reduce falsos positivos entre pestañas a cambio de no revocar en esa ventana.
- Heredado de M2: `allowScripts` de npm y la línea editorial (ADR-013), pendiente de hablar antes de M5.

## M2 — Identidad visual y sistema de diseño (rama `feature/m2-identidad-visual`)

### Implementado y verificado
- **Marca:** `tools/brand/build_brand.py` (fontTools + Pillow) genera desde las fuentes OFL del proyecto el logotipo completo y compacto, el monograma (M serif + sector de 60°), `favicon.svg` (claro/oscuro), `favicon.ico` 16/32/48 (a 16 px sin «M»), `apple-touch-icon.png`, `icon-192/512.png`. `manifest.webmanifest`, `theme-color` por tema.
- **Tipografía:** Newsreader (normal e itálica) e Inter variables, autoalojadas desde `@fontsource-variable` (versiones exactas), subconjuntos latin/latin-ext, `font-display: swap`, preload de los dos archivos latinos; licencias OFL publicadas en `/fonts/licenses/`.
- **Tokens:** 12 acentos `--cat-*` por tema; script `check:contrast` (76 combinaciones ≥ 4.5:1, y coherencia de los dos bloques del tema oscuro), añadido al CI.
- **Componentes (`shared/ui`):** `wordmark`, `monogram`, `sector-dial`, `category-kicker`, `story-card`, `theme-toggle`, `site-header` (con salto al contenido), `site-footer`, `prose.css`. `ThemeService` (automático/claro/oscuro) y `theme-init.js` externo para aplicar el tema antes del primer pintado sin romper la CSP.
- **Páginas:** landing (portada, «El sexto de hora», principios, tres piezas marcadas «Muestra» con fuente enlazada y comprobada, categorías desde la API con `@defer`, cierre), «El concepto», borradores de privacidad y términos (marcados como borrador; faltan titular y contacto), 404. Títulos y meta descripción por ruta (`PageMetaStrategy`).
- **Prerender (ADR-007):** salida estática, 4 rutas prerenderizadas, resto CSR con `index.csr.html`; sin servidor Node. Hidratación sin scripts en línea (ADR-020).
- **Caddy:** `try_files {path} {path}/index.html /index.csr.html`; corregida la caché de ficheros con hash; caché para fuentes y marca; `no-cache` para HTML y `theme-init.js`. `robots.txt`.
- **CI:** contraste + E2E (Playwright, Chromium) en el job de frontend, con informe como artefacto si falla.

### Resultados reales de pruebas (2026-12-15)
- `npm test`: **19/19 correctas** (8 archivos).
- `npm run e2e`: **37/37 correctas**: 4 páginas × 4 anchos (360/768/1280/1920) × 2 temas sin violaciones axe `serious`/`critical` (WCAG 2.2 AA) ni desbordamiento horizontal ni errores de consola bajo la CSP de producción; prerender verificado sin JavaScript; títulos, tema persistente, salto al contenido y 404.
- `npm run check:contrast`: 76/76 combinaciones ≥ 4.5:1.
- `ng build` producción: 319 kB brutos / **87 kB transferidos** iniciales; 4 rutas prerenderizadas; ningún `<script>` en línea en el HTML generado.
- Stack Docker (`localhost:8080`, Caddy real): las 4 rutas públicas devuelven el HTML prerenderizado; `/no-existe` sirve el shell de cliente y muestra la 404; cabeceras de caché comprobadas con `curl`.
- **Lighthouse 13.8.0** (Chrome, sobre Docker), las 4 páginas en móvil y escritorio: **Rendimiento 100 · Accesibilidad 100 · Buenas prácticas 100 · SEO 100**.
- Revisión visual de las capturas a 360 y 1280 px en ambos temas; corregidos el salto de línea del menú a 360 px y el ancho de los filetes de cabecera y pie.

### Problemas encontrados y resueltos
- La réplica de eventos y la hidratación incremental (activas por defecto en Angular 22) inyectaban `<script>` en línea bloqueados por la CSP. No lo detectaban los E2E porque el servidor de pruebas no enviaba CSP; ahora la envía y las pruebas fallan ante errores de consola (ADR-020).
- El patrón de caché de M1 para ficheros con hash nunca coincidía (`.HASH.js` frente a `-HASH.js`).

### Pendiente / no verificado
- El job de E2E del CI no se ha ejecutado aún en GitHub (requiere el push del propietario).
- Privacidad y términos son **borradores**: falta el titular del servicio y el contacto, y la revisión legal.
- Lighthouse no está en el CI (ejecución manual documentada en `docs/TESTING.md`).

### Riesgos
- `npm` avisa de 4 dependencias con scripts de instalación sin aprobar (`esbuild`, `lmdb`, `msgpackr-extract`, `@parcel/watcher`), todas de la cadena de build de Angular; el build funciona. Conviene decidir la política `allowScripts` del proyecto.
- Las piezas de muestra de la landing son texto fijo comprobado a mano; se sustituirán por contenido real cuando exista la primera edición.

## M1 — Cimientos técnicos (rama `feature/m1-cimientos`)

### Implementado y verificado
- Solución .NET 10 (`backend/MerienelBrief.slnx`): Domain, Application, Infrastructure, Api, Worker + Domain.Tests y Api.IntegrationTests. Versiones de paquetes centralizadas (`Directory.Packages.props`), analizadores con avisos como errores.
- Dominio: `Category` (reglas de nombre, orden, habilitar/deshabilitar, borrado lógico) y `Slug`.
- Persistencia: EF Core 10 + Npgsql + snake_case, esquemas `app` e `identity`, ASP.NET Core Identity (usuario con zona horaria), auditoría `created_at/updated_at` por interceptor con `TimeProvider`, concurrencia `xmin`.
- Migración `InitialCatalogAndIdentity`: 12 categorías y 3 roles (`Reader`, `Editor`, `Admin`) sembrados.
- API: Serilog (JSON compacto en producción), ProblemDetails (incl. 404 y reglas de dominio → 422), Options validadas al arranque (`Database`, `Editorial:TimeZone` IANA), `/health/live` y `/health/ready` (BD), OpenAPI + Swagger UI solo en Development, `CategoriesController` (`GET /api/v1/categories`, ADR-017: controladores), modo `--migrate`.
- Worker: host con Serilog e infraestructura compartida (Quartz llega en M5; no se despliega todavía).
- Frontend Angular 22.3 (zoneless, standalone, signals, Vitest): tokens de diseño claro/oscuro, estilos base, mancheta provisional, portada provisional que lista categorías desde la API, proxy de desarrollo.
- Docker: imagen backend multi-etapa (targets `api`/`worker`, Debian con ICU/tzdata, usuario no root, healthcheck), imagen web (build Node 26 → Caddy 2.11) con cabeceras de seguridad y CSP, Compose del stack (postgres → migrator → api → web) y Compose de desarrollo (PostgreSQL + Mailpit). Logs con rotación.
- CI (`.github/workflows/ci.yml`): build y tests .NET, paquetes vulnerables, formato/tests/build/audit del frontend, build de las 3 imágenes, gitleaks sobre el historial.

### Resultados reales de pruebas (2026-12-15)
- Backend `dotnet test --solution MerienelBrief.slnx` (Debug y Release): **30/30 correctas** (Domain 18, integración 12 con PostgreSQL 17 en Testcontainers), ~34 s.
- Frontend `npm test`: **4/4 correctas** (3 archivos). `ng build` producción sin avisos; 227 kB brutos / 63 kB transferidos.
- Stack Docker desde BD vacía: migrator aplica migraciones y termina; `api` healthy; vía Caddy (`localhost:8080`): `/health/live` 200, `/api/v1/categories` 200 con 12 categorías, `/` 200, fallback SPA 200, cabeceras CSP/nosniff/referrer presentes; consola del navegador sin errores.
- `dotnet list package --vulnerable`: ninguno. `npm audit --omit=dev`: 0 vulnerabilidades.
- gitleaks sobre el árbol de trabajo: solo detecta `deploy/.env` (local, ignorado por git; es lo esperado).

### Pendiente / no verificado
- El workflow de CI no se ha ejecutado en GitHub (requiere el push del propietario).
- `docker-compose.dev.yml` se ha escrito pero solo se ha validado su sintaxis indirectamente; se usará en M3 (Mailpit).

### Riesgos y notas para M3
- **Passkeys de Identity (.NET 10):** el modelo depende de `IdentityOptions.Stores.SchemaVersion`. Al configurar Identity en M3 hay que fijar la versión de esquema explícitamente y comprobar con el test `Model_has_no_changes_missing_from_migrations` que la migración coincide. *(Resuelto en M3: `Version1`, test en verde.)*
- EF Core registra como `Error` la consulta del historial de migraciones en una BD nueva (comportamiento estándar de EF, no es un fallo).
- `GET /api/v1/categories` es anónimo; en M3 se aplicará deny-by-default con lista explícita de endpoints públicos. *(Resuelto en M3.)*

## Decisiones abiertas
- ADR-013: detalle de la línea editorial retrospectiva/curiosidades — **discutir antes de M5**.
