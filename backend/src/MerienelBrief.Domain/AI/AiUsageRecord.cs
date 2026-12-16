namespace MerienelBrief.Domain.AI;

/// <summary>Operaciones de IA del pipeline: cada una tiene modelo, esfuerzo y límite de salida propios.</summary>
public enum AiOperation
{
    Triage,
    ExtractFacts,
    Draft,
    VerifyClaims,
    Evaluate,
}

/// <summary>Resultado tipado de una llamada (AI_INTEGRATION §1).</summary>
public enum AiOutcome
{
    Succeeded,

    /// <summary>El modelo rechazó la petición (<c>stop_reason = refusal</c>).</summary>
    Refused,

    /// <summary>La respuesta no supera el esquema o las reglas de dominio.</summary>
    InvalidOutput,

    /// <summary>Se alcanzó <c>max_tokens</c>: la salida está incompleta.</summary>
    Truncated,
    RateLimited,
    Transient,

    /// <summary>No se llamó al proveedor: se habría superado un presupuesto.</summary>
    BudgetExceeded,
    Fatal,
}

/// <summary>
/// Una llamada al proveedor de IA con su consumo y coste estimado. Sirve para el presupuesto diario y
/// mensual, y para responder qué costó cada artículo. Solo inserción.
/// </summary>
public sealed class AiUsageRecord
{
    public const int TextMaxLength = 100;

    private AiUsageRecord(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; private set; }

    public Guid? RunId { get; private set; }

    public Guid? ArticleId { get; private set; }

    public string Provider { get; private set; } = string.Empty;

    public string Model { get; private set; } = string.Empty;

    public AiOperation Operation { get; private set; }

    public long InputTokens { get; private set; }

    public long OutputTokens { get; private set; }

    public long CacheReadTokens { get; private set; }

    public long CacheWriteTokens { get; private set; }

    public decimal EstimatedCostUsd { get; private set; }

    public int LatencyMs { get; private set; }

    public AiOutcome Outcome { get; private set; }

    public string ErrorCode { get; private set; } = string.Empty;

    public string StopReason { get; private set; } = string.Empty;

    public string PromptVersion { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public static AiUsageRecord Record(
        Guid id, Guid? runId, Guid? articleId, string provider, string model, AiOperation operation,
        long inputTokens, long outputTokens, long cacheReadTokens, long cacheWriteTokens, decimal estimatedCostUsd,
        int latencyMs, AiOutcome outcome, string? errorCode, string? stopReason, string? promptVersion, DateTimeOffset now) =>
        new(id)
        {
            RunId = runId,
            ArticleId = articleId,
            Provider = Cut(provider),
            Model = Cut(model),
            Operation = operation,
            InputTokens = Math.Max(0, inputTokens),
            OutputTokens = Math.Max(0, outputTokens),
            CacheReadTokens = Math.Max(0, cacheReadTokens),
            CacheWriteTokens = Math.Max(0, cacheWriteTokens),
            EstimatedCostUsd = Math.Max(0, decimal.Round(estimatedCostUsd, 6)),
            LatencyMs = Math.Max(0, latencyMs),
            Outcome = outcome,
            ErrorCode = Cut(errorCode),
            StopReason = Cut(stopReason),
            PromptVersion = Cut(promptVersion),
            CreatedAt = now,
        };

    private static string Cut(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length > TextMaxLength ? text[..TextMaxLength] : text;
    }
}
