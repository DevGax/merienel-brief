using System.Globalization;
using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.AI;
using MerienelBrief.Application.Common;
using MerienelBrief.Domain.AI;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Catalog;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Domain.Topics;
using MerienelBrief.Application.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Application.Pipeline;

/// <summary>
/// Generación (CONTENT_PIPELINE §5, job 4): por cada candidato elegido arma el dossier con sus entradas
/// de fuente, extrae los hechos (cada uno ligado a sus documentos), redacta solo con esos hechos y
/// verifica cada afirmación con citas. El artículo queda en <c>Processing</c> para la evaluación.
/// Como mucho un artículo por historia o tema (índices únicos).
/// </summary>
public sealed partial class GenerationService(
    IAppDbContext db,
    IAIProvider ai,
    IEditorialCalendar calendar,
    TimeProvider clock,
    EditorialSettingsStore editorialSettings,
    ILogger<GenerationService> logger)
{
    private sealed record Candidate(StoryCluster? Cluster, TopicBacklogItem? Topic, ArticleKind Kind, Guid? CategoryId, bool Sensitive, string Brief);

    private sealed record Doc(string Key, SourceItem Item, ContentSource Source)
    {
        public AiDocument ToAi() => new(
            Key,
            Item.Title,
            string.Create(CultureInfo.InvariantCulture,
                $"Fuente: {Source.Name}. Publicado: {Item.PublishedAt:yyyy-MM-dd}.\nTítulo: {Item.Title}\n\n{Item.Excerpt}"));
    }

    private enum Outcome
    {
        Created,
        Skipped,
        Discarded,

        /// <summary>No se pudo intentar (fallo transitorio, cuota o presupuesto): queda para otra ejecución.</summary>
        Deferred,
    }

    public async Task<StepResult> RunAsync(Guid runId, CancellationToken cancellationToken)
    {
        var settings = await editorialSettings.AiAsync(cancellationToken);
        if (settings.Provider == AiProviders.Disabled)
        {
            return AiSteps.Disabled();
        }

        var now = clock.GetUtcNow();
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var createdToday = await db.Articles.CountAsync(a => a.PromptVersion != string.Empty && a.CreatedAt >= dayStart, cancellationToken);
        var room = Math.Max(0, settings.Budget.MaxArticlesPerDay - createdToday);
        var candidates = (await LoadCandidatesAsync(settings.Generation, cancellationToken)).Take(room).ToList();

        var counts = new Dictionary<Outcome, int>();
        AiOutcome? stop = null;
        foreach (var candidate in candidates)
        {
            var (outcome, stopped) = await GenerateAsync(candidate, runId, settings.Generation, cancellationToken);
            counts[outcome] = counts.GetValueOrDefault(outcome) + 1;
            if (stopped is not null)
            {
                stop = stopped;
                break;
            }
        }

        var created = counts.GetValueOrDefault(Outcome.Created);
        return AiSteps.Result(candidates.Count, created, created + counts.GetValueOrDefault(Outcome.Discarded), stop, new
        {
            candidates = candidates.Count,
            created,
            skipped = counts.GetValueOrDefault(Outcome.Skipped),
            discarded = counts.GetValueOrDefault(Outcome.Discarded),
            dailyLimitReached = room == 0,
            prompt = PromptLibrary.ArticleVersion,
        });
    }

    private async Task<List<Candidate>> LoadCandidatesAsync(GenerationOptions settings, CancellationToken cancellationToken)
    {
        var news = await db.StoryClusters
            .Where(c => c.TriageStatus == TriageStatus.Selected && !db.Articles.Any(a => a.ClusterId == c.Id))
            .OrderByDescending(c => c.Relevance).ThenByDescending(c => c.ItemCount)
            .Take(settings.NewsPerRun)
            .ToListAsync(cancellationToken);

        var accepted = await db.TopicBacklog
            .Where(t => t.Status == TopicStatus.Accepted && !db.Articles.Any(a => a.TopicId == t.Id))
            .OrderByDescending(t => t.Relevance)
            .ToListAsync(cancellationToken);
        var today = calendar.Today();
        var ephemerides = accepted
            .Where(t => t.Origin == TopicOrigin.Ephemeris && t.NextAnniversary(today) is { } d && d.DayNumber - today.DayNumber <= settings.EphemerisLeadDays)
            .Take(settings.EphemeridesPerRun);
        var evergreen = accepted.Where(t => t.Origin != TopicOrigin.Ephemeris).Take(settings.EvergreenPerRun);

        var result = news.Select(c => new Candidate(c, null, ArticleKind.News, c.CategoryId, c.Sensitive,
            "Pieza de actualidad: explica qué ha pasado y por qué importa.")).ToList();
        result.AddRange(ephemerides.Select(t =>
        {
            var date = t.NextAnniversary(today)!.Value;
            var years = t.EventYear is { } y ? $" Se cumplen {date.Year - y} años." : string.Empty;
            return new Candidate(null, t, ArticleKind.Explainer, t.CategoryId, t.Sensitive,
                $"Efeméride para el {date.ToString("d 'de' MMMM", CultureInfo.GetCultureInfo("es-ES"))}.{years} No la presentes como noticia: cuenta qué ocurrió y por qué sigue siendo interesante.");
        }));
        result.AddRange(evergreen.Select(t => new Candidate(null, t, ArticleKind.Explainer, t.CategoryId, t.Sensitive,
            "Pieza divulgativa atemporal: explica el tema con claridad, sin presentarlo como noticia.")));
        return result;
    }

    private async Task<(Outcome, AiOutcome?)> GenerateAsync(Candidate candidate, Guid runId, GenerationOptions settings, CancellationToken cancellationToken)
    {
        var docs = await LoadDossierAsync(candidate, settings.MaxDocumentsPerArticle, cancellationToken);
        var categoryId = candidate.CategoryId ?? docs.Select(d => d.Source.DefaultCategoryId).FirstOrDefault(c => c is not null);
        if (docs.Count == 0 || categoryId is null)
        {
            LogSkipped(logger, candidate.Cluster?.Id ?? candidate.Topic!.Id, docs.Count == 0 ? "sin documentos de fuente disponibles" : "sin sección");
            return (Outcome.Skipped, null);
        }

        var aiDocs = docs.Select(d => d.ToAi()).ToList();
        var keys = docs.Select(d => d.Key).ToList();
        var facts = await AiCalls.StructuredAsync<FactsOutput>(
            ai,
            new AiRequest(AiOperation.ExtractFacts, PromptLibrary.Facts.Version, PromptLibrary.Facts.Text,
                $"{candidate.Brief}\nExtrae los hechos de estos documentos.", aiDocs, runId),
            AiSchemas.Facts, f => AiOutputRules.Facts(f, keys), cancellationToken);
        if (!facts.Succeeded)
        {
            return await FailAsync(candidate, facts.Outcome, facts.StopsRun, facts.ErrorMessage, cancellationToken);
        }

        var factList = facts.Value!.Facts;
        var category = await db.Categories.Where(c => c.Id == categoryId).Select(c => c.Name).FirstAsync(cancellationToken);
        var numbered = string.Join("\n", factList.Select((f, i) => $"{i + 1}. [{f.Importance}] {f.Text}"));
        var draft = await AiCalls.StructuredAsync<DraftOutput>(
            ai,
            new AiRequest(AiOperation.Draft, PromptLibrary.Draft.Version, PromptLibrary.Draft.Text,
                $"{candidate.Brief}\nSección: {category}.\n\nHechos verificados (usa solo estos):\n{numbered}", aiDocs, runId),
            AiSchemas.Draft, AiOutputRules.Draft, cancellationToken);
        if (!draft.Succeeded)
        {
            return await FailAsync(candidate, draft.Outcome, draft.StopsRun, draft.ErrorMessage, cancellationToken);
        }

        var article = Build(candidate, categoryId.Value, draft.Value!, factList, docs);

        // Se guarda antes de verificar: el borrador no se pierde si la verificación falla, y el registro
        // de uso de la verificación ya puede apuntar al artículo.
        await db.SaveChangesAsync(cancellationToken);
        var verification = await VerifyAsync(article, docs, aiDocs, runId, cancellationToken);

        foreach (var doc in docs.Where(d => article.Sources.Any(s => s.SourceItemId == d.Item.Id)))
        {
            doc.Item.MarkUsed();
        }

        candidate.Cluster?.MarkUsed();
        candidate.Topic?.MarkUsed(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        var backed = article.Claims.Count(c => c.IsBacked);
        LogCreated(logger, article.Id, article.Claims.Count, backed);
        return (Outcome.Created, verification.StopsRun ? verification.Outcome : null);
    }

    private Article Build(Candidate candidate, Guid categoryId, DraftOutput draft, IReadOnlyList<FactOutput> facts, IReadOnlyList<Doc> docs)
    {
        var now = clock.GetUtcNow();
        var id = Guid.CreateVersion7();
        var article = Article.Create(
            id, Slug.FromText(draft.Headline, id.ToString("N")[^8..]), candidate.Kind, categoryId,
            draft.Headline.Trim(), draft.Subheadline.Trim(), draft.Summary.Trim(), draft.Body.Trim(), draft.Context.Trim(),
            draft.KeyFacts.Select(f => f.Trim()).ToList());
        article.RecordGeneration(candidate.Cluster?.Id, candidate.Topic?.Id, PromptLibrary.ArticleVersion, candidate.Sensitive);

        // Fuentes: solo las que respaldan algún hecho; la primaria es la de mejor nivel de fiabilidad.
        var cited = docs.Where(d => facts.Any(f => f.Documents.Contains(d.Key))).OrderBy(d => d.Source.ReliabilityTier).ToList();
        foreach (var (doc, index) in cited.Select((d, i) => (d, i)))
        {
            if (!article.Sources.Any(s => string.Equals(s.CitedUrl, doc.Item.CanonicalUrl, StringComparison.OrdinalIgnoreCase)))
            {
                article.AddSource(Guid.CreateVersion7(), index == 0 ? SourceRole.Primary : SourceRole.Corroborating,
                    doc.Source.Name, doc.Item.Title, doc.Item.CanonicalUrl, doc.Item.FetchedAt, doc.Item.Id);
            }
        }

        foreach (var fact in facts)
        {
            article.AddClaim(Guid.CreateVersion7(), fact.Text.Trim(), fact.Importance);
        }

        foreach (var q in draft.Questions)
        {
            article.AddQuestion(Guid.CreateVersion7(), q.Prompt.Trim(), q.Options.Select(o => o.Trim()).ToList(), q.CorrectOption, q.Explanation.Trim());
        }

        db.Articles.Add(article);
        db.EditorialReviews.Add(ArticleWorkflow.Transition(
            article, ArticleStatus.Processing, ReviewAction.Process, null, $"Generado por IA ({PromptLibrary.ArticleVersion}).", now, Guid.CreateVersion7()));
        return article;
    }

    /// <summary>
    /// Verificación con citas: cada pasaje citado tiene que existir literalmente en su documento. La cita
    /// solo se guarda si la licencia de la fuente permite extractos.
    /// </summary>
    private async Task<AiResult<IReadOnlyList<AiCitedBlock>>> VerifyAsync(
        Article article, List<Doc> docs, List<AiDocument> aiDocs, Guid runId, CancellationToken cancellationToken)
    {
        var claims = article.Claims;
        var list = string.Join("\n", claims.Select(c => $"[C{c.Position}] {c.ClaimText}"));
        var result = await ai.GenerateWithCitationsAsync(
            new AiRequest(AiOperation.VerifyClaims, PromptLibrary.Verify.Version, PromptLibrary.Verify.Text,
                $"Afirmaciones a verificar:\n{list}", aiDocs, runId, article.Id),
            cancellationToken);
        if (!result.Succeeded)
        {
            LogVerificationFailed(logger, article.Id, result.Outcome, result.ErrorMessage);
            return result;
        }

        var checks = AiCalls.ParseVerification(result.Value!, claims.Count);
        foreach (var claim in claims)
        {
            if (!checks.TryGetValue(claim.Position, out var check))
            {
                claim.RecordVerification(ClaimSupport.Unsupported, []);
                continue;
            }

            var evidence = check.Citations
                .Where(c => c.DocumentIndex >= 0 && c.DocumentIndex < docs.Count && aiDocs[c.DocumentIndex].Text.Contains(c.CitedText, StringComparison.Ordinal))
                .Select(c => (docs[c.DocumentIndex].Item.Id,
                    docs[c.DocumentIndex].Source.AllowsExcerpt ? c.CitedText : null,
                    string.Create(CultureInfo.InvariantCulture, $"chars {c.StartChar}-{c.EndChar}")))
                .ToList();
            claim.RecordVerification(check.Support, evidence);
        }

        return result;
    }

    private async Task<List<Doc>> LoadDossierAsync(Candidate candidate, int max, CancellationToken cancellationToken)
    {
        var query = candidate.Cluster is { } cluster
            ? db.SourceItems.Where(i => i.ClusterId == cluster.Id)
            : db.SourceItems.Where(i => i.Id == candidate.Topic!.SourceItemId);
        var rows = await query
            .Join(db.ContentSources.Where(s => s.LicenseVerifiedAt != null), i => i.SourceId, s => s.Id, (i, s) => new { Item = i, Source = s })
            .OrderBy(x => x.Source.ReliabilityTier).ThenBy(x => x.Item.FetchedAt)
            .Take(max)
            .ToListAsync(cancellationToken);
        return rows.Select((r, i) => new Doc($"d{i + 1}", r.Item, r.Source)).ToList();
    }

    /// <summary>
    /// Fallo transitorio, de cuota o de presupuesto: el candidato se queda como está y se para la ejecución.
    /// Rechazo o salida no válida tras el reintento: el candidato se descarta para no gastar en bucle.
    /// </summary>
    private async Task<(Outcome, AiOutcome?)> FailAsync(Candidate candidate, AiOutcome outcome, bool stopsRun, string message, CancellationToken cancellationToken)
    {
        LogGenerationFailed(logger, candidate.Cluster?.Id ?? candidate.Topic!.Id, outcome, message);
        if (stopsRun)
        {
            return (Outcome.Deferred, outcome);
        }

        var reason = $"Generación fallida ({outcome}): {message}";
        candidate.Cluster?.Discard(reason);
        candidate.Topic?.Discard(reason);
        await db.SaveChangesAsync(cancellationToken);
        return (Outcome.Discarded, null);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Artículo {ArticleId} generado: {Backed}/{Claims} afirmaciones respaldadas")]
    private static partial void LogCreated(ILogger logger, Guid articleId, int claims, int backed);

    [LoggerMessage(Level = LogLevel.Information, Message = "Candidato {CandidateId} omitido: {Reason}")]
    private static partial void LogSkipped(ILogger logger, Guid candidateId, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Generación del candidato {CandidateId} fallida: {Outcome} ({Message})")]
    private static partial void LogGenerationFailed(ILogger logger, Guid candidateId, AiOutcome outcome, string message);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Verificación del artículo {ArticleId} fallida: {Outcome} ({Message}); las afirmaciones quedan pendientes")]
    private static partial void LogVerificationFailed(ILogger logger, Guid articleId, AiOutcome outcome, string message);
}
