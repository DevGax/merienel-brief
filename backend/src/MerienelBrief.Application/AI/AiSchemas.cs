using System.Text.Json;
using System.Text.Json.Serialization;
using MerienelBrief.Domain.Articles;

namespace MerienelBrief.Application.AI;

/// <summary>
/// Esquemas de salida estructurada y sus tipos. El esquema garantiza la forma; los límites (longitudes,
/// rangos, referencias válidas) los comprueba <see cref="AiOutputRules"/>, porque las salidas
/// estructuradas no admiten <c>minimum</c>/<c>maxLength</c>.
/// </summary>
public static class AiSchemas
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Triage(IEnumerable<string> categorySlugs)
    {
        var categories = JsonSerializer.Serialize(categorySlugs.Prepend(string.Empty).ToArray());
        return """
        {"type":"object","additionalProperties":false,"required":["items"],"properties":{
          "items":{"type":"array","items":{"type":"object","additionalProperties":false,
            "required":["id","category","relevance","suitable","sensitive","reason"],
            "properties":{
              "id":{"type":"string"},
              "category":{"type":"string","enum":__CATEGORIES__},
              "relevance":{"type":"number"},
              "suitable":{"type":"boolean"},
              "sensitive":{"type":"boolean"},
              "reason":{"type":"string"}}}}}}
        """.Replace("__CATEGORIES__", categories, StringComparison.Ordinal);
    }

    public const string Facts = """
        {"type":"object","additionalProperties":false,"required":["facts"],"properties":{
          "facts":{"type":"array","items":{"type":"object","additionalProperties":false,
            "required":["text","importance","documents"],
            "properties":{
              "text":{"type":"string"},
              "importance":{"type":"string","enum":["Key","Supporting"]},
              "documents":{"type":"array","items":{"type":"string"}}}}}}}
        """;

    public const string Draft = """
        {"type":"object","additionalProperties":false,
         "required":["headline","subheadline","summary","body","context","keyFacts","questions"],
         "properties":{
          "headline":{"type":"string"},
          "subheadline":{"type":"string"},
          "summary":{"type":"string"},
          "body":{"type":"string"},
          "context":{"type":"string"},
          "keyFacts":{"type":"array","items":{"type":"string"}},
          "questions":{"type":"array","items":{"type":"object","additionalProperties":false,
            "required":["prompt","options","correctOption","explanation"],
            "properties":{
              "prompt":{"type":"string"},
              "options":{"type":"array","items":{"type":"string"}},
              "correctOption":{"type":"integer"},
              "explanation":{"type":"string"}}}}}}
        """;

    public const string Evaluation = """
        {"type":"object","additionalProperties":false,
         "required":["clarity","relevance","categoryFit","nonSensational","headline","notes"],
         "properties":{
          "clarity":{"type":"number"},
          "relevance":{"type":"number"},
          "categoryFit":{"type":"number"},
          "nonSensational":{"type":"number"},
          "headline":{"type":"number"},
          "notes":{"type":"array","items":{"type":"string"}}}}
        """;
}

public sealed record TriageOutput(IReadOnlyList<TriageItemOutput> Items);

public sealed record TriageItemOutput(string Id, string Category, double Relevance, bool Suitable, bool Sensitive, string Reason);

public sealed record FactsOutput(IReadOnlyList<FactOutput> Facts);

public sealed record FactOutput(string Text, ClaimImportance Importance, IReadOnlyList<string> Documents);

public sealed record DraftOutput(
    string Headline, string Subheadline, string Summary, string Body, string Context,
    IReadOnlyList<string> KeyFacts, IReadOnlyList<QuestionOutput> Questions);

public sealed record QuestionOutput(string Prompt, IReadOnlyList<string> Options, int CorrectOption, string Explanation);

public sealed record EvaluationOutput(double Clarity, double Relevance, double CategoryFit, double NonSensational, double Headline, IReadOnlyList<string> Notes);

/// <summary>Reglas de dominio sobre la salida del modelo. Devuelven el primer problema o <c>null</c>.</summary>
public static class AiOutputRules
{
    public const int MaxFacts = 12;
    public const int MinBodyWords = 120;

