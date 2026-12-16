using MerienelBrief.Domain.AI;

namespace MerienelBrief.Application.AI;

/// <summary>Documento de la fuente que se entrega al modelo. Su texto es dato, nunca instrucción.</summary>
public sealed record AiDocument(string Key, string Title, string Text);

/// <summary>
/// Una petición al modelo. <see cref="System"/> es estable (se cachea); las instrucciones y los documentos
/// varían. El modelo, el esfuerzo y el límite de salida salen de la configuración de la operación.
/// </summary>
public sealed record AiRequest(
    AiOperation Operation,
    string PromptVersion,
    string System,
    string Instructions,
    IReadOnlyList<AiDocument> Documents,
    Guid? RunId,
    Guid? ArticleId = null);

public sealed record AiUsage(long InputTokens, long OutputTokens, long CacheReadTokens, long CacheWriteTokens)
{
    public static readonly AiUsage None = new(0, 0, 0, 0);
}

/// <summary>Resultado tipado de una llamada (AI_INTEGRATION §1): nunca una excepción por un fallo del modelo.</summary>
public sealed record AiResult<T>(
    T? Value,
    AiOutcome Outcome,
    string Model,
    string StopReason,
    AiUsage Usage,
    int LatencyMs,
    string ErrorCode,
    string ErrorMessage)
{
    public bool Succeeded => Outcome == AiOutcome.Succeeded && Value is not null;

    /// <summary>Fallos que no dependen del candidato: no tiene sentido seguir con el resto en esta ejecución.</summary>
    public bool StopsRun => Outcome is AiOutcome.RateLimited or AiOutcome.Transient or AiOutcome.BudgetExceeded or AiOutcome.Fatal;

    public AiResult<TOut> With<TOut>(TOut? value, AiOutcome outcome, string errorCode = "", string errorMessage = "") =>
        new(value, outcome, Model, StopReason, Usage, LatencyMs, errorCode, errorMessage);
}

public static class AiResult
{
    public static AiResult<T> Failure<T>(AiOutcome outcome, string code, string message, string model = "") =>
        new(default, outcome, model, string.Empty, AiUsage.None, 0, code, message);
}

/// <summary>Pasaje citado por el modelo: índice del documento (orden de la petición) y texto literal de la fuente.</summary>
public sealed record AiCitation(int DocumentIndex, string CitedText, int StartChar, int EndChar);

/// <summary>Bloque de texto de la respuesta con las citas que lo respaldan.</summary>
public sealed record AiCitedBlock(string Text, IReadOnlyList<AiCitation> Citations);

/// <summary>Proveedor de IA (puerto). Las implementaciones no reintentan: el SDK ya reintenta los errores transitorios.</summary>
public interface IAIProvider
{
    string Name { get; }

    /// <summary>Salida estructurada: JSON que cumple <paramref name="jsonSchema"/> (lo garantiza el proveedor, no el contenido).</summary>
    Task<AiResult<string>> GenerateJsonAsync(AiRequest request, string jsonSchema, CancellationToken cancellationToken);

    /// <summary>Texto con citas a los documentos de la petición (verificación de afirmaciones).</summary>
    Task<AiResult<IReadOnlyList<AiCitedBlock>>> GenerateWithCitationsAsync(AiRequest request, CancellationToken cancellationToken);
}

/// <summary>Registro del consumo de IA, independiente de la transacción del artículo (un fallo no borra el gasto).</summary>
public interface IAiUsageLedger
{
    Task RecordAsync(AiUsageRecord record, CancellationToken cancellationToken);

    Task<decimal> SpentSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);

    Task<int> CallsInRunAsync(Guid runId, CancellationToken cancellationToken);
}

/// <summary>Formato común de un documento dentro del texto de la petición (salidas estructuradas).</summary>
public static class AiDocumentText
{
    public static string Render(AiDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        // El texto de la fuente no puede cerrar la etiqueta ni abrir otra: se neutralizan los «<».
        var text = document.Text.Replace("<", "‹", StringComparison.Ordinal);
        var title = document.Title.Replace("\"", "'", StringComparison.Ordinal).Replace("<", "‹", StringComparison.Ordinal);
        return $"<documento id=\"{document.Key}\" titulo=\"{title}\">\n{text}\n</documento>";
    }
}
