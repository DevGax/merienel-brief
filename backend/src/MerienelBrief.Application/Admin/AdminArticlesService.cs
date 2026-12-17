using System.Text.Json;
using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.Common;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Audit;
using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Quality;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Admin;

public sealed record AdminArticleListItem(
    Guid Id,
    string Slug,
    string Headline,
    ArticleKind Kind,
    ArticleStatus Status,
    string Category,
    decimal? QualityScore,
    bool IsSensitive,
    int ReadingTimeSeconds,
    int KeyClaims,
    int UnbackedKeyClaims,
    string Origin,
    DateTimeOffset UpdatedAt);

public sealed record AdminArticlePage(IReadOnlyList<AdminArticleListItem> Items, string? NextCursor);

public sealed record AdminSourceDto(Guid Id, int Position, SourceRole Role, string Publisher, string CitedTitle, string CitedUrl, Guid? SourceItemId, string? Excerpt, bool AllowsExcerpt);

public sealed record AdminEvidenceDto(Guid SourceItemId, string? Quote, string Locator);

public sealed record AdminClaimDto(Guid Id, int Position, string Text, ClaimImportance Importance, ClaimSupport Support, bool IsBacked, IReadOnlyList<AdminEvidenceDto> Evidence);

public sealed record AdminEvaluationDto(Evaluator Evaluator, decimal OverallScore, QualityDecision Decision, IReadOnlyList<string> Reasons, JsonElement Scores, string PromptVersion, DateTimeOffset CreatedAt);

public sealed record AdminReviewDto(ReviewAction Action, ArticleStatus FromStatus, ArticleStatus ToStatus, Guid? ReviewerId, string Notes, DateTimeOffset CreatedAt);

public sealed record AdminQuestionDto(string Prompt, IReadOnlyList<string> Options, int CorrectOption, string Explanation);

public sealed record AdminArticleDetail(
    Guid Id,
    string Slug,
    ArticleKind Kind,
    ArticleStatus Status,
    Guid CategoryId,
    string Category,
    string Headline,
    string Subheadline,
    string Summary,
    string BodyMarkdown,
    string Context,
    IReadOnlyList<string> KeyFacts,
    int ReadingTimeSeconds,
    decimal? QualityScore,
    bool IsSensitive,
    string PromptVersion,
    string Origin,
    IReadOnlyList<AdminSourceDto> Sources,
    IReadOnlyList<AdminClaimDto> Claims,
    IReadOnlyList<AdminQuestionDto> Questions,
    IReadOnlyList<AdminEvaluationDto> Evaluations,
    IReadOnlyList<AdminReviewDto> Reviews,
    IReadOnlyList<string> Blockers,
    IReadOnlyList<ReviewDecision> AllowedDecisions,
    bool CanEdit);

/// <summary>Decisiones de un editor sobre un artículo; cada una se traduce a una transición de <see cref="ArticleWorkflow"/>.</summary>
public enum ReviewDecision
{
    Approve,
    Reject,
    ReturnToReview,
    Archive,
}

public sealed record EditArticleCommand(string Headline, string Subheadline, string Summary, string BodyMarkdown, string? Context, IReadOnlyList<string> KeyFacts, string? Notes);

public sealed record VerifyClaimCommand(ClaimSupport Support, Guid? SourceItemId, string? Quote, string Notes);

/// <summary>
/// Mesa de revisión (UX_UI §4.8): cola por estado, detalle con fuentes, afirmaciones, evidencia y
/// evaluaciones, y las decisiones del editor. Todo cambio pasa por <see cref="ArticleWorkflow"/> (que aplica
/// las puertas de publicación también a las personas) y queda en <c>editorial_reviews</c> y <c>audit_logs</c>.
/// </summary>
public sealed class AdminArticlesService(IAppDbContext db, Auditor auditor, TimeProvider clock)
{
    public const int MaxPageSize = 100;

