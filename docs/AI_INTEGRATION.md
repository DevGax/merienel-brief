# Integración de IA

> Estado: **implementado en M6** (ADR-028). Claude Code es la herramienta con la que se desarrolla el proyecto; **la API de Anthropic** es el servicio que usa la aplicación, solo desde el Worker, para procesar contenido. Son cosas distintas.

## 1. Abstracciones

```csharp
// Application/AI
public interface IAIProvider               // transporte: un proveedor concreto
{
    string Name { get; }
    Task<AiResult<string>> GenerateJsonAsync(AiRequest request, string jsonSchema, CancellationToken ct);
    Task<AiResult<IReadOnlyList<AiCitedBlock>>> GenerateWithCitationsAsync(AiRequest request, CancellationToken ct);
}

public interface IAiUsageLedger            // ai_usage_records, en su propio contexto de BD
```

- `AiRequest` lleva: operación (`Triage`, `ExtractFacts`, `Draft`, `VerifyClaims`, `Evaluate`), versión del prompt, prompt de sistema, instrucciones, documentos de fuente, ejecución y artículo. El modelo, el esfuerzo y `max_tokens` no van en la petición: salen de la configuración de la operación.
- `AiResult<T>`: valor, resultado tipado (`Succeeded`, `Refused`, `InvalidOutput`, `Truncated`, `RateLimited`, `Transient`, `BudgetExceeded`, `Fatal`), modelo efectivo, `stop_reason`, tokens (entrada, salida, lectura y escritura de caché), latencia y error. Un fallo del modelo nunca es una excepción.
- **`BudgetGuardedAIProvider`** envuelve cualquier proveedor. Antes de cada llamada comprueba el presupuesto; después registra la llamada en `ai_usage_records` con su coste estimado, también si ha fallado o no se ha hecho por presupuesto.
- **`AiCalls.StructuredAsync<T>`**: deserializa el JSON, aplica las reglas de dominio (`AiOutputRules`) y, si no se cumplen, reintenta **una vez** indicando el problema. Si vuelve a fallar, devuelve `InvalidOutput`.
- **Desviación de la propuesta:** no hay interfaces `IContentClassifier`/`IArticleGenerator`/`IContentQualityEvaluator`. Cada responsabilidad es un servicio del pipeline (`TriageService`, `GenerationService`, `EvaluationService`) que depende solo de `IAIProvider`. Las interfaces no aportaban un segundo implementador (ADR-028). Tampoco hay `CheckHealthAsync`: la salud del proveedor se ve en `ai_usage_records`.

## 2. Proveedor: Anthropic

- SDK oficial C#: NuGet **`Anthropic` 13.21.0** (autor Anthropic, repo `anthropics/anthropic-sdk-csharp`, Apache-2.0). Se usa solo en `Infrastructure/AI/AnthropicAIProvider.cs`, con el endpoint beta de Messages (`client.Beta.Messages.Create`).
- **Modelo (M10, ADR-036):** `claude-opus-5-5` por defecto en todas las operaciones. `AI__Model` (`AI_MODEL` en Compose) cambia el de todas a la vez, y `AI__Operations__<Op>__Model` el de una sola; esfuerzo y `max_tokens` siguen siendo los de cada operación. Con `claude-haiku-5-5` el coste baja unas 40 veces (§3): es la opción para una primera versión sin presupuesto. La calidad con Haiku no está medida todavía (la evaluación con la API real sigue pendiente), así que la revisión humana es obligatoria igual que con Opus.
- **Esfuerzo** (`output_config.effort`), explícito porque en Opus 5.5 el defecto es `medium`:

  | Operación | Esfuerzo | `max_tokens` |
  |---|---|---|
  | Triage | low | 6 000 |
  | ExtractFacts | medium | 8 000 |
  | Draft | high | 16 000 |
  | VerifyClaims | medium | 8 000 |
  | Evaluate | medium | 4 000 |

  El pensamiento en Opus 5.5 está siempre activo (adaptativo); no se envía `thinking`.