    public static string? Triage(TriageOutput output, IReadOnlyCollection<string> expectedIds)
    {
        var ids = output.Items.Select(i => i.Id).ToList();
        if (ids.Count != ids.Distinct(StringComparer.Ordinal).Count())
        {
            return "Hay candidatos repetidos.";
        }

        var missing = expectedIds.Except(ids, StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            return $"Faltan candidatos: {string.Join(", ", missing)}.";
        }

        var unknown = ids.Except(expectedIds, StringComparer.Ordinal).ToList();
        if (unknown.Count > 0)
        {
            return $"Candidatos desconocidos: {string.Join(", ", unknown)}.";
        }

        return output.Items.FirstOrDefault(i => !double.IsFinite(i.Relevance) || i.Relevance is < 0 or > 1) is { } bad
            ? $"Relevancia fuera de 0–1 en {bad.Id}."
            : null;
    }

    public static string? Facts(FactsOutput output, IReadOnlyCollection<string> documentKeys)
    {
        if (output.Facts.Count is 0 or > MaxFacts)
        {
            return $"Se esperaban entre 1 y {MaxFacts} hechos.";
        }

        if (!output.Facts.Any(f => f.Importance == ClaimImportance.Key))
        {
            return "Ningún hecho es clave.";
        }

        foreach (var fact in output.Facts)
        {
            if (string.IsNullOrWhiteSpace(fact.Text) || fact.Text.Length > ArticleClaim.TextMaxLength)
            {
                return $"Hecho vacío o de más de {ArticleClaim.TextMaxLength} caracteres.";
            }

            if (fact.Documents.Count == 0 || fact.Documents.Any(d => !documentKeys.Contains(d)))
            {
                return $"El hecho «{Clip(fact.Text)}» no cita documentos válidos.";
            }
        }

        return null;
    }

    public static string? Draft(DraftOutput d)
    {
        var lengths = new (string Field, string Value, int Max)[]
        {
            ("headline", d.Headline, Article.HeadlineMaxLength),
            ("subheadline", d.Subheadline, Article.SubheadlineMaxLength),
            ("summary", d.Summary, Article.SummaryMaxLength),
            ("body", d.Body, Article.BodyMaxLength),
            ("context", d.Context, Article.ContextMaxLength),
        };
        foreach (var (field, value, max) in lengths)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            {
                return $"{field} vacío o de más de {max} caracteres.";
            }
        }

        if (d.Body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length < MinBodyWords)
        {
            return $"El cuerpo tiene menos de {MinBodyWords} palabras.";
        }

        if (d.KeyFacts.Count is 0 or > Article.MaxKeyFacts || d.KeyFacts.Any(f => string.IsNullOrWhiteSpace(f) || f.Trim().Length > Article.KeyFactMaxLength))
        {
            return $"Se esperaban de 1 a {Article.MaxKeyFacts} datos clave de hasta {Article.KeyFactMaxLength} caracteres.";
        }

        if (d.Questions.Count is 0 or > 3)
        {
            return "Se esperaban de 1 a 3 preguntas.";
        }

        foreach (var q in d.Questions)
        {
            if (string.IsNullOrWhiteSpace(q.Prompt) || q.Prompt.Length > ArticleQuestion.PromptMaxLength
                || q.Options.Count is < ArticleQuestion.MinOptions or > ArticleQuestion.MaxOptions
                || q.Options.Any(o => string.IsNullOrWhiteSpace(o) || o.Length > ArticleQuestion.OptionMaxLength)
                || q.Options.Distinct(StringComparer.OrdinalIgnoreCase).Count() != q.Options.Count
                || q.CorrectOption < 0 || q.CorrectOption >= q.Options.Count
                || string.IsNullOrWhiteSpace(q.Explanation) || q.Explanation.Length > ArticleQuestion.ExplanationMaxLength)
            {
                return $"Pregunta no válida: «{Clip(q.Prompt)}».";
            }
        }

        return null;
    }

    public static string? Evaluation(EvaluationOutput e) =>
        new[] { e.Clarity, e.Relevance, e.CategoryFit, e.NonSensational, e.Headline }.Any(v => !double.IsFinite(v) || v is < 0 or > 1)
            ? "Puntuaciones fuera de 0–1."
            : null;

    private static string Clip(string? text) => text is { Length: > 60 } ? text[..60] + "…" : text ?? string.Empty;
}
