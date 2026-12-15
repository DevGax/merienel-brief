# Pipeline editorial y fuentes de contenido

> Estado: **propuesta**. Las licencias de fuentes marcadas "verificada" se comprobaron en su aviso legal oficial el 2026-12-15; el resto son **candidatas** y no pueden habilitarse hasta su verificación (restricción en BD: `is_enabled ⇒ license_type <> 'Unverified'`).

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
| **A — Abierta** | Instituciones con licencia abierta explícita | Texto completo para extraer hechos; redacción transformativa con atribución y "cambios indicados" | Comisión Europea – sala de prensa (CC BY 4.0, **verificada**), Eurostat (**verificada**), data.europa.eu (**verificada**); candidatas: NASA, ONU Noticias, ESA, OMS, INE, La Moncloa, BOE, Our World in Data (CC BY), Wikidata (CC0), Wikipedia (CC BY-SA: solo hechos con atribución, nunca reutilizar texto), OpenStax (CC BY) |
| **B — Licenciada** | Agencia o API de noticias con contrato o términos comerciales | Lo que diga el contrato (normalmente resumen + enlace) | A decidir por el propietario: agencia (EFE/Europa Press) o API comercial de noticias. **Requiere decisión y presupuesto humanos.** |
| **C — Descubrimiento** | RSS públicos de medios sin licencia de reutilización | **Solo metadatos** (titular, URL, fecha) como señal de relevancia y para enlazar como "otras coberturas". Nunca como base de hechos. | Por defecto **deshabilitadas** hasta revisar sus términos uno a uno. |

**Consecuencia de diseño:** un artículo de actualidad necesita al menos una fuente de nivel A o B con `usage_mode ≠ MetadataOnly` que respalde sus afirmaciones clave. Sin nivel B, la actualidad del MVP se apoyará en actualidad institucional (UE, ONU, agencias espaciales, organismos estadísticos, científicos), lo cual es coherente con un producto de conocimiento, pero **no cubrirá la actualidad política general**. Esta limitación es real y se plantea como decisión del propietario (ver informe).

### 2.3 Reglas de ingesta

- Solo RSS/Atom o APIs oficiales. **Sin scraping** de páginas HTML.
- Peticiones condicionales (`ETag`/`If-Modified-Since`), intervalo mínimo por fuente, `User-Agent` identificable con URL de contacto, backoff exponencial y deshabilitado automático tras N fallos consecutivos.
- Se almacena solo lo que la licencia permite. Para `MetadataOnly` no se guarda cuerpo.
- Toda fuente nueva se da de alta con: licencia, URL de la licencia, quién la verificó y cuándo (auditoría).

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
| 1 | `IngestSourcesJob` | cada 30 min (respeta intervalo por fuente) | Descarga feeds/APIs, normaliza, crea `source_items` | UNIQUE(`source_id`,`external_id`) y (`canonical_url`) |
| 2 | `ClusterStoriesJob` | cada hora | Agrupa items de la misma historia (hash + trigramas; IA solo para candidatos ambiguos) | Item → un cluster; re-ejecutable |
| 3 | `TriageJob` | cada hora | IA: categoría, relevancia, idoneidad (¿interesa a un público general dentro de un día?), riesgo (tema sensible) | Por cluster con `prompt_version`; no repite si ya evaluado con esa versión |
| 4 | `GenerateArticlesJob` | 15:00 y 19:00 | Para los N clusters más relevantes y M temas educativos: extracción de hechos → redacción → preguntas | Lock por cluster/tema; artículo único por (`cluster_id`) |
| 5 | `EvaluateArticlesJob` | tras 4 y cada hora | Reglas + verificación de afirmaciones con citas + evaluación editorial IA → decisión | Una evaluación por (artículo, versión de contenido) |
| 6 | `PrepareEditionJob` | 21:00 (D-1) | Selecciona la edición de D | UNIQUE(`edition_date`); advisory lock por fecha |
| 7 | `PublishEditionJob` | 00:00 (D) | Publica D y archiva la anterior **en una transacción** | Índice único parcial "solo una Published" |
| 8 | `CleanupJob` | 03:30 | Purga `source_items` no usados >30 d, `reading_sessions` >90 d, tokens caducados | Natural |

Reintentos: 3 con backoff para errores transitorios (red, 429, 5xx del proveedor); errores de validación no se reintentan (se registran y el artículo pasa a revisión o rechazo).

## 5. Generación de un artículo

1. **Dossier**: items del cluster (solo contenido permitido) + metadatos de fuentes y su nivel.
2. **Extracción de hechos** (salida estructurada): lista de afirmaciones con fecha, actores, cifras, y para cada una el item que la respalda. Afirmaciones sin respaldo se descartan aquí.
3. **Contraste**: si hay ≥2 fuentes, se marcan afirmaciones corroboradas/contradichas. Contradicción en una afirmación clave ⇒ el artículo irá a revisión.
4. **Redacción** (salida estructurada): titular, subtítulo, resumen, secciones, contexto, datos interesantes, preguntas de aprendizaje, usando **solo** los hechos extraídos + contexto general marcado como tal. Estilo de la casa en el prompt de sistema versionado (`prompt_version`).
5. **Verificación de afirmaciones**: llamada separada con los documentos fuente y **citas** activadas (Citations de la API de Anthropic) para mapear cada afirmación clave del texto final a un pasaje fuente → `article_claims` + `claim_evidence`.
6. **Evaluación** (§6) y transición de estado.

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

## 7. Selección y publicación de la edición

- **Composición objetivo** (configurable): 6–8 piezas; 2–3 `News`, 3–4 `Explainer`, 1 `Brief`; máx. 2 por categoría; diversidad de categorías ≥ 5; tiempo total estimado 10–12 min.
- **Algoritmo** (determinista, explicable, guardado en `selection_rationale`): ordenar candidatos `Approved` por (frescura para `News`, puntuación de calidad, diversidad marginal de categoría) con restricciones de composición.
- **Mínimos**: ≥ 4 piezas y ≥ 1 `News` o, en su defecto, edición reducida.
- **Alternativas cuando no hay suficiente contenido válido**, en este orden:
  1. Completar con `Explainer` aprobados no publicados (reserva educativa; se mantiene un colchón objetivo de ≥ 10).
  2. Publicar **edición reducida** (`kind = Reduced`, ≥ 3 piezas) con nota editorial.
  3. Si ni eso: **mantener la edición anterior vigente** (`Fallback`) y alertar en admin. Nunca se publica contenido que no superó controles.
- La edición preparada queda en `Ready` a las 21:00 para que un editor pueda revisarla; a las 00:00 se publica automáticamente si está `Ready`.

## 8. Resiliencia

- Si el proveedor IA está caído: la generación se pospone y reintenta; la edición se cubre con la reserva educativa; la API sigue sirviendo lo publicado.
- Presupuesto IA diario/mensual (ver `AI_INTEGRATION.md`): al alcanzarse, los jobs de generación se detienen limpiamente y se registra `Skipped` con motivo.
