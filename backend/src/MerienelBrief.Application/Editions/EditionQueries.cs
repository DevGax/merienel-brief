using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.Common;
using MerienelBrief.Application.Reading;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Reading;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Editions;

/// <summary>Lectura de la edición vigente: la misma para todos; solo las marcas de leído/guardado son del usuario.</summary>
public sealed class EditionQueries(IAppDbContext db, ReadingClock readingClock)
{
    /// <exception cref="NotFoundException">No hay ninguna edición publicada.</exception>
    public async Task<EditionDto> GetCurrentAsync(Guid userId, CancellationToken cancellationToken)
    {
        var edition = await CurrentEdition().SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("no-edition", "Todavía no hay una edición publicada.");
        var cards = await CardsAsync(userId, edition.Id, cancellationToken);
        return new EditionDto(edition.Id, edition.EditionDate, edition.Number, edition.Kind, edition.Title, edition.EditorNote, edition.PublishedAt!.Value, cards);
    }

    /// <summary>
    /// Cuerpo completo de un artículo de la edición vigente. Solo se sirve si queda tiempo hoy
    /// (docs/ARCHITECTURE.md §6.3, punto 9).
    /// </summary>
    /// <exception cref="NotFoundException">El artículo no está en la edición vigente.</exception>
    /// <exception cref="DomainException"><c>daily-limit-reached</c> si se han agotado los diez minutos.</exception>
    public async Task<ArticleDto> GetCurrentArticleAsync(Guid userId, string slug, CancellationToken cancellationToken)
    {
        var edition = await CurrentEdition().SingleOrDefaultAsync(cancellationToken);
        var article = edition is null
            ? null
            : await ArticleInEditionAsync(slug, edition.Articles.Select(e => e.ArticleId).ToList(), cancellationToken);
        if (edition is null || article is null)
        {
            throw new NotFoundException("article-not-in-edition", "El artículo no está en la edición de hoy.");
        }

        await EnsureTimeLeftAsync(userId, cancellationToken);
        return await BuildArticleAsync(userId, edition.Id, edition.EditionDate, edition.PublishedAt!.Value, article, metered: true, cancellationToken);
    }

    /// <exception cref="DomainException"><c>daily-limit-reached</c> si se han agotado los diez minutos.</exception>
    internal async Task EnsureTimeLeftAsync(Guid userId, CancellationToken cancellationToken)
    {
        var status = await readingClock.StatusAsync(userId, cancellationToken);
        if (status.State == ReadingState.Exhausted)
        {
            throw new DomainException("daily-limit-reached", "Has completado tus diez minutos de hoy.");
        }
    }

    /// <summary>Cuerpo de un artículo de una edición publicada (vigente o archivada), con lo propio del lector.</summary>
    internal async Task<ArticleDto> BuildArticleAsync(
        Guid userId, Guid editionId, DateOnly editionDate, DateTimeOffset editionPublishedAt, Article article, bool metered, CancellationToken cancellationToken)
    {
        var category = await db.Categories.AsNoTracking()
            .Where(c => c.Id == article.CategoryId)
            .Select(c => new CategoryRefDto(c.Id, c.Slug, c.Name, c.AccentToken))
            .SingleAsync(cancellationToken);
        var questionIds = article.Questions.Select(q => q.Id).ToList();
        var answers = await db.QuestionAnswers.AsNoTracking()
            .Where(a => a.UserId == userId && questionIds.Contains(a.QuestionId))
            .ToDictionaryAsync(a => a.QuestionId, cancellationToken);
        var saved = await db.SavedArticles.AnyAsync(s => s.UserId == userId && s.ArticleId == article.Id, cancellationToken);

        var cards = await CardsAsync(userId, editionId, cancellationToken);
        var position = cards.Single(c => c.Id == article.Id).Position;
        var next = cards.Where(c => c.Position > position && !c.Read).MinBy(c => c.Position)
            ?? cards.Where(c => c.Position < position && !c.Read).MinBy(c => c.Position);

        return new ArticleDto(
            article.Id,
            editionId,
            editionDate,
            metered,
            article.Slug,
            article.Kind,
            article.Headline,
            article.Subheadline,
            article.Summary,
            article.BodyMarkdown,
            article.Context,
            article.KeyFacts,
            article.ReadingTimeSeconds,
            article.PublishedAt ?? editionPublishedAt,
            category,
            article.Sections.OrderBy(s => s.Position).Select(s => new SectionDto(s.Position, s.Heading, s.BodyMarkdown)).ToList(),
            article.Sources.OrderBy(s => s.Position).Select(s => new SourceDto(s.Position, s.Role, s.Publisher, s.CitedTitle, s.CitedUrl, s.AccessedAt)).ToList(),
            article.Questions.OrderBy(q => q.Position).Select(q => new QuestionDto(
                q.Id,
                q.Position,
                q.Prompt,
                q.Options,
                answers.TryGetValue(q.Id, out var a) ? new AnswerResultDto(a.SelectedOption, a.IsCorrect, q.CorrectOption, q.Explanation) : null)).ToList(),
            saved,
            next);
    }

