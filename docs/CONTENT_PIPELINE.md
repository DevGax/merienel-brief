# Pipeline editorial y fuentes de contenido

> Estado: **ingesta, agrupación y limpieza implementadas en M5** (§2.3, §4 jobs 1, 2 y 8, §4.1); triaje, generación y evaluación en M6 y ediciones automáticas en M7. Desde M8, `--seed-dev-pipeline` y el proveedor `Scripted` permiten recorrer el pipeline entero sin red ni coste, en desarrollo y en la E2E (ADR-030). Las licencias marcadas «verificada» se comprobaron en su aviso legal oficial el 2026-12-15; el resto son **candidatas** y no pueden habilitarse hasta su verificación (restricción en BD `ck_content_sources_enabled_requires_license`).

## 1. Principio rector

**No se publica nada que no podamos atribuir y que no tengamos derecho a usar.** La licencia de cada fuente es un dato del sistema, no una suposición: determina qué se guarda (`usage_mode`) y si la fuente puede alimentar la redacción de artículos.

## 2. Estrategia de fuentes

### 2.1 Hallazgos de la investigación

- La mayoría de los RSS de medios generalistas se ofrecen **solo para uso personal/no comercial** (p. ej. NBC News y Fox News lo indican expresamente; la BBC históricamente igual). Un producto público —aunque gratuito— no debe asumir que puede reutilizarlos.
- Las agencias (EFE, Europa Press, Reuters, AP) licencian contenido por **contrato**; no hay términos públicos aplicables sin negociación.
- Instituciones públicas europeas publican con licencias abiertas: la **Comisión Europea** licencia su contenido propio bajo **CC BY 4.0**, con uso comercial permitido, atribución e indicación de cambios (excluye contenido de terceros). Eurostat y data.europa.eu tienen avisos de reutilización libre equivalentes.
- APIs comerciales de noticias existen con licencias variables (algunas permiten uso comercial con atribución y enlace; otras prohíben uso comercial en planes gratuitos). Hay que leer los términos de cada una antes de contratar.

### 2.2 Niveles de fuente

| Nivel | Tipo | Uso permitido en el sistema | Ejemplos (estado) |
|---|---|---|---|
| **A — Abierta** | Instituciones con licencia abierta explícita | Texto completo para extraer hechos; redacción transformativa con atribución y "cambios indicados" | Comisión Europea – sala de prensa (CC BY 4.0, **verificada, habilitada**), Eurostat – noticias (CC BY 4.0, **verificada, habilitada**), Wikidata – efemérides (CC0, **verificada, habilitada**; ADR-027), data.europa.eu (licencia verificada, pero **sin feed RSS/Atom oficial**: no se ingiere); candidatas: NASA, ONU Noticias, ESA, OMS, INE, La Moncloa, BOE, Our World in Data (CC BY), Wikipedia (CC BY-SA: solo hechos con atribución, nunca reutilizar texto), OpenStax (CC BY) |
| **B — Licenciada** | Agencia o API de noticias con contrato o términos comerciales | Lo que diga el contrato (normalmente resumen + enlace) | A decidir por el propietario: agencia (EFE/Europa Press) o API comercial de noticias. **Requiere decisión y presupuesto humanos.** |
| **C — Descubrimiento** | RSS públicos de medios sin licencia de reutilización | **Solo metadatos** (titular, URL, fecha) como señal de relevancia y para enlazar como "otras coberturas". Nunca como base de hechos. | Por defecto **deshabilitadas** hasta revisar sus términos uno a uno. |

**Consecuencia de diseño:** un artículo de actualidad necesita al menos una fuente de nivel A o B con `usage_mode ≠ MetadataOnly` que respalde sus afirmaciones clave. Sin nivel B, la actualidad del MVP se apoyará en actualidad institucional (UE, ONU, agencias espaciales, organismos estadísticos, científicos), lo cual es coherente con un producto de conocimiento, pero **no cubrirá la actualidad política general**. Esta limitación es real y se plantea como decisión del propietario (ver informe).

### 2.2.1 Fuentes registradas (M5, `SourceSeed`)