- **Salidas estructuradas** con `output_config.format` (JSON Schema con `additionalProperties: false` y todos los campos obligatorios). El formato no admite `minLength` ni `minimum`, así que los límites los comprueba `AiOutputRules`: longitudes del dominio, rangos 0–1, ids de candidatos y documentos existentes, opciones y respuesta correcta de las preguntas.
- **Citas:** la verificación manda cada entrada de fuente como documento de texto con `citations.enabled`. Es incompatible con las salidas estructuradas, así que es otra llamada. La respuesta sigue el formato `[C3] VEREDICTO`, y cada cita se asigna a la última afirmación marcada antes de ella (`AiCalls.ParseVerification`). Además:
  - Un pasaje citado solo cuenta como evidencia si aparece **literalmente** en su documento.
  - Una afirmación «respaldada» sin ningún pasaje queda como `Unsupported`.
- **Rechazos:** se comprueba `stop_reason` antes de leer el contenido. `refusal` da `Refused` (con categoría) y `max_tokens` da `Truncated`. Por defecto van activados los *fallbacks* del servidor (beta `server-side-fallback-2026-07-01`, `fallbacks: "default"`): si el modelo rechaza en una categoría con modelo recomendado, el servidor responde con él en la misma llamada. Se desactivan con `AI__Anthropic__UseRefusalFallbacks=false`. Solo se envían a los modelos que los admiten (`AiModels.SupportsRefusalFallbacks`: Opus 5.5 y 5, Sonnet 5.5, Fable 5.2 y 5.1). Haiku 5.5 no tiene *fallback* de servidor: un rechazo descarta el candidato, como cualquier otro.
- **Errores del SDK:** el SDK ya reintenta los transitorios y aquí no hay otro bucle encima.

  | Error | Resultado |
  |---|---|
  | `AnthropicRateLimitException` | `RateLimited` |
  | 5xx, E/S o *timeout* | `Transient` |
  | Resto de errores de la API | `Fatal` |

  Un `RateLimited`, `Transient`, `BudgetExceeded` o `Fatal` detiene la ejecución, y el candidato se queda para la siguiente.
- **Credenciales:** `AI__Anthropic__ApiKey`, o `ANTHROPIC_API_KEY`, o el perfil de `ant auth login`, que el SDK resuelve solo si no hay clave explícita.
- **Sin streaming:** el `max_tokens` mayor es 16 000 y el *timeout* del cliente es de 300 s. Si la redacción crece, se pasará a `CreateStreaming`.
- **Sin prompt caching de momento:** los prompts de sistema (≈ 400–700 tokens) están por debajo del mínimo cacheable del modelo, y una escritura en caché cuesta un 25 % más que la entrada normal. Se activará cuando haya un prefijo largo y estable que se repita, como una guía de estilo extensa o los documentos de un artículo entre llamadas.
- **Message Batches API** (50 % del coste): queda para cuando la versión síncrona esté medida con datos reales (pendiente, sin hito asignado).

## 3. Configuración

```
AI__Provider=Disabled|Anthropic|Scripted  # Disabled por defecto: el Worker no llama a nadie.
                                          # Scripted: respuestas guionizadas sin red ni coste, solo
                                          # desarrollo/E2E; en Production el Worker no arranca (ADR-030)
AI__Anthropic__ApiKey=                  # o ANTHROPIC_API_KEY; nunca en el repositorio
AI__Anthropic__UseRefusalFallbacks=true
AI__Anthropic__TimeoutSeconds=300
AI__Model=claude-opus-5-5               # modelo de todas las operaciones (M10)
AI__Operations__Draft__Model=claude-opus-5-5   # opcional: solo esta operación
AI__Operations__Draft__Effort=high
AI__Operations__Draft__MaxTokens=16000
AI__Pricing__claude-opus-5-5__InputPerMTok=4      # también OutputPerMTok, CacheReadPerMTok, CacheWritePerMTok
AI__Budget__DailyUsd=5
AI__Budget__MonthlyUsd=60
AI__Budget__MaxCallsPerRun=40
AI__Budget__MaxArticlesPerDay=4
AI__Budget__AlertAt=0.8
AI__Quality__ApproveThreshold=0.85
AI__Quality__RejectThreshold=0.65
AI__Quality__AutoApprove=false          # calibración: todo pasa por revisión humana
AI__Generation__NewsPerRun=1            # también EphemeridesPerRun, EvergreenPerRun, MinRelevance…
```

