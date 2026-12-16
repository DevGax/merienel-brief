using System.Globalization;
using MerienelBrief.Domain.Articles;

namespace MerienelBrief.Domain.Quality;

/// <summary>Valoraciones del evaluador editorial con IA (0–1). Nulo si la evaluación falló o fue rechazada.</summary>
public sealed record AiEditorialScores(double Clarity, double Relevance, double CategoryFit, double NonSensational, double Headline);

/// <summary>Todo lo que la decisión necesita saber del artículo, ya medido.</summary>
public sealed record QualityInputs(
    ArticleKind Kind,
    int ReadingTimeSeconds,
    bool Sensitive,
    IReadOnlyList<(ClaimImportance Importance, ClaimSupport Support)> Claims,
    int SourceCount,
    int IndependentPublishers,
    int? BestReliabilityTier,
    bool HasPrimarySource,
    AiEditorialScores? Ai,
    double Legibility,
    int LongestLiteralRunChars,
    double LiteralShare,
    double MaxSimilarityToRecent);

/// <summary>Umbrales configurables (CONTENT_PIPELINE §6.2) y modo de calibración.</summary>
public sealed record QualityThresholds(
    double Approve = 0.85,
    double Reject = 0.65,
    double DuplicateSimilarity = 0.6,
    int MaxLiteralChars = 300,
    double MaxLiteralShare = 0.10,
    bool AutoApprove = false);

public sealed record QualityOutcome(decimal Score, QualityDecision Decision, IReadOnlyDictionary<string, double> Scores, IReadOnlyList<string> Reasons);

