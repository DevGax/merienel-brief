using System.Text.Json;
using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.AI;
using MerienelBrief.Domain.AI;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Domain.Quality;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Application.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Application.Pipeline;

/// <summary>
/// Evaluación (CONTENT_PIPELINE §6, job 5): mide el artículo (fuentes, trazabilidad, legibilidad, copia
/// literal, duplicados), pide la valoración editorial a la IA con un prompt distinto del redactor y aplica
/// <see cref="QualityScoring"/>. La decisión se ejecuta siempre con <see cref="ArticleWorkflow"/>: si el
/// artículo no supera las puertas de publicación, nunca llega a <c>Approved</c>.
/// </summary>
public sealed partial class EvaluationService(
    IAppDbContext db,
    IAIProvider ai,
    TimeProvider clock,
    EditorialSettingsStore editorialSettings,
    ILogger<EvaluationService> logger)
{
    private const int MaxPerRun = 20;

    public async Task<StepResult> RunAsync(Guid runId, CancellationToken cancellationToken)
    {
        var settings = await editorialSettings.AiAsync(cancellationToken);
        if (settings.Provider == AiProviders.Disabled)
        {
            return AiSteps.Disabled();
        }

        var pending = await db.Articles
            .Include(a => a.Sources).Include(a => a.Claims).ThenInclude(c => c.Evidence)
            .Where(a => a.Status == ArticleStatus.Processing && a.PromptVersion != string.Empty && a.DeletedAt == null)
            .OrderBy(a => a.CreatedAt)
            .Take(MaxPerRun)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        var decisions = new Dictionary<QualityDecision, int>();
        AiOutcome? stop = null;
        foreach (var article in pending)
        {
            var (decision, deferred) = await EvaluateAsync(article, runId, settings, cancellationToken);
            if (decision is null)
            {
                stop = deferred;
                break;
            }

            decisions[decision.Value] = decisions.GetValueOrDefault(decision.Value) + 1;
        }

        var evaluated = decisions.Values.Sum();
        return AiSteps.Result(pending.Count, evaluated, evaluated, stop, new
        {
            pending = pending.Count,
            approved = decisions.GetValueOrDefault(QualityDecision.AutoPublishable),
            review = decisions.GetValueOrDefault(QualityDecision.NeedsReview),
            rejected = decisions.GetValueOrDefault(QualityDecision.Reject),
            prompt = PromptLibrary.Evaluate.Version,
        });
    }

    /// <returns>La decisión, o <c>null</c> y el motivo si la IA no está disponible ahora (el artículo se reintenta en otra ejecución).</returns>
    private async Task<(QualityDecision? Decision, AiOutcome? Deferred)> EvaluateAsync(Article article, Guid runId, AiOptions settings, CancellationToken cancellationToken)
    {
        var category = await db.Categories.Where(c => c.Id == article.CategoryId).Select(c => c.Name).FirstAsync(cancellationToken);
        var aiResult = await AiCalls.StructuredAsync<EvaluationOutput>(
            ai,
            new AiRequest(AiOperation.Evaluate, PromptLibrary.Evaluate.Version, PromptLibrary.Evaluate.Text,
                $"<seccion>{category}</seccion>\n<pieza>\n# {article.Headline}\n\n{article.Subheadline}\n\n{article.Summary}\n\n{article.BodyMarkdown}\n\nContexto: {article.Context}\n</pieza>",
                [], runId, article.Id),
            AiSchemas.Evaluation, AiOutputRules.Evaluation, cancellationToken);
        if (aiResult.StopsRun)
        {
            LogDeferred(logger, article.Id, aiResult.Outcome);
            return (null, aiResult.Outcome);
        }

        var aiScores = aiResult.Value is { } v ? new AiEditorialScores(v.Clarity, v.Relevance, v.CategoryFit, v.NonSensational, v.Headline) : null;
        var inputs = await MeasureAsync(article, aiScores, settings.Quality, cancellationToken);
        var outcome = QualityScoring.Evaluate(inputs, new QualityThresholds(
            Approve: settings.Quality.ApproveThreshold,
            Reject: settings.Quality.RejectThreshold,
            AutoApprove: settings.Quality.AutoApprove));

        var now = clock.GetUtcNow();
        if (aiResult.Value is { } ev)
        {
            db.QualityEvaluations.Add(QualityEvaluation.Record(
                Guid.CreateVersion7(), article.Id, runId, Evaluator.Ai, JsonSerializer.Serialize(ev, AiSchemas.Json),
                (decimal)((ev.Clarity + ev.Relevance + ev.CategoryFit + ev.NonSensational + ev.Headline) / 5),
                outcome.Decision, ev.Notes, PromptLibrary.Evaluate.Version, now));
        }

        var reasons = outcome.Reasons.ToList();
        if (!aiResult.Succeeded)
        {
            reasons.Add($"Evaluación con IA: {aiResult.Outcome} ({aiResult.ErrorMessage}).");
        }

        db.QualityEvaluations.Add(QualityEvaluation.Record(
            Guid.CreateVersion7(), article.Id, runId, Evaluator.Rules,
            JsonSerializer.Serialize(new { scores = outcome.Scores, measures = Measures(inputs) }, AiSchemas.Json),
            outcome.Score, outcome.Decision, reasons, PromptLibrary.Evaluate.Version, now));
        article.RecordQualityScore(outcome.Score);
        Apply(article, outcome, reasons, now);
        await db.SaveChangesAsync(cancellationToken);
        LogEvaluated(logger, article.Id, outcome.Score, outcome.Decision, article.Status);
        return (outcome.Decision, null);
    }

    private void Apply(Article article, QualityOutcome outcome, IReadOnlyList<string> reasons, DateTimeOffset now)
    {
        var notes = Notes(outcome, reasons);
        if (outcome.Decision == QualityDecision.Reject)
        {
            db.EditorialReviews.Add(ArticleWorkflow.Transition(article, ArticleStatus.Rejected, ReviewAction.Reject, null, notes, now, Guid.CreateVersion7()));
            return;
        }

        db.EditorialReviews.Add(ArticleWorkflow.Transition(article, ArticleStatus.PendingReview, ReviewAction.SubmitForReview, null, notes, now, Guid.CreateVersion7()));
        if (outcome.Decision == QualityDecision.AutoPublishable && article.Kind != ArticleKind.News)
        {
            // Las puertas de ArticleWorkflow (fuentes, afirmaciones clave respaldadas) mandan sobre la puntuación.
            try
            {
                db.EditorialReviews.Add(ArticleWorkflow.Transition(article, ArticleStatus.Approved, ReviewAction.Approve, null, "Aprobación automática por calidad.", now, Guid.CreateVersion7()));
            }
            catch (Domain.Common.DomainException ex)
            {
                LogAutoApproveBlocked(logger, article.Id, ex.Message);
            }
        }
    }

    private async Task<QualityInputs> MeasureAsync(Article article, AiEditorialScores? aiScores, QualityOptions quality, CancellationToken cancellationToken)
    {
        var itemIds = article.Sources.Where(s => s.SourceItemId != null).Select(s => s.SourceItemId!.Value).ToList();
        var items = await db.SourceItems.Where(i => itemIds.Contains(i.Id))
            .Join(db.ContentSources, i => i.SourceId, s => s.Id, (i, s) => new { i.Id, i.Excerpt, s.ReliabilityTier })
            .ToListAsync(cancellationToken);
        var primaryItem = article.Sources.Where(s => s.Role == SourceRole.Primary).Select(s => s.SourceItemId).FirstOrDefault();
        var primaryTier = items.Where(i => i.Id == primaryItem).Select(i => (int?)i.ReliabilityTier).FirstOrDefault();

        var text = $"{article.Summary}\n{article.BodyMarkdown}\n{article.Context}";
        var (longest, share) = TextMetrics.LiteralOverlap(text, items.Select(i => i.Excerpt ?? string.Empty));

        var since = clock.GetUtcNow().AddDays(-quality.DuplicateWindowDays);
        var recent = await db.Articles
            .Where(a => a.Id != article.Id && a.CreatedAt >= since && a.Status != ArticleStatus.Rejected && a.DeletedAt == null)
            .Select(a => a.Headline + " " + a.Summary)
            .ToListAsync(cancellationToken);
        var mine = $"{article.Headline} {article.Summary}";
        var similarity = recent.Count == 0 ? 0 : recent.Max(r => SourceText.TitleSimilarity(mine, r));

        return new QualityInputs(
            article.Kind,
            article.ReadingTimeSeconds,
            article.IsSensitive,
            article.Claims.Select(c => (c.Importance, c.Support)).ToList(),
            article.Sources.Count,
            article.Sources.Select(s => s.Publisher).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            primaryTier ?? (items.Count == 0 ? null : items.Min(i => i.ReliabilityTier)),
            primaryTier is not null,
            aiScores,
            TextMetrics.Legibility(article.BodyMarkdown),
            longest,
            share,
            similarity);
    }

    private static object Measures(QualityInputs i) => new
    {
        i.ReadingTimeSeconds,
        i.SourceCount,
        i.IndependentPublishers,
        i.BestReliabilityTier,
        i.HasPrimarySource,
        i.Legibility,
        i.LongestLiteralRunChars,
        i.LiteralShare,
        i.MaxSimilarityToRecent,
    };

    private static string Notes(QualityOutcome outcome, IReadOnlyList<string> reasons)
    {
        var text = $"Calidad {outcome.Score:0.00} → {outcome.Decision}. {string.Join(" ", reasons)}";
        return text.Length > EditorialReview.NotesMaxLength ? text[..EditorialReview.NotesMaxLength] : text;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Artículo {ArticleId} evaluado: {Score} → {Decision} ({Status})")]
    private static partial void LogEvaluated(ILogger logger, Guid articleId, decimal score, QualityDecision decision, ArticleStatus status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Evaluación del artículo {ArticleId} aplazada: la IA respondió {Outcome}")]
    private static partial void LogDeferred(ILogger logger, Guid articleId, AiOutcome outcome);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Aprobación automática del artículo {ArticleId} bloqueada por las puertas: {Reason}")]
    private static partial void LogAutoApproveBlocked(ILogger logger, Guid articleId, string reason);
}