    /// <summary>Artículo con secciones, fuentes y preguntas, si está en la edición indicada.</summary>
    internal Task<Article?> ArticleInEditionAsync(string slug, IEnumerable<Guid> articleIds, CancellationToken cancellationToken) =>
        db.Articles.AsNoTracking()
            .Include(a => a.Sections)
            .Include(a => a.Sources)
            .Include(a => a.Questions)
            .AsSplitQuery()
            .SingleOrDefaultAsync(a => a.Slug == slug && articleIds.Contains(a.Id), cancellationToken);

    /// <summary>Identificador de la edición vigente si contiene el artículo.</summary>
    public Task<Guid?> CurrentEditionIdContainingAsync(Guid articleId, CancellationToken cancellationToken) =>
        CurrentEdition()
            .Where(e => e.Articles.Any(a => a.ArticleId == articleId))
            .Select(e => (Guid?)e.Id)
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>Edición archivada (publicada antes) que contiene el artículo, si la hay.</summary>
    public Task<Guid?> ArchivedEditionIdContainingAsync(Guid articleId, CancellationToken cancellationToken) =>
        db.DailyEditions.AsNoTracking()
            .Where(e => e.Status == EditionStatus.Archived && e.PublishedAt != null && e.Articles.Any(a => a.ArticleId == articleId))
            .Select(e => (Guid?)e.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private IQueryable<DailyEdition> CurrentEdition() =>
        db.DailyEditions.AsNoTracking().Include(e => e.Articles).Where(e => e.Status == EditionStatus.Published);

    internal async Task<List<ArticleCardDto>> CardsAsync(Guid userId, Guid editionId, CancellationToken cancellationToken)
    {
        var rows = await (
                from ea in db.DailyEditions.AsNoTracking().Where(e => e.Id == editionId).SelectMany(e => e.Articles)
                join a in db.Articles.AsNoTracking() on ea.ArticleId equals a.Id
                join c in db.Categories.AsNoTracking() on a.CategoryId equals c.Id
                orderby ea.Position
                select new
                {
                    a.Id,
                    a.Slug,
                    a.Kind,
                    ea.Slot,
                    ea.Position,
                    a.Headline,
                    a.Subheadline,
                    a.Summary,
                    a.ReadingTimeSeconds,
                    Category = new CategoryRefDto(c.Id, c.Slug, c.Name, c.AccentToken),
                    Read = db.ReadingHistory.Any(h => h.UserId == userId && h.ArticleId == a.Id && (h.TotalSeconds > 0 || h.Completed)),
                    Saved = db.SavedArticles.Any(s => s.UserId == userId && s.ArticleId == a.Id),
                })
            .ToListAsync(cancellationToken);

        return rows.Select(r => new ArticleCardDto(
            r.Id, r.Slug, r.Kind, r.Slot, r.Position, r.Headline, r.Subheadline, r.Summary, r.ReadingTimeSeconds, r.Category, r.Read, r.Saved)).ToList();
    }
}