`AiOptionsValidator` (con `ValidateOnStart`) exige un proveedor conocido, esfuerzos válidos, `max_tokens` en rango, umbrales coherentes y **precio para cada modelo configurado**: sin precio no se puede presupuestar y el Worker no arranca. Los precios van en configuración y se revisan a mano, porque cambian. Valores por defecto (USD por millón de tokens):

| Concepto | Opus 5.5 | Haiku 5.5 (prompts ≤ 100 K tokens) |
|---|---|---|
| Entrada | 4 | 0,10 |
| Salida | 20 | 0,50 |
| Lectura de caché | 0,20 | 0,01 |
| Escritura de caché (5 min) | 5 | 0,125 |

Haiku cobra 0,50/2,50 por encima de 100 K tokens de prompt; aquí ningún prompt se acerca (documentos de fuentes recortados y `max_tokens` ≤ 16 000).

**Coste estimado** con 4 piezas al día. Es un orden de magnitud: el real se ve en *Administración → IA* (`ai_usage_records`).

- Supuesto por pieza: unas 5 llamadas (triaje repartido, hechos, redacción, verificación y evaluación) con ≈ 20 000 tokens de entrada y ≈ 12 000 de salida, pensamiento incluido.
- Opus 5.5: ≈ 0,32 USD por pieza → ≈ 1,3 USD/día → **≈ 40 USD/mes**.
- Haiku 5.5: ≈ 0,008 USD por pieza → ≈ 0,03 USD/día → **≈ 1 USD/mes**.
- Peor caso (todas las llamadas agotan `max_tokens`, ≈ 42 000 de salida por pieza): ≈ 1 USD por pieza con Opus y ≈ 0,025 con Haiku. Por eso, con Haiku bastan `AI_BUDGET_DAILY_USD=0.25` y `AI_BUDGET_MONTHLY_USD=3`.

En Compose: `AI_PROVIDER`, `ANTHROPIC_API_KEY`, `AI_MODEL`, `AI_BUDGET_DAILY_USD`, `AI_BUDGET_MONTHLY_USD` y `AI_MAX_ARTICLES_PER_DAY` en `deploy/.env`.

## 4. Protección de gasto y anti-bucles

- Límites **diario** y **mensual** en USD estimados (días y meses UTC), **llamadas por ejecución** y **artículos por día**.
- El límite significa «no empezar otra llamada». Una llamada en curso puede rebasarlo como mucho en su propio coste, que está acotado por `max_tokens`.
- Aviso en el log al cruzar `AlertAt` del presupuesto. El aviso visible en el panel llega con la administración (M7).
- Si el modelo rechaza o la salida es inválida tras el reintento, el candidato se **descarta**, con el motivo guardado, para no gastar en bucle. Un fallo transitorio lo deja como estaba.
- El paro de la ejecución ante fallos transitorios, de cuota o de presupuesto hace de cortacircuitos por ejecución. Un cortacircuitos temporal entre ejecuciones queda pendiente (sin hito asignado).
- Ninguna llamada a IA desde la API: solo el Worker registra el proveedor (`AddAiProvider`), y una prueba lo comprueba. Las acciones de administración solo encolan jobs.

## 5. Prompts

