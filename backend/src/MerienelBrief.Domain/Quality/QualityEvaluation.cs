using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Quality;

public enum Evaluator
{
    /// <summary>Puertas y criterios deterministas.</summary>
    Rules,

    /// <summary>Evaluación editorial con IA (prompt distinto del redactor).</summary>
    Ai,

    Human,
}

public enum QualityDecision
{
    AutoPublishable,
    NeedsReview,
    Reject,
}

/// <summary>
/// Registro inmutable de una evaluación de calidad: puntuaciones por criterio, decisión y motivos.
/// Junto con <c>editorial_reviews</c> responde a «¿por qué se aprobó o rechazó?».
/// </summary>
public sealed class QualityEvaluation
{
    public const int MaxReasons = 20;
    public const int ReasonMaxLength = 500;

    private QualityEvaluation(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; private set; }

    public Guid ArticleId { get; private set; }

    public Guid? RunId { get; private set; }

    public Evaluator Evaluator { get; private set; }

    /// <summary>JSON con la puntuación de cada criterio (0–1).</summary>
    public string Scores { get; private set; } = "{}";

    public decimal OverallScore { get; private set; }

    public QualityDecision Decision { get; private set; }

    public string[] Reasons { get; private set; } = [];

    public string PromptVersion { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public static QualityEvaluation Record(
        Guid id, Guid articleId, Guid? runId, Evaluator evaluator, string scoresJson, decimal overallScore,
        QualityDecision decision, IEnumerable<string> reasons, string? promptVersion, DateTimeOffset now)
    {
        if (overallScore is < 0 or > 1)
        {
            throw new DomainException("invalid-quality-score", "La puntuación va de 0 a 1.");
        }

        ArgumentNullException.ThrowIfNull(reasons);
        return new QualityEvaluation(id)
        {
            ArticleId = articleId,
            RunId = runId,
            Evaluator = evaluator,
            Scores = string.IsNullOrWhiteSpace(scoresJson) ? "{}" : scoresJson,
            OverallScore = decimal.Round(overallScore, 4),
            Decision = decision,
            Reasons = reasons
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Select(r => r.Trim() is var t && t.Length > ReasonMaxLength ? t[..ReasonMaxLength] : r.Trim())
                .Take(MaxReasons)
                .ToArray(),
            PromptVersion = promptVersion ?? string.Empty,
            CreatedAt = now,
        };
    }
}
