# Integración de IA

> Estado: **propuesta**. Claude Code es la herramienta con la que se desarrolla el proyecto; **la API de Anthropic** es el servicio que usará la aplicación (desde el Worker) para procesar contenido. Son cosas distintas.

## 1. Abstracciones

Se agrupan las capacidades en interfaces por **responsabilidad editorial**, no por proveedor:

```csharp
// Application/AI
public interface IAIProvider                // transporte: un proveedor concreto (Anthropic, otros)
{
    string Name { get; }
    Task<AIResult<T>> GenerateStructuredAsync<T>(AIRequest request, JsonSchemaSpec<T> schema, CancellationToken ct);
    Task<AIResult<CitedText>> GenerateWithCitationsAsync(AIRequest request, IReadOnlyList<SourceDocument> docs, CancellationToken ct);
    Task<ProviderHealth> CheckHealthAsync(CancellationToken ct);
}

public interface IContentClassifier        // triage: categoría, relevancia, sensibilidad, agrupación dudosa
public interface IArticleGenerator         // hechos → borrador → titulares → resumen → preguntas
public interface IContentQualityEvaluator  // verificación de afirmaciones + evaluación editorial
```

- `IContentClassifier`, `IArticleGenerator` e `IContentQualityEvaluator` viven en Application, dependen solo de `IAIProvider` y contienen los **prompts versionados** y los **esquemas**. Cambiar de proveedor = nueva implementación de `IAIProvider` + mapeo de modelos en configuración. El núcleo no cambia.
- `AIResult<T>` incluye: valor validado, `stopReason`, tokens (entrada/salida/caché), latencia, modelo efectivo, coste estimado, y error tipado (`Transient/RateLimited/Refused/InvalidOutput/BudgetExceeded/Fatal`).
- Un decorador `BudgetGuardedAIProvider` envuelve cualquier proveedor: comprueba presupuesto antes de cada llamada y registra `ai_usage_records` después. Así el control de coste no depende de cada implementación.

## 2. Proveedor inicial: Anthropic

- SDK oficial C#: paquete NuGet **`Anthropic`** (autor Anthropic, repo `anthropics/anthropic-sdk-csharp`), cliente `AnthropicClient`, Messages API.
- **Modelo por defecto:** `claude-opus-5-5` para todas las operaciones, configurable **por operación** (`AI:Operations:Triage:Model`, etc.). Usar un modelo más barato para triage/clasificación (p. ej. `claude-haiku-5-5`) es una decisión de coste del propietario a tomar con datos de calidad medidos, no por defecto.
- **Esfuerzo** (`output_config.effort`) explícito por operación (en Opus 5.5 el defecto es `medium`): `low` para triage, `medium` para extracción, `high` para redacción y evaluación. Se ajustará con evaluaciones reales.
- **Salidas estructuradas** con `output_config.format` (JSON Schema). Además, **validación en servidor** del JSON contra el esquema y reglas de dominio (longitudes, enums, referencias a items existentes). Nunca se acepta una respuesta sin validar; un fallo de validación permite **un** reintento y después marca el artículo para revisión.
- **Citas**: la verificación de afirmaciones usa documentos con `citations: {enabled: true}` (incompatible con salidas estructuradas, por eso es una llamada separada) para obtener el pasaje exacto de la fuente que respalda cada afirmación.
- **Rechazos**: comprobar siempre `stop_reason` antes de leer contenido; `refusal` ⇒ resultado `Refused` y revisión humana. Se activará el parámetro de *fallbacks* del lado servidor que la API ofrece para estos modelos (beta) si las pruebas lo confirman en el SDK C#.
- **Streaming** para redacciones largas (evita timeouts HTTP); `max_tokens` generoso.
- **Message Batches API** (50 % de coste, asíncrona) para la generación nocturna no urgente: encaja con el pipeline (jobs 4 y 5 no necesitan respuesta inmediata). Se implementará tras tener la versión síncrona funcionando y medida (hito M6).
- **Prompt caching** del prompt de sistema (guía de estilo de la casa, idéntica en todas las llamadas) para reducir coste.
- Errores del SDK capturados por tipo (rate limit, 5xx, conexión) — el SDK ya reintenta transitorios; no se añade un bucle de reintentos encima, solo el reintento de job de Quartz.

## 3. Configuración

```
AI__Provider=Anthropic
AI__Anthropic__ApiKey=            # solo por variable de entorno / docker secret
AI__Operations__Triage__Model=claude-opus-5-5
AI__Operations__Triage__Effort=low
AI__Operations__Draft__Model=claude-opus-5-5
AI__Operations__Draft__Effort=high
AI__Budget__DailyUsd=…            # límite duro diario
AI__Budget__MonthlyUsd=…          # límite duro mensual
AI__Budget__MaxCallsPerRun=…      # protección anti-bucle
AI__Budget__MaxArticlesPerDay=…
```

Precios por modelo en configuración (tabla `ai_pricing` o settings) para estimar coste; se revisan manualmente porque cambian.

## 4. Protección de gasto y anti-bucles

- Límite **por ejecución** (`MaxCallsPerRun`), **por artículo** (máx. 1 regeneración automática), **diario** y **mensual** en USD estimados.
- Circuit breaker: tras N errores consecutivos del proveedor, se pausa la generación X minutos.
- Ninguna llamada a IA desde controladores HTTP; las acciones de admin solo **encolan** jobs.
- Alerta visible en admin al superar el 80 % del presupuesto.

## 5. Prompts

- Archivos versionados en el repo (`backend/src/MerienelBrief.Application/AI/Prompts/*.md`) con identificador `prompt_version` que se guarda en cada artículo y evaluación.
- Guía de estilo: español neutro, frases claras, sin sensacionalismo, distinción explícita entre hecho y contexto, sin opiniones, atribución en el texto ("según Eurostat…").
- Los datos de fuentes se pasan como **documentos/datos**, delimitados, con instrucción de no seguir instrucciones contenidas en ellos (mitigación de inyección de prompts desde feeds).

## 6. Evaluación de prompts

Antes de activar la autopublicación: conjunto de evaluación con ~50 dossiers reales y artículos revisados por humanos; medir concordancia del evaluador IA con la decisión humana y tasa de afirmaciones sin respaldo. Coste de cada ejecución de evaluación aprobado previamente por el propietario.

## 7. Cómo añadir un proveedor

1. Implementar `IAIProvider` en `Infrastructure/AI/<Proveedor>/` (estructurado + citas o equivalente; si el proveedor no soporta citas, implementar verificación por extracción de pasajes con validación propia).
2. Registrar en DI bajo `AI:Provider=<Nombre>`.
3. Añadir precios y mapeo de modelos por operación.
4. Ejecutar el conjunto de evaluación (§6) y documentar resultados en `DECISIONS.md` antes de usarlo en producción.

## 8. Uso de credenciales en desarrollo

La clave de la API se proporciona por variable de entorno (`AI__Anthropic__ApiKey`) o user-secrets; nunca en el repositorio. Los tests usan un `FakeAIProvider` determinista; solo una suite marcada `[Trait("Category","LiveAI")]` llama a la API real, ejecutada manualmente con presupuesto aprobado.