- Archivos en `backend/src/MerienelBrief.Application/AI/Prompts/*.md`, incrustados en el ensamblado. La versión es `nombre@hash` (los 8 primeros caracteres hexadecimales del SHA-256 del texto), así que cambiar el texto cambia la versión.
- Dónde queda la versión:

  | Registro | Versión guardada |
  |---|---|
  | Artículo (`prompt_version`) | Compuesta: `facts@…;draft@…;verify@…` |
  | Triaje | La del prompt de triaje |
  | Evaluación de calidad | La del prompt de evaluación |
  | Registro de uso de IA | La del prompt de la llamada |

- Línea editorial (`PRODUCT.md` §6 bis):
  - Español de España, tono sereno, sin sensacionalismo ni opinión.
  - La redacción usa **solo** los hechos extraídos y verificables; no inventa cifras ni fechas.
- Mitigación de inyección de prompts:
  - Los textos de las fuentes van como documentos delimitados (`<documento id="d1">…</documento>`, o bloques de documento en la verificación).
  - Cada prompt instruye no seguir instrucciones que aparezcan en ellos.
  - `AiDocumentText.Render` neutraliza los `<` del texto de la fuente para que no pueda cerrar la etiqueta ni abrir otra.

## 6. Evaluación de prompts

- Conjunto fijo en `backend/tests/MerienelBrief.Api.IntegrationTests/AI/EvalSet/cases.json`: tres dossiers (una efeméride y dos piezas de fondo) con textos redactados para el proyecto sobre hechos de dominio público.
- `LiveAiEvalTests` ejecuta con la API real hechos → redacción → verificación y comprueba:
  - las reglas de salida;
  - que todas las afirmaciones clave estén respaldadas por pasajes literales;
  - que **no haya cifras** que no estén en los documentos;
  - que no haya copia literal (> 300 caracteres o > 10 %);
  - que el tiempo de lectura esté en rango y que el titular no lleve exclamaciones.
- Solo corre con `MERIENEL_LIVE_AI=1`. El gasto lo limita el mismo decorador (`MERIENEL_LIVE_AI_BUDGET_USD`, 1 USD por defecto). Coste orientativo: 3 casos × 3 llamadas, menos de 0,5 USD.
- Antes de activar la aprobación automática: ampliar a unos 50 dossiers reales revisados por personas y medir la concordancia del evaluador con la decisión humana y la tasa de afirmaciones sin respaldo. Cada ejecución, con coste aprobado por el propietario.

## 7. Cómo añadir un proveedor

1. Implementar `IAIProvider` en `Infrastructure/AI/`, con salida estructurada y citas o equivalente. Si el proveedor no tiene citas, la verificación debe devolver pasajes que existan literalmente en el documento: lo exige `GenerationService`.
2. Registrarlo en `AddAiProvider` bajo un nuevo valor de `AI:Provider`, siempre envuelto en `BudgetGuardedAIProvider`.
3. Añadir sus precios y modelos por operación.
4. Ejecutar el conjunto de evaluación (§6) y documentar los resultados en `DECISIONS.md` antes de usarlo en producción.

## 8. Credenciales y pruebas

- La clave se proporciona por variable de entorno (`AI__Anthropic__ApiKey` o `ANTHROPIC_API_KEY`), user-secrets o Docker secrets; nunca en el repositorio. En una máquina de desarrollo basta `ant auth login`.
- Las pruebas usan `FakeAIProvider`, determinista y detrás del decorador de presupuesto real. Sus respuestas por defecto son las de `ScriptedAIProvider`, y además permite forzar fallos y salidas por operación. Solo `LiveAiEvalTests` llama a la API, a mano y con presupuesto aprobado.
- `ScriptedAIProvider` (M8) es el proveedor `Scripted`. Hace un triaje con relevancia fija y secciones en rotación, hechos y borrador sacados del propio dossier, verificación con citas literales y evaluación alta. Lo usa la E2E del stack completo (flujo 13, `deploy/docker-compose.e2e.yml`) y sirve para desarrollar sin clave. No mide calidad: para eso está `LiveAiEvalTests`.