    public async Task<AdminArticlePage> ListAsync(ArticleStatus? status, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var size = Math.Clamp(limit, 1, MaxPageSize);
        var query = db.Articles.AsNoTracking().Where(a => !a.IsSample && a.DeletedAt == null);
        if (status is { } s)
        {
            query = query.Where(a => a.Status == s);
        }

        if (Guid.TryParse(cursor, out var after))
        {
            var updatedAt = await db.Articles.Where(a => a.Id == after).Select(a => (DateTimeOffset?)a.UpdatedAt).SingleOrDefaultAsync(cancellationToken)
                ?? throw new DomainException("invalid-cursor", "El cursor no es válido.");
            query = query.Where(a => a.UpdatedAt < updatedAt || (a.UpdatedAt == updatedAt && a.Id.CompareTo(after) < 0));
        }

        var rows = await query
            .OrderByDescending(a => a.UpdatedAt).ThenByDescending(a => a.Id)
            .Take(size + 1)
            .Select(a => new
            {
                a.Id, a.Slug, a.Headline, a.Kind, a.Status, a.CategoryId, a.QualityScore, a.IsSensitive, a.ReadingTimeSeconds, a.ClusterId, a.TopicId, a.UpdatedAt,
                KeyClaims = a.Claims.Count(c => c.Importance == ClaimImportance.Key),
                Unbacked = a.Claims.Count(c => c.Importance == ClaimImportance.Key
                    && !((c.Support == ClaimSupport.Supported || c.Support == ClaimSupport.Partial) && c.Evidence.Any())),
            })
            .ToListAsync(cancellationToken);
        var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var items = rows.Take(size).Select(r => new AdminArticleListItem(
            r.Id, r.Slug, r.Headline, r.Kind, r.Status, categories.GetValueOrDefault(r.CategoryId, "—"), r.QualityScore, r.IsSensitive,
            r.ReadingTimeSeconds, r.KeyClaims, r.Unbacked, Origin(r.ClusterId, r.TopicId), r.UpdatedAt)).ToList();
        return new AdminArticlePage(items, rows.Count > size ? items[^1].Id.ToString() : null);
    }