/// <summary>
/// Puertas duras y puntuación ponderada (CONTENT_PIPELINE §6). Determinista: con las mismas medidas,
/// la misma decisión. Una puerta de rechazo o de revisión manda sobre la puntuación.
/// </summary>
public static class QualityScoring
{
    public static readonly IReadOnlyDictionary<string, double> Weights = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        ["truthfulness"] = 0.25,
        ["sourceQuality"] = 0.15,
        ["clarity"] = 0.15,
        ["relevance"] = 0.10,
        ["categoryFit"] = 0.05,
        ["nonSensational"] = 0.15,
        ["headline"] = 0.10,
        ["readingTime"] = 0.05,
    };

    /// <summary>
    /// Tiempo de lectura admitido por tipo de pieza, en segundos: una edición de 4–6 piezas tiene que caber
    /// en los 600 s diarios del lector (a 200 palabras por minuto: 200–800 palabras de actualidad, 300–1000
    /// de divulgación).
    /// </summary>
    public static (int Min, int Max) ReadingRange(ArticleKind kind) => kind switch
    {
        ArticleKind.News => (60, 240),
        ArticleKind.Explainer => (90, 300),
        ArticleKind.Brief => (20, 90),
        _ => (20, 300),
    };

    public static QualityOutcome Evaluate(QualityInputs inputs, QualityThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(thresholds);
        var rejections = new List<string>();
        var reviews = new List<string>();

        if (inputs.SourceCount == 0)
        {
            rejections.Add("Sin fuentes trazables.");
        }
        else if (inputs.Kind == ArticleKind.News && (!inputs.HasPrimarySource || inputs.BestReliabilityTier is null or > 2))
        {
            rejections.Add("Pieza de actualidad sin fuente primaria de nivel A o B.");
        }

        if (inputs.MaxSimilarityToRecent > thresholds.DuplicateSimilarity)
        {
            rejections.Add(string.Create(CultureInfo.InvariantCulture, $"Duplicado: similitud {inputs.MaxSimilarityToRecent:0.00} con una pieza reciente."));
        }

        var keyClaims = inputs.Claims.Where(c => c.Importance == ClaimImportance.Key).ToList();
        if (keyClaims.Count == 0)
        {
            reviews.Add("Sin afirmaciones clave verificables.");
        }

        var unbacked = keyClaims.Count(c => c.Support is not (ClaimSupport.Supported or ClaimSupport.Partial));
        if (unbacked > 0)
        {
            reviews.Add($"{unbacked} afirmaciones clave sin respaldo o contradichas.");
        }

        if (inputs.Ai is null)
        {
            reviews.Add("La evaluación editorial con IA no está disponible (fallo o rechazo del modelo).");
        }

        if (inputs.Sensitive)
        {
            reviews.Add("Tema sensible: siempre revisión humana.");
        }

        var (min, max) = ReadingRange(inputs.Kind);
        var readingOk = inputs.ReadingTimeSeconds >= min && inputs.ReadingTimeSeconds <= max;
        if (!readingOk)
        {
            reviews.Add($"Tiempo de lectura {inputs.ReadingTimeSeconds} s fuera del rango {min}–{max} s.");
        }

        if (inputs.LongestLiteralRunChars > thresholds.MaxLiteralChars || inputs.LiteralShare > thresholds.MaxLiteralShare)
        {
            reviews.Add(string.Create(CultureInfo.InvariantCulture,
                $"Posible copia literal: tramo de {inputs.LongestLiteralRunChars} caracteres, {inputs.LiteralShare:P0} del texto."));
        }

        var scores = Score(inputs, keyClaims, readingOk);
        var total = Weights.Sum(w => w.Value * scores[w.Key]);
        var score = decimal.Round((decimal)Math.Clamp(total, 0, 1), 4);
        var reasons = rejections.Concat(reviews).ToList();

        QualityDecision decision;
        if (rejections.Count > 0)
        {
            decision = QualityDecision.Reject;
        }
        else if ((double)score < thresholds.Reject && inputs.Ai is not null)
        {
            decision = QualityDecision.Reject;
            reasons.Add(string.Create(CultureInfo.InvariantCulture, $"Puntuación {score:0.00} por debajo de {thresholds.Reject:0.00}."));
        }
        else if (reviews.Count > 0)
        {
            decision = QualityDecision.NeedsReview;
        }
        else if ((double)score >= thresholds.Approve)
        {
            decision = thresholds.AutoApprove ? QualityDecision.AutoPublishable : QualityDecision.NeedsReview;
            if (!thresholds.AutoApprove)
            {
                reasons.Add("Calibración: la aprobación automática está desactivada; supera los umbrales y pasa a revisión.");
            }
        }
        else
        {
            decision = QualityDecision.NeedsReview;
            reasons.Add(string.Create(CultureInfo.InvariantCulture, $"Puntuación {score:0.00} entre {thresholds.Reject:0.00} y {thresholds.Approve:0.00}."));
        }

        return new QualityOutcome(score, decision, scores, reasons);
    }

    private static Dictionary<string, double> Score(QualityInputs inputs, List<(ClaimImportance Importance, ClaimSupport Support)> keyClaims, bool readingOk)
    {
        var truthfulness = keyClaims.Count == 0
            ? 0
            : keyClaims.Sum(c => c.Support switch { ClaimSupport.Supported => 1.0, ClaimSupport.Partial => 0.5, _ => 0 }) / keyClaims.Count;
        var tierBase = inputs.BestReliabilityTier switch { 1 => 0.7, 2 => 0.5, 3 => 0.3, _ => 0 };
        var sourceQuality = inputs.SourceCount == 0 ? 0 : Math.Min(1, tierBase + (0.15 * Math.Max(0, inputs.IndependentPublishers - 1)));
        var ai = inputs.Ai;
        return new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["truthfulness"] = Unit(truthfulness),
            ["sourceQuality"] = Unit(sourceQuality),
            ["clarity"] = Unit(ai is null ? 0 : (0.5 * ai.Clarity) + (0.5 * Unit(inputs.Legibility))),
            ["relevance"] = Unit(ai?.Relevance ?? 0),
            ["categoryFit"] = Unit(ai?.CategoryFit ?? 0),
            ["nonSensational"] = Unit(ai?.NonSensational ?? 0),
            ["headline"] = Unit(ai?.Headline ?? 0),
            ["readingTime"] = readingOk ? 1 : 0,
        };
    }

    private static double Unit(double value) => double.IsFinite(value) ? Math.Round(Math.Clamp(value, 0, 1), 4) : 0;
}
