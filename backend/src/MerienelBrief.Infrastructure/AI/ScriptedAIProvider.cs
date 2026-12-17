using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MerienelBrief.Application.AI;
using MerienelBrief.Domain.AI;

namespace MerienelBrief.Infrastructure.AI;

/// <summary>
/// Proveedor de IA guionizado para desarrollo y la E2E del stack completo (<c>AI:Provider=Scripted</c>):
/// responde sin red ni coste con salidas válidas construidas a partir de la propia petición (candidatos,
/// documentos, afirmaciones). El Worker se niega a arrancar con él en Production (<see cref="AiSetup"/>).
/// Las pruebas de integración lo envuelven para inyectar fallos.
/// </summary>
public sealed partial class ScriptedAIProvider : IAIProvider
{
    public const string Model = "scripted";

    public string Name => AiProviders.Scripted;

    /// <summary>Relevancia que devuelve el triaje.</summary>
    public double TriageRelevance { get; set; } = 0.8;

    public bool TriageSensitive { get; set; }

    /// <summary>Veredicto de la verificación para cada afirmación.</summary>
    public string Verdict { get; set; } = "RESPALDADA";

    public void Reset()
    {
        TriageRelevance = 0.8;
        TriageSensitive = false;
        Verdict = "RESPALDADA";
    }

    public Task<AiResult<string>> GenerateJsonAsync(AiRequest request, string jsonSchema, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        object value = request.Operation switch
        {
            AiOperation.Triage => Triage(request),
            AiOperation.ExtractFacts => Facts(request),
            AiOperation.Draft => Draft(request),
            AiOperation.Evaluate => new { clarity = 0.95, relevance = 0.9, categoryFit = 0.95, nonSensational = 0.95, headline = 0.95, notes = new[] { "Correcto." } },
            _ => throw new InvalidOperationException($"Operación sin salida estructurada: {request.Operation}"),
        };
        return Task.FromResult(Ok(JsonSerializer.Serialize(value)));
    }

    public Task<AiResult<IReadOnlyList<AiCitedBlock>>> GenerateWithCitationsAsync(AiRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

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

    public static AiResult<T> Ok<T>(T value) =>
        new(value, AiOutcome.Succeeded, Model, "end_turn", AiUsage.None, 5, string.Empty, string.Empty);

    private object Triage(AiRequest request)
    {
        var allowed = AllowedSections().Match(request.Instructions).Groups[1].Value.Split(", ", StringSplitOptions.RemoveEmptyEntries);
        return new
        {
            // Secciones en rotación, para que una edición compuesta con estas piezas respete el máximo por sección.
            items = CandidateId().Matches(request.Instructions).Select((m, i) => new
            {
                id = m.Groups[1].Value,
                category = allowed.Length == 0 ? string.Empty : allowed[i % allowed.Length],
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
            new { text = $"Hecho principal sobre «{Clip(request.Documents[0].Title, 120)}».", importance = "Key", documents = new[] { request.Documents[0].Key } },
            new { text = "Un detalle de contexto que ayuda a entenderlo.", importance = "Supporting", documents = request.Documents.Select(d => d.Key).ToArray() },
        },
    };

    private static object Draft(AiRequest request)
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

        var title = request.Documents.Count > 0 ? request.Documents[0].Title : "un hallazgo";
        return new
        {
            // Titular y resumen salen del documento: dos piezas guionizadas no deben parecer duplicadas.
            headline = Clip(title, 100),
            subheadline = "Lo esencial del hecho en una frase.",
            summary = $"Una mirada breve a {Clip(title, 120)}.",
            body = body.ToString().Trim(),
            context = "El contexto ayuda a entender por qué importa.",
            keyFacts = new[] { "Primer dato clave.", "Segundo dato clave.", "Tercer dato clave." },
            questions = new[]
            {
                new { prompt = "¿Qué explica la pieza?", options = new[] { "Lo ocurrido", "Una receta", "Un horóscopo" }, correctOption = 0, explanation = "La pieza explica lo ocurrido." },
            },
        };
    }

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max].TrimEnd();

    [GeneratedRegex("id=\"(c\\d+)\"")]
    private static partial Regex CandidateId();

    [GeneratedRegex(@"Secciones permitidas: ([^.\n]*)\.")]
    private static partial Regex AllowedSections();

    [GeneratedRegex(@"\[C(\d+)\]")]
    private static partial Regex ClaimMarker();
}