    public async Task<AdminArticleDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var article = await LoadAsync(id, tracking: false, cancellationToken);
        var category = await db.Categories.AsNoTracking().Where(c => c.Id == article.CategoryId).Select(c => c.Name).SingleOrDefaultAsync(cancellationToken) ?? "—";
        var itemIds = article.Sources.Where(s => s.SourceItemId != null).Select(s => s.SourceItemId!.Value).ToList();
        var items = await db.SourceItems.AsNoTracking()
            .Where(i => itemIds.Contains(i.Id))
            .Join(db.ContentSources, i => i.SourceId, s => s.Id, (i, s) => new { i.Id, i.Excerpt, s.UsageMode })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var evaluations = await db.QualityEvaluations.AsNoTracking().Where(e => e.ArticleId == id).OrderByDescending(e => e.CreatedAt).ToListAsync(cancellationToken);
        var reviews = await db.EditorialReviews.AsNoTracking().Where(r => r.ArticleId == id).OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).ToListAsync(cancellationToken);

        return new AdminArticleDetail(
            article.Id, article.Slug, article.Kind, article.Status, article.CategoryId, category,
            article.Headline, article.Subheadline, article.Summary, article.BodyMarkdown, article.Context, article.KeyFacts,
            article.ReadingTimeSeconds, article.QualityScore, article.IsSensitive, article.PromptVersion, Origin(article.ClusterId, article.TopicId),
            article.Sources.OrderBy(s => s.Position).Select(s =>
            {
                var item = s.SourceItemId is { } itemId ? items.GetValueOrDefault(itemId) : null;
                var allows = item is not null && item.UsageMode != Domain.Sources.UsageMode.MetadataOnly;
                return new AdminSourceDto(s.Id, s.Position, s.Role, s.Publisher, s.CitedTitle, s.CitedUrl, s.SourceItemId, allows ? item!.Excerpt : null, allows);
            }).ToList(),
            article.Claims.OrderBy(c => c.Position).Select(c => new AdminClaimDto(
                c.Id, c.Position, c.ClaimText, c.Importance, c.Support, c.IsBacked,
                c.Evidence.Select(e => new AdminEvidenceDto(e.SourceItemId, e.QuoteSnippet, e.Locator)).ToList())).ToList(),
            article.Questions.OrderBy(q => q.Position).Select(q => new AdminQuestionDto(q.Prompt, q.Options, q.CorrectOption, q.Explanation)).ToList(),
            evaluations.Select(e => new AdminEvaluationDto(e.Evaluator, e.OverallScore, e.Decision, e.Reasons, JsonDocument.Parse(e.Scores).RootElement.Clone(), e.PromptVersion, e.CreatedAt)).ToList(),
            reviews.Select(r => new AdminReviewDto(r.Action, r.FromStatus, r.ToStatus, r.ReviewerId, r.Notes, r.CreatedAt)).ToList(),
            Blockers(article),
            AllowedDecisions(article.Status),
            article.Status is ArticleStatus.PendingReview or ArticleStatus.Approved);
    }

    public async Task<AdminArticleDetail> DecideAsync(Guid id, ReviewDecision decision, string? notes, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var reviewer = actor.UserId ?? throw new InvalidOperationException("Revisión sin usuario.");
        var article = await LoadAsync(id, tracking: true, cancellationToken);
        if (decision is ReviewDecision.Reject or ReviewDecision.Archive && string.IsNullOrWhiteSpace(notes))
        {
            throw new DomainException("notes-required", "Explica el motivo: rechazar o archivar exige una nota.");
        }

        if (!AllowedDecisions(article.Status).Contains(decision))
        {
            throw new DomainException("invalid-transition", $"Un artículo en estado {article.Status} no admite «{decision}».");
        }

        if (decision is ReviewDecision.ReturnToReview or ReviewDecision.Archive && await IsInUnpublishedEditionAsync(id, cancellationToken))
        {
            throw new DomainException("article-in-edition", "El artículo está en una edición preparada: sácalo antes de la edición o vuelve a prepararla.");
        }

        var (to, action) = decision switch
        {
            ReviewDecision.Approve => (ArticleStatus.Approved, ReviewAction.Approve),
            ReviewDecision.Reject => (ArticleStatus.Rejected, ReviewAction.Reject),
            ReviewDecision.ReturnToReview => (ArticleStatus.PendingReview, ReviewAction.SubmitForReview),
            _ => (ArticleStatus.Archived, ReviewAction.Archive),
        };
        var from = article.Status;
        db.EditorialReviews.Add(ArticleWorkflow.Transition(article, to, action, reviewer, notes, clock.GetUtcNow(), Guid.CreateVersion7()));
        auditor.Record(actor, "article." + decision.ToString().ToLowerInvariant(), "article", id.ToString(), new { status = from }, new { status = to, notes });
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<AdminArticleDetail> EditAsync(Guid id, EditArticleCommand command, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(actor);
        var article = await LoadAsync(id, tracking: true, cancellationToken);
        var before = new { article.Headline, article.Subheadline, article.Summary, article.BodyMarkdown, article.Context, article.KeyFacts };
        var review = ArticleWorkflow.RecordEdit(article, actor.UserId ?? throw new InvalidOperationException("Edición sin usuario."), command.Notes, clock.GetUtcNow(), Guid.CreateVersion7());
        article.Edit(command.Headline, command.Subheadline, command.Summary, command.BodyMarkdown, command.Context, command.KeyFacts);
        db.EditorialReviews.Add(review);
        auditor.Record(actor, "article.edit", "article", id.ToString(), before,
            new { article.Headline, article.Subheadline, article.Summary, article.BodyMarkdown, article.Context, article.KeyFacts, command.Notes });
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    /// <summary>
    /// Verificación humana de una afirmación: el editor comprueba el pasaje en una de las fuentes del artículo.
    /// La cita, si se da, tiene que estar literalmente en el extracto guardado y la licencia debe permitirla.
    /// </summary>
    public async Task<AdminArticleDetail> VerifyClaimAsync(Guid id, Guid claimId, VerifyClaimCommand command, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(actor);
        var article = await LoadAsync(id, tracking: true, cancellationToken);
        if (article.Status != ArticleStatus.PendingReview)
        {
            throw new DomainException("article_locked", "Las afirmaciones se verifican mientras el artículo está en revisión.");
        }

        var claim = article.Claims.SingleOrDefault(c => c.Id == claimId) ?? throw new NotFoundException("claim-not-found", "No existe esa afirmación en el artículo.");
        var evidence = new List<(Guid, string?, string)>();
        if (command.SourceItemId is { } itemId)
        {
            if (article.Sources.All(s => s.SourceItemId != itemId))
            {
                throw new DomainException("source-not-in-article", "La evidencia tiene que ser una de las fuentes del artículo.");
            }

            var item = await db.SourceItems.AsNoTracking()
                .Where(i => i.Id == itemId)
                .Join(db.ContentSources, i => i.SourceId, s => s.Id, (i, s) => new { i.Excerpt, s.UsageMode })
                .SingleAsync(cancellationToken);
            var quote = string.IsNullOrWhiteSpace(command.Quote) ? null : command.Quote.Trim();
            if (quote is not null)
            {
                if (item.UsageMode == Domain.Sources.UsageMode.MetadataOnly)
                {
                    throw new DomainException("quote-not-allowed", "La licencia de esa fuente no permite guardar citas.");
                }

                if (item.Excerpt is null || !Normalize(item.Excerpt).Contains(Normalize(quote), StringComparison.Ordinal))
                {
                    throw new DomainException("quote-not-found", "La cita no aparece literalmente en el extracto de la fuente.");
                }
            }

            evidence.Add((itemId, quote, "verificada por editor"));
        }

        var before = new { claim.Support, evidence = claim.Evidence.Count };
        claim.RecordVerification(command.Support, evidence);
        db.EditorialReviews.Add(ArticleWorkflow.RecordEdit(
            article, actor.UserId ?? throw new InvalidOperationException("Verificación sin usuario."), $"Afirmación {claim.Position}: {claim.Support}. {command.Notes}", clock.GetUtcNow(), Guid.CreateVersion7()));
        auditor.Record(actor, "article.claim-verified", "article", id.ToString(), before, new { claimId, claim.Support, command.SourceItemId, command.Notes });
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    private static IReadOnlyList<ReviewDecision> AllowedDecisions(ArticleStatus status) => status switch
    {
        ArticleStatus.PendingReview => [ReviewDecision.Approve, ReviewDecision.Reject],
        ArticleStatus.Approved => [ReviewDecision.ReturnToReview, ReviewDecision.Archive],
        ArticleStatus.Rejected => [ReviewDecision.Archive],
        _ => [],
    };

    /// <summary>Lo que impediría aprobarlo ahora (las mismas puertas que aplica <see cref="ArticleWorkflow"/>).</summary>
    private static List<string> Blockers(Article article)
    {
        var blockers = new List<string>();
        if (article.Sources.Count == 0)
        {
            blockers.Add("Sin fuentes trazables.");
        }

        if (article.Kind == ArticleKind.News && article.Sources.All(s => s.Role != SourceRole.Primary))
        {
            blockers.Add("Pieza de actualidad sin fuente primaria.");
        }

        var unbacked = article.Claims.Where(c => c.Importance == ClaimImportance.Key && !c.IsBacked).Select(c => c.Position).ToList();
        if (unbacked.Count > 0)
        {
            blockers.Add($"Afirmaciones clave sin respaldo: {string.Join(", ", unbacked.Select(p => "C" + p))}.");
        }

        if (article.KeyFacts.Count == 0)
        {
            blockers.Add("Sin datos clave.");
        }

        return blockers;
    }

    private Task<bool> IsInUnpublishedEditionAsync(Guid articleId, CancellationToken cancellationToken) =>
        db.DailyEditions.AnyAsync(e => (e.Status == EditionStatus.Draft || e.Status == EditionStatus.Ready) && e.Articles.Any(a => a.ArticleId == articleId), cancellationToken);

    private async Task<Article> LoadAsync(Guid id, bool tracking, CancellationToken cancellationToken)
    {
        var query = db.Articles.Include(a => a.Sources).Include(a => a.Claims).ThenInclude(c => c.Evidence).Include(a => a.Questions).AsSplitQuery();
        var article = await (tracking ? query : query.AsNoTracking()).SingleOrDefaultAsync(a => a.Id == id && !a.IsSample && a.DeletedAt == null, cancellationToken);
        return article ?? throw new NotFoundException("article-not-found", "No existe ese artículo.");
    }

    private static string Origin(Guid? clusterId, Guid? topicId) => clusterId is not null ? "story" : topicId is not null ? "topic" : "manual";

    private static string Normalize(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
