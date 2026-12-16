using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MerienelBrief.Application.AI;
using MerienelBrief.Domain.AI;

namespace MerienelBrief.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Proveedor de IA determinista para las pruebas: responde con salidas válidas construidas a partir de la
/// propia petición (ids de candidatos, documentos, afirmaciones) y permite forzar fallos por operación.
/// Pasa por el mismo decorador de presupuesto que el real, así que también deja <c>ai_usage_records</c>.
/// </summary>
public sealed partial class FakeAIProvider : IAIProvider
{
    public const string Model = "claude-opus-5-5";

    private readonly ConcurrentDictionary<AiOperation, ConcurrentQueue<Func<AiRequest, object>>> _scripted = new();

    public ConcurrentQueue<AiRequest> Calls { get; } = new();

    public string Name => "Fake";

    /// <summary>Relevancia y aptitud que devuelve el triaje por defecto.</summary>
    public double TriageRelevance { get; set; } = 0.8;

    public bool TriageSensitive { get; set; }

    /// <summary>Veredicto de la verificación para cada afirmación.</summary>
    public string Verdict { get; set; } = "RESPALDADA";

    public void Reset()
    {
        _scripted.Clear();
        Calls.Clear();
        TriageRelevance = 0.8;
        TriageSensitive = false;
        Verdict = "RESPALDADA";
    }

    /// <summary>Las próximas llamadas de <paramref name="operation"/> fallan con <paramref name="outcome"/>.</summary>
    public void FailNext(AiOperation operation, AiOutcome outcome, int times = 1)
    {
        for (var i = 0; i < times; i++)
        {
            Enqueue(operation, _ => outcome);
        }
    }

    /// <summary>La próxima llamada devuelve este JSON tal cual (para probar la validación).</summary>
    public void RespondNext(AiOperation operation, string json) => Enqueue(operation, _ => json);

    public Task<AiResult<string>> GenerateJsonAsync(AiRequest request, string jsonSchema, CancellationToken cancellationToken)
    {
        Calls.Enqueue(request);
        if (Next(request) is { } scripted)
        {
            return Task.FromResult(scripted is AiOutcome outcome ? Failed<string>(outcome) : Ok((string)scripted));
        }

        object value = request.Operation switch
        {
            AiOperation.Triage => Triage(request),
            AiOperation.ExtractFacts => Facts(request),
            AiOperation.Draft => Draft(),
            AiOperation.Evaluate => new { clarity = 0.95, relevance = 0.9, categoryFit = 0.95, nonSensational = 0.95, headline = 0.95, notes = new[] { "Correcto." } },
            _ => throw new InvalidOperationException($"Operación sin salida estructurada: {request.Operation}"),
        };
        return Task.FromResult(Ok(JsonSerializer.Serialize(value)));
    }

    public Task<AiResult<IReadOnlyList<AiCitedBlock>>> GenerateWithCitationsAsync(AiRequest request, CancellationToken cancellationToken)
    {
        Calls.Enqueue(request);
        if (Next(request) is AiOutcome outcome)
        {
            return Task.FromResult(Failed<IReadOnlyList<AiCitedBlock>>(outcome));
        }

        // Cada afirmación: marcador + veredicto en un bloque y, en el siguiente, el pasaje citado del primer documento.
        var doc = request.Documents[0].Text;
        var cited = doc[..Math.Min(40, doc.Length)];
        var blocks = new List<AiCitedBlock>();
        foreach (Match m in ClaimMarker().Matches(request.Instructions))
        {
            blocks.Add(new AiCitedBlock($"\n[C{m.Groups[1].Value}] {Verdict}: según el documento, ", []));
            blocks.Add(new AiCitedBlock(cited, Verdict is "RESPALDADA" or "PARCIAL" or "CONTRADICHA" ? [new AiCitation(0, cited, 0, cited.Length)] : []));
        }

        return Task.FromResult(Ok<IReadOnlyList<AiCitedBlock>>(blocks));
    }

    private object? Next(AiRequest request) =>
        _scripted.TryGetValue(request.Operation, out var queue) && queue.TryDequeue(out var next) ? next(request) : null;

    private void Enqueue(AiOperation operation, Func<AiRequest, object> response) =>
        _scripted.GetOrAdd(operation, _ => new ConcurrentQueue<Func<AiRequest, object>>()).Enqueue(response);

    private object Triage(AiRequest request)
    {
        var allowed = AllowedSections().Match(request.Instructions).Groups[1].Value.Split(", ", StringSplitOptions.RemoveEmptyEntries);
        return new
        {
            items = CandidateId().Matches(request.Instructions).Select(m => new
            {
                id = m.Groups[1].Value,
                category = allowed.FirstOrDefault() ?? string.Empty,
                relevance = TriageRelevance,
                suitable = true,
                sensitive = TriageSensitive,
                reason = "Tema de interés general.",
            }).ToArray(),
        };
    }

    private static object Facts(AiRequest request) => new
    {
        facts = new object[]
        {
            new { text = $"Hecho principal sobre «{request.Documents[0].Title}».", importance = "Key", documents = new[] { request.Documents[0].Key } },
            new { text = "Un detalle de contexto que ayuda a entenderlo.", importance = "Supporting", documents = request.Documents.Select(d => d.Key).ToArray() },
        },
    };

    private static object Draft()
    {
        var body = new StringBuilder();
        for (var i = 0; i < 40; i++)
        {
            body.Append("La pieza explica con calma lo que ha ocurrido y por qué importa. ");
            if (i % 8 == 7)
            {
                body.Append("\n\n");
            }
        }

        return new
        {
            headline = "Un hallazgo explicado con calma para el lector curioso",
            subheadline = "Lo esencial del hecho en una frase.",
            summary = "Resumen breve y claro de la pieza generada en pruebas.",
            body = body.ToString().Trim(),
            context = "El contexto ayuda a entender por qué importa.",
            keyFacts = new[] { "Primer dato clave.", "Segundo dato clave.", "Tercer dato clave." },
            questions = new[]
            {
                new { prompt = "¿Qué explica la pieza?", options = new[] { "Lo ocurrido", "Una receta", "Un horóscopo" }, correctOption = 0, explanation = "La pieza explica lo ocurrido." },
            },
        };
    }

    private static AiResult<T> Ok<T>(T value) =>
        new(value, AiOutcome.Succeeded, Model, "end_turn", new AiUsage(1_000, 500, 0, 0), 5, string.Empty, string.Empty);

    private static AiResult<T> Failed<T>(AiOutcome outcome) =>
        new(default, outcome, Model, outcome == AiOutcome.Refused ? "refusal" : string.Empty,
            outcome is AiOutcome.Refused or AiOutcome.Truncated ? new AiUsage(1_000, 50, 0, 0) : AiUsage.None,
            5, outcome.ToString(), $"Fallo simulado: {outcome}");

    [GeneratedRegex("id=\"(c\\d+)\"")]
    private static partial Regex CandidateId();

    [GeneratedRegex(@"Secciones permitidas: ([^.\n]*)\.")]
    private static partial Regex AllowedSections();

    [GeneratedRegex(@"\[C(\d+)\]")]
    private static partial Regex ClaimMarker();
}
