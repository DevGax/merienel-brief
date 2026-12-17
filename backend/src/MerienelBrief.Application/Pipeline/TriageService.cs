using System.Globalization;
using System.Text;
using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.AI;
using MerienelBrief.Domain.AI;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Domain.Topics;
using MerienelBrief.Application.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Application.Pipeline;

/// <summary>
/// Triaje con IA (CONTENT_PIPELINE §4, job 3): decide sección, relevancia, aptitud y sensibilidad de las
/// historias recientes y de los temas propuestos, en lotes. El umbral mínimo de relevancia es determinista.
/// </summary>
public sealed class TriageService(IAppDbContext db, IAIProvider ai, TimeProvider clock, EditorialSettingsStore editorialSettings)
{
    private const int MaxItemsPerStory = 5;
    private const int ExcerptChars = 400;

    private sealed record Candidate(string Key, StoryCluster? Cluster, TopicBacklogItem? Topic, string Text);

    public async Task<StepResult> RunAsync(Guid runId, CancellationToken cancellationToken)
    {
        var settings = await editorialSettings.AiAsync(cancellationToken);
        if (settings.Provider == AiProviders.Disabled)
        {
            return AiSteps.Disabled();
        }

        var now = clock.GetUtcNow();
        var candidates = await LoadCandidatesAsync(now, settings.Generation.TriageMaxCandidates, cancellationToken);
        var categories = await db.Categories.Where(c => c.IsEnabled && c.DeletedAt == null)
            .ToDictionaryAsync(c => c.Slug, c => c.Id, StringComparer.Ordinal, cancellationToken);

        int selected = 0, discarded = 0;
        AiOutcome? stop = null;
        foreach (var batch in candidates.Chunk(settings.Generation.TriageBatchSize))
        {
            var keys = batch.Select(c => c.Key).ToList();
            var request = new AiRequest(
                AiOperation.Triage,
                PromptLibrary.Triage.Version,
                PromptLibrary.Triage.Text,
                $"Secciones permitidas: {string.Join(", ", categories.Keys)}.\n\n{string.Join("\n", batch.Select(c => c.Text))}",
                [],
                runId);
            var result = await AiCalls.StructuredAsync<TriageOutput>(
                ai, request, AiSchemas.Triage(categories.Keys), o => AiOutputRules.Triage(o, keys), cancellationToken);
            if (!result.Succeeded)
            {
                stop = result.Outcome;
                if (result.StopsRun)
                {
                    break;
                }

                continue;
            }

            foreach (var item in result.Value!.Items)
            {
                var candidate = batch.Single(c => c.Key == item.Id);
                var suitable = item.Suitable && item.Relevance >= settings.Generation.MinRelevance;
                var verdict = new TriageVerdict(
                    categories.TryGetValue(item.Category, out var categoryId) ? categoryId : null,
                    item.Relevance, suitable, item.Sensitive, item.Reason, PromptLibrary.Triage.Version);
                candidate.Cluster?.RecordTriage(verdict, now);
                candidate.Topic?.RecordTriage(verdict);
                _ = suitable ? selected++ : discarded++;
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        return AiSteps.Result(candidates.Count, selected, selected + discarded, stop, new { candidates = candidates.Count, selected, discarded, prompt = PromptLibrary.Triage.Version });
    }

    private async Task<List<Candidate>> LoadCandidatesAsync(DateTimeOffset now, int max, CancellationToken cancellationToken)
    {
        var since = now - StoryCluster.OpenWindow;
        var clusters = await db.StoryClusters
            .Where(c => c.TriageStatus == TriageStatus.Pending && c.LastSeenAt >= since)
            .OrderByDescending(c => c.ItemCount).ThenByDescending(c => c.LastSeenAt)
            .Take(max)
            .ToListAsync(cancellationToken);
        var ids = clusters.Select(c => c.Id).ToList();
        var items = (await db.SourceItems
            .Where(i => i.ClusterId != null && ids.Contains(i.ClusterId.Value))
            .Select(i => new { ClusterId = i.ClusterId!.Value, i.Title, i.Excerpt, i.FetchedAt })
            .ToListAsync(cancellationToken))
            .ToLookup(i => i.ClusterId);

        var topics = await db.TopicBacklog
            .Where(t => t.Status == TopicStatus.Proposed)
            .OrderBy(t => t.CreatedAt)
            .Take(Math.Max(0, max - clusters.Count))
            .ToListAsync(cancellationToken);

        var result = new List<Candidate>();
        foreach (var cluster in clusters)
        {
            var text = new StringBuilder($"<candidato id=\"c{result.Count + 1}\" tipo=\"historia\">\n");
            foreach (var item in items[cluster.Id].OrderBy(i => i.FetchedAt).Take(MaxItemsPerStory))
            {
                text.Append(CultureInfo.InvariantCulture, $"- {item.Title}");
                if (!string.IsNullOrWhiteSpace(item.Excerpt))
                {
                    text.Append(" — ").Append(item.Excerpt.Length > ExcerptChars ? item.Excerpt[..ExcerptChars] : item.Excerpt);
                }

                text.Append('\n');
            }

            result.Add(new Candidate($"c{result.Count + 1}", cluster, null, text.Append("</candidato>").ToString()));
        }

        foreach (var topic in topics)
        {
            var date = topic.AnniversaryMonth is { } m && topic.AnniversaryDay is { } d
                ? string.Create(CultureInfo.InvariantCulture, $" fecha=\"{d:D2}/{m:D2}\" año=\"{topic.EventYear}\"")
                : string.Empty;
            var key = $"c{result.Count + 1}";
            result.Add(new Candidate(key, null, topic, $"<candidato id=\"{key}\" tipo=\"{(topic.Origin == TopicOrigin.Ephemeris ? "efeméride" : "tema")}\"{date}>\n- {topic.Title}\n</candidato>"));
        }

        return result;
    }
}

/// <summary>Cierre común de los pasos con IA.</summary>
internal static class AiSteps
{
    public static StepResult Disabled() =>
        new(JobRunStatus.Skipped, 0, 0, "IA desactivada (AI:Provider = Disabled).", null);

    /// <summary>
    /// Sin parada: <c>Succeeded</c>. Con parada tras haber procesado algo: <c>PartiallySucceeded</c>. Sin
    /// procesar nada: <c>Skipped</c> si fue por presupuesto (no es un error, CONTENT_PIPELINE §8) y
    /// <c>Failed</c> en otro caso.
    /// </summary>
    public static StepResult Result(int itemsIn, int itemsOut, int processed, AiOutcome? stop, object details)
    {
        var done = StepResult.Done(itemsIn, itemsOut, details);
        if (stop is null)
        {
            return done;
        }

        var status = processed > 0 ? JobRunStatus.PartiallySucceeded
            : stop == AiOutcome.BudgetExceeded ? JobRunStatus.Skipped
            : JobRunStatus.Failed;
        var summary = stop == AiOutcome.BudgetExceeded ? "Presupuesto de IA agotado (ver ai_usage_records)." : $"La IA respondió {stop}.";
        return done with { Status = status, ErrorSummary = summary };
    }
}