| Fuente | Conector y endpoint | Licencia | Uso | Estado |
|---|---|---|---|---|
| Comisión Europea — Sala de prensa | RSS oficial en español (`presscorner/api/rss?language=es`). Los textos sin traducción llegan en inglés | CC BY 4.0 ([aviso legal](https://commission.europa.eu/legal-notice_en)) | `SummaryOnly` | Habilitada, cada 60 min |
| Eurostat — Noticias | Atom oficial de la colección `CAT_EURNEW` (en inglés) | CC BY 4.0 ([copyright notice](https://ec.europa.eu/eurostat/web/main/help/copyright-notice)) | `SummaryOnly` | Habilitada, cada 60 min |
| Wikidata — Efemérides | Servicio de consultas SPARQL oficial v2 (`https://query-next.wikidata.org/sparql`); la consulta la genera el conector | CC0 ([Wikidata:Copyright](https://www.wikidata.org/wiki/Wikidata:Copyright), leído el 2026-12-16) | `FullTextAllowed` (solo hay etiquetas, descripciones, fechas y enlaces) | Habilitada, una vez al día (hoy y 7 días por delante) |
| Wikipedia en español — Efemérides | API de Wikimedia `feed/v1/wikipedia/es/onthisday/selected/{MM}/{DD}` | Texto CC BY-SA 4.0 | `MetadataOnly` | **Deshabilitada**: sustituida por Wikidata como origen de efemérides (ADR-027) |

El criterio de M5 pedía tres fuentes de nivel A verificadas. data.europa.eu no publica feed, y no se inventa uno ni se raspa su web. Por decisión del propietario (2026-12-16) la tercera es **Wikidata**: la fuente de verdad no tiene que ser actualidad, y los hechos y personas de cada día enriquecen la línea editorial de §6 bis de `PRODUCT.md`. Our World in Data (Atom, CC BY) queda como candidata probada para la sección de fondo. Las altas posteriores se hacen por la API de administración (`API.md`), que deja auditoría de quién verificó la licencia.

### 2.3 Reglas de ingesta

- Solo RSS/Atom o APIs oficiales. **Sin scraping** de páginas HTML.
- Peticiones condicionales (`ETag`/`If-Modified-Since`), intervalo mínimo por fuente, `User-Agent` identificable con URL de contacto, backoff exponencial y deshabilitado automático tras N fallos consecutivos.
- Se almacena solo lo que la licencia permite. Para `MetadataOnly` no se guarda cuerpo.
- Toda fuente nueva se da de alta con: licencia, URL de la licencia, quién la verificó y cuándo (auditoría).

**Cómo está implementado (M5):**
- `HttpSourceConnector` (cliente `sources`): `User-Agent: MerienelBrief/1.0 (+{Ingestion:ContactUrl})` con URL https obligatoria, timeout de 30 s, hasta 5 redirecciones, descompresión, respuesta máxima de 5 MB leída por partes. `ETag`/`Last-Modified` solo en feeds; `304` ⇒ sin cambios.
- `FeedReader`: RSS 2.0 y Atom con `System.ServiceModel.Syndication`, sobre un `XmlReader` con DTD ignorada, sin resolvedor externo (sin XXE) y con límite de expansión de entidades. Enlaces relativos resueltos contra la base del feed; HTML del resumen reducido a texto plano.
- `OnThisDayReader`: de cada hecho toma texto, año y hasta 5 páginas https de referencia (título, URL, id de Wikidata). **Nunca** guarda el `extract` de Wikipedia (CC BY-SA). Cada hecho propone un tema `Ephemeris` en `topic_backlog`, con huella única por fecha, año y título, para hoy y los 7 días siguientes.
- `WikidataOnThisDayReader` (ADR-027): una consulta SPARQL 1.1 estándar por día con dos cupos, hechos con fecha (P585; 30 con ≥ 15 Wikipedias) y nacimientos (P569; 20 con ≥ 60 Wikipedias), que además deben tener artículo en la Wikipedia del idioma de la fuente y etiqueta en ese idioma. Solo cuentan fechas con precisión de día **en calendario gregoriano**: Wikidata convierte las fechas julianas al gregoriano y darían un día que no es el que se conmemora (Miguel Ángel, nacido el 6 de marzo de 1475 juliano, aparecería el 15). El idioma se valida (`^[a-z]{2,3}$`) antes de entrar en la consulta y el endpoint no admite consulta propia. Cada resultado es un item con URL de la entidad, título («Nacimiento de …» en los nacimientos), descripción y referencias (entidad + artículo de Wikipedia), y propone un tema `Ephemeris`. Medido el 2026-12-16: 0,7 s y unos 17 KB por día.
- Deduplicación: por (`source_id`, `external_id`); en feeds, además, por URL canónica (https, host en minúsculas, sin fragmento ni parámetros de seguimiento `utm_*`, `fbclid`…) frente a todas las fuentes.
- Fallos: intervalo × 2^fallos (máximo 24 h). Al quinto fallo seguido la fuente se deshabilita con motivo, y queda auditado con actor `System`. Un fallo de una fuente no detiene a las demás: la ejecución termina `PartiallySucceeded`.

### 2.4 Imágenes

Solo imágenes con licencia registrada en `media_assets` (CC0/CC BY/dominio público con crédito, p. ej. Wikimedia Commons, NASA, bancos con licencia comercial). Sin imagen válida, el artículo usa una **composición tipográfica de la identidad** (ver `BRAND_IDENTITY.md`), nunca una imagen aleatoria. No se generan imágenes con IA en el MVP (riesgo de verosimilitud engañosa en noticias).

## 3. Contenido educativo

- Cola `topic_backlog` (tema, categoría, ángulo, estado, última vez usado) alimentada por: propuestas de IA revisadas por un editor, efemérides, y temas relacionados con la actualidad del día ("contexto" de una noticia).
- Fuentes de referencia: nivel A (Wikidata, OpenStax, Our World in Data, instituciones) y obras citables con enlace (enciclopedias académicas) **solo para cita y enlace**, no para reutilizar texto.
- Anti-repetición: `topic_fingerprint` (normalización + embeddings opcionales en el futuro; en MVP, similitud de trigramas `pg_trgm` sobre titular/tema) y ventana mínima de 180 días para temas similares.

## 4. Etapas del pipeline (jobs Quartz en el Worker)

Horas en zona editorial (`Europe/Madrid`, configurable).

| # | Job | Frecuencia | Qué hace | Idempotencia |
|---|---|---|---|---|
| 1 | `IngestSourcesJob` ✅ M5 | cada 30 min (`Scheduler:IngestCron`; respeta el intervalo de cada fuente) | Descarga feeds/APIs, normaliza, crea `source_items` y propone efemérides | Ejecución: UNIQUE(`kind`,`idempotency_key`). Datos: UNIQUE(`source_id`,`external_id`) + URL canónica en feeds |
| 2 | `ClusterStoriesJob` ✅ M5 | cada hora, al minuto 15 (`Scheduler:ClusterCron`) | Agrupa items nuevos de feeds: mismo `content_hash` o similitud de titular (Jaccard de palabras significativas) ≥ 0,5 con un cluster abierto; si no, abre uno. Cierra los clusters sin items en 72 h. La IA para candidatos ambiguos llega con el triaje (M6) | Item → un cluster; re-ejecutable (solo procesa `New`) |
| 3 | `TriageJob` ✅ M6 | cada hora, al minuto 25 (`Scheduler:TriageCron`) | IA, en lotes de 10: sección, relevancia (0–1), aptitud y sensibilidad de las historias de las últimas 72 h y de los temas propuestos. Por debajo de `AI:Generation:MinRelevance` (0,5) se descarta aunque el modelo lo vea apto | Solo candidatos `Pending`/`Proposed`; se guarda la versión del prompt |
| 4 | `GenerateArticlesJob` ✅ M6 | 15:00 y 19:00 (`Scheduler:GenerateCron`) | Por ejecución: 1 historia seleccionada (actualidad), 1 efeméride que se cumple en los próximos 2 días y 1 tema de fondo, con el límite de artículos por día. Hechos → redacción → verificación con citas (§5) | Artículo único por historia y por tema (índices únicos parciales); el candidato queda `Used` |
| 5 | `EvaluateArticlesJob` ✅ M6 | cada hora, al minuto 40 (`Scheduler:EvaluateCron`) | Reglas + evaluación editorial con IA (prompt distinto del redactor) → decisión (§6) y transición con `ArticleWorkflow` | Solo artículos generados en `Processing`; al evaluarse salen de ese estado |
| 6 | `PrepareEditionJob` ✅ M7 | 21:00 (D-1, `Scheduler:PrepareEditionCron`) | Archiva lo caducado y compone la edición de D (§7) | Ejecución por disparo (ADR-025); UNIQUE(`edition_date`); todas las escrituras de ediciones bajo `pg_advisory_xact_lock(7400017)` |
| 7 | `PublishEditionJob` ✅ M7 | 00:00 (D, `Scheduler:PublishEditionCron`) | Publica D y archiva la anterior **en una transacción**; si a las 21:00 no se preparó, la prepara en ese momento | Mismo cerrojo + índice único parcial "solo una Published"; publicar dos veces no duplica |
| 8 | `CleanupJob` ✅ M5 | 03:30 (`Scheduler:CleanupCron`) | Purga `source_items` no usados > 30 d, clusters cerrados vacíos, `reading_sessions` > 90 d y refresh tokens caducados hace > 7 d (plazos en `Pipeline:*`) | Natural |

### 4.1 Ejecución en clúster (M5, ADR-025)

- Quartz.NET 4 con `AdoJobStore` en PostgreSQL (esquema `quartz`), en clúster: todos los Workers comparten `InstanceName` (`merienel-brief`) y cada uno genera su `InstanceId`. Check-in cada 10 s; si un nodo deja de responder, otro recupera sus disparos (se registran con `trigger = Retry`). Se escala con `docker compose up --scale worker=N`.
- Todos los jobs (los tres de M5 y los tres de IA de M6) son `[DisallowConcurrentExecution]`: en todo el clúster corre como mucho una instancia de cada uno. Fallo de disparo (misfire): `FireAndProceed`, una sola ejecución de recuperación.
- Además del cerrojo de Quartz, cada ejecución reserva su fila en `content_generation_runs` con `INSERT … ON CONFLICT DO NOTHING`. Si la clave ya existe, el disparo no hace nada, de modo que un disparo repetido (recuperación, reintento o doble clic en «ejecutar») no duplica trabajo.
- La API también configura Quartz, pero **nunca arranca el scheduler**: solo encola disparos manuales en el JobStore compartido, que ejecuta un Worker. Si ningún Worker ha registrado aún el job, la API responde 503.

Reintentos:
- Errores transitorios de red, 429 o 5xx del proveedor: los reintenta el SDK de Anthropic. Si persisten, la ejecución se para y el candidato espera a la siguiente.
- Salida de la IA que no valida: un reintento indicando el problema. Si vuelve a fallar, o si el modelo rechaza, el candidato se descarta con el motivo y no se reintenta solo.

## 5. Generación de un artículo

1. **Dossier**: items del cluster (solo contenido permitido) + metadatos de fuentes y su nivel.
2. **Extracción de hechos** (salida estructurada): lista de afirmaciones con fecha, actores, cifras, y para cada una el item que la respalda. Afirmaciones sin respaldo se descartan aquí.
3. **Contraste**: si hay ≥2 fuentes, se marcan afirmaciones corroboradas/contradichas. Contradicción en una afirmación clave ⇒ el artículo irá a revisión.
4. **Redacción** (salida estructurada): titular, subtítulo, resumen, secciones, contexto, datos interesantes, preguntas de aprendizaje, usando **solo** los hechos extraídos + contexto general marcado como tal. Estilo de la casa en el prompt de sistema versionado (`prompt_version`).
5. **Verificación de afirmaciones**: llamada separada con los documentos fuente y **citas** activadas (Citations de la API de Anthropic) para mapear cada afirmación clave del texto final a un pasaje fuente → `article_claims` + `claim_evidence`.
6. **Evaluación** (§6) y transición de estado.

**Cómo está implementado (M6, ADR-028):**
- **Dossier.** Hasta 6 entradas de la historia, o la entrada del tema, solo de fuentes con licencia verificada, ordenadas por nivel de fiabilidad. Cada una es un documento `d1…dN` con fuente, fecha, título y el extracto que permita su licencia (`MetadataOnly` ⇒ solo el título). No se lee ninguna página: lo que no está en la entrada no existe para el modelo.
- **Hechos** (`ExtractFacts`, salida estructurada). Entre 1 y 12 hechos, al menos uno `Key`, cada uno con los documentos que lo respaldan (validado contra los ids del dossier). Se guardan como `article_claims` en estado `Pending`.
- **Contraste.** No hay paso propio: el prompt de hechos recoge las versiones contradictorias como hechos distintos, y la verificación marca `Contradicted`.
- **Redacción** (`Draft`, salida estructurada). Solo con la lista de hechos. Produce titular, entradilla, resumen, cuerpo en Markdown (300–650 palabras), contexto, 3–5 datos clave y 1–3 preguntas. Los límites son los del dominio (`AiOutputRules`).
- **Fuentes.** Solo las entradas citadas por algún hecho, enlazadas con `source_item_id`. La `Primary` es la de mejor nivel y las demás son `Corroborating`. Esas entradas pasan a `Used` y la limpieza ya no las purga.
- **Guardado.** El artículo se crea en `Discovered` y pasa a `Processing` con `ArticleWorkflow`. Se guarda **antes** de verificar, para que un fallo de la verificación no pierda el borrador.
- **Verificación** (`VerifyClaims`, citas). Cada afirmación recibe `Supported`, `Partial`, `Unsupported` o `Contradicted`, con sus pasajes en `claim_evidence` (`quote_snippet` solo si la licencia permite extractos; localizador `chars a-b`). Si la verificación falla, las afirmaciones quedan `Pending` y la puerta de afirmaciones clave manda el artículo a revisión.
- **Tipo de pieza.** Una historia da `News`; una efeméride o un tema de fondo dan `Explainer`. El encargo indica si es actualidad, efeméride (con los años que se cumplen) o divulgación atemporal.
- **Límites conocidos.** Los extractos de RSS y las entradas de Wikidata (etiqueta y descripción) son breves, así que muchas piezas tendrán pocos hechos. Una redacción que «rellena» con conocimiento general no supera la verificación y va a revisión. Dossiers más ricos (más propiedades CC0 de Wikidata, fuentes de fondo con licencia) son el siguiente paso de calidad.

## 6. Control de calidad

### 6.1 Puertas duras (cualquiera ⇒ no autopublicable)

| Puerta | Resultado si falla |
|---|---|
| Sin fuente primaria de nivel A/B (para `News`) | `Rejected` |
| Alguna afirmación `Key` `Unsupported` o `Contradicted` | `PendingReview` |
| Similitud con artículo publicado en ventana anti-repetición > umbral | `Rejected` (duplicado) |
| Salida IA no valida esquema tras 1 reintento | `PendingReview` (o `Rejected` si no hay texto válido) |
| Tema sensible (salud individual, conflictos, menores, acusaciones a personas) | `PendingReview` siempre |
| Longitud/tiempo de lectura fuera de rango del tipo | `PendingReview` |
| Fragmentos literales de fuente > 300 caracteres o > 10 % del texto (anti-copia) | `PendingReview` |
| Rechazo del modelo (`stop_reason = refusal`) | `PendingReview` con motivo |

### 6.2 Puntuación ponderada (0–1)

| Criterio | Peso | Medición |
|---|---|---|
| Veracidad y trazabilidad | 0.25 | % afirmaciones clave con evidencia (determinista) |
| Calidad de las fuentes | 0.15 | Nivel y número de fuentes independientes (determinista) |
| Claridad y redacción | 0.15 | Evaluador IA + legibilidad (Fernández-Huerta) |
| Relevancia e interés | 0.10 | Evaluador IA |
| Adecuación a categoría | 0.05 | Evaluador IA vs. clasificación |
| Ausencia de afirmaciones engañosas/sensacionalismo | 0.15 | Evaluador IA |
| Calidad del titular | 0.10 | Evaluador IA (fiel, no clickbait) |
| Tiempo de lectura adecuado | 0.05 | Determinista |

Umbrales iniciales (configurables, auditados): `≥ 0.85` y sin puertas ⇒ `Approved` (elegible para edición); `0.65–0.85` ⇒ `PendingReview`; `< 0.65` ⇒ `Rejected`. El evaluador IA usa un prompt distinto del redactor y no ve la "intención" del redactor, solo texto + fuentes.

**Calibración:** durante las primeras semanas, la autopublicación de `News` estará **desactivada** (todo a revisión humana) para calibrar umbrales comparando decisiones humanas con las automáticas. Se activa por configuración cuando la concordancia sea aceptable.

**Cómo está implementado (M6):**
- La decisión la toma `QualityScoring`, determinista y en el dominio, con las medidas que reúne `EvaluationService`:
  - Afirmaciones y su respaldo.
  - Fuentes: número de editores distintos y nivel de la primaria.
  - Legibilidad Fernández-Huerta, normalizada a 0–1 (≤ 30 = 0, ≥ 70 = 1).
  - Mayor tramo literal y fracción copiada frente a los extractos (tramos de 8 o más palabras).
  - Similitud del titular y el resumen con lo generado en los últimos 14 días.
  - Las cinco valoraciones de la IA.
- Las puertas mandan sobre la puntuación: un rechazo da `Rejected` y cualquier otra puerta da `PendingReview`, sea cual sea la puntuación. También va a revisión si la evaluación con IA no está disponible (rechazo o salida inválida).
- Tiempo de lectura por tipo, para que una edición quepa en los 600 s del lector:

  | Tipo | Segundos |
  |---|---|
  | `News` | 60–240 |
  | `Explainer` | 90–300 |
  | `Brief` | 20–90 |

- **`AI:Quality:AutoApprove = false` por defecto:** ninguna pieza se aprueba sola mientras se calibra, aunque supere los umbrales. El motivo queda escrito en la evaluación. Con la opción activa, solo se aprueban solas las piezas que no son `News`, y siempre a través de `ArticleWorkflow`, cuyas puertas de publicación tienen la última palabra:
  - al menos una fuente;
  - `News` con fuente primaria;
  - ninguna afirmación clave sin respaldo.
- Cada evaluación deja hasta dos registros en `quality_evaluations`:
  - `Ai`: las valoraciones y notas del modelo, si respondió.
  - `Rules`: las puntuaciones por criterio, las medidas, la decisión y los motivos.
- Las transiciones quedan en `editorial_reviews`, con la puntuación y los motivos en las notas.

## 7. Selección y publicación de la edición (M7, ADR-029)

- **Composición por defecto** (editable en `/admin/settings`, clave `editorial`): 4–6 piezas, mínimo reducido 3, máx. 2 por categoría, máx. 2 `News` y 1 `Brief`, tiempo total ≤ 720 s, `News` con ≤ 48 h. Se ajusta a la línea de ADR-013 (más fondo que actualidad) y es una decisión de producto revisable.
- **Algoritmo** (`EditionComposer`, dominio, determinista): candidatos `Approved` no incluidos en otra edición, en este orden de prioridad:
  1. efemérides que se cumplen ese día;
  2. `News` frescas, por calidad;
  3. reserva educativa (`Explainer` aprobados), por orden de llegada.
  Se añade cada candidato que respete los límites; la primera pieza es la `lead`. Cada pieza y cada exclusión guardan su motivo en `daily_editions.selection_rationale` (`automatic`, `selected`, `excluded`, `expired`).
- **Caducidad:** antes de componer se archivan (por `ArticleWorkflow`) las `News` de más de 48 h y las efemérides cuya fecha ya pasó.
- **Mínimos y alternativas:**
  1. ≥ 4 piezas → edición `Full`.
  2. 3 piezas → `Reduced` con nota editorial; publicarla a mano exige confirmación explícita.
  3. Menos → no se crea edición: se **mantiene la vigente** (respaldo), la ejecución queda `Skipped` con «Fallback» y el resumen de administración avisa. Nunca se publica contenido que no superó controles.
- La edición preparada queda en `Ready` a las 21:00 para que un editor la revise, recomponga o cambie a mano (`PUT /admin/editions/{date}/articles`); a las 00:00 se publica si está `Ready`. Desde la administración solo se publica la edición de hoy.

## 8. Resiliencia

- Si el proveedor IA está caído: la generación se pospone y reintenta; la edición se cubre con la reserva educativa; la API sigue sirviendo lo publicado.
- Presupuesto IA diario/mensual (ver `AI_INTEGRATION.md`): al alcanzarse, los jobs de generación se detienen limpiamente y se registra `Skipped` con motivo (o `PartiallySucceeded` si ya habían procesado algo). La llamada no hecha queda en `ai_usage_records` con estado `BudgetExceeded`.
