using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.Common;
using MerienelBrief.Application.Editions;
using MerienelBrief.Application.Settings;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Library;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Library;

/// <summary>Entrada del historial o de guardados: titular y resumen, siempre consultables (sin cuerpo).</summary>
/// <param name="EditionDate">Edición publicada que lo contiene (la vigente o una del archivo); sirve para enlazarlo.</param>
public sealed record LibraryItemDto(
    Guid ArticleId,
    string Slug,
    string Headline,
    string Summary,
    CategoryRefDto Category,
    int ReadingTimeSeconds,
    DateTimeOffset At,
    int? ReadSeconds,
    bool? Completed,
    bool InCurrentEdition,
    DateOnly? EditionDate);

public sealed record ReadingDataExportDto(
    IReadOnlyList<LibraryItemDto> History,
    IReadOnlyList<LibraryItemDto> Saved,
    IReadOnlyList<DailyUsageExportDto> DailyUsage,
    IReadOnlyList<AnswerExportDto> Answers);

public sealed record DailyUsageExportDto(DateOnly UsageDate, int ConsumedSeconds, DateTimeOffset? ExhaustedAt);

public sealed record AnswerExportDto(Guid QuestionId, string Prompt, int SelectedOption, bool IsCorrect, DateTimeOffset AnsweredAt);

public sealed class LibraryService(IAppDbContext db, TimeProvider clock, EditorialSettingsStore settings)
{
    public const int MaxItems = 200;

    public async Task<IReadOnlyList<LibraryItemDto>> HistoryAsync(Guid userId, CancellationToken cancellationToken)
    {
        var rows = await (
                from h in db.ReadingHistory.AsNoTracking().Where(h => h.UserId == userId)
                join a in db.Articles.AsNoTracking() on h.ArticleId equals a.Id
                join c in db.Categories.AsNoTracking() on a.CategoryId equals c.Id
                orderby h.LastReadAt descending
                select new { a.Id, a.Slug, a.Headline, a.Summary, a.ReadingTimeSeconds, c, h.LastReadAt, h.TotalSeconds, h.Completed })
            .Take(MaxItems)
            .ToListAsync(cancellationToken);
        var editions = await PublishedEditionsAsync(rows.Select(r => r.Id), cancellationToken);

        return rows.Select(r => new LibraryItemDto(
            r.Id, r.Slug, r.Headline, r.Summary, new CategoryRefDto(r.c.Id, r.c.Slug, r.c.Name, r.c.AccentToken), r.ReadingTimeSeconds,
            r.LastReadAt, r.TotalSeconds, r.Completed, IsCurrent(editions, r.Id), DateOf(editions, r.Id))).ToList();
    }

    public async Task<IReadOnlyList<LibraryItemDto>> SavedAsync(Guid userId, CancellationToken cancellationToken)
    {
        var rows = await (
                from s in db.SavedArticles.AsNoTracking().Where(s => s.UserId == userId)
                join a in db.Articles.AsNoTracking() on s.ArticleId equals a.Id
                join c in db.Categories.AsNoTracking() on a.CategoryId equals c.Id
                orderby s.SavedAt descending
                select new { a.Id, a.Slug, a.Headline, a.Summary, a.ReadingTimeSeconds, c, s.SavedAt })
            .Take(MaxItems)
            .ToListAsync(cancellationToken);
        var editions = await PublishedEditionsAsync(rows.Select(r => r.Id), cancellationToken);

        return rows.Select(r => new LibraryItemDto(
            r.Id, r.Slug, r.Headline, r.Summary, new CategoryRefDto(r.c.Id, r.c.Slug, r.c.Name, r.c.AccentToken), r.ReadingTimeSeconds,
            r.SavedAt, null, null, IsCurrent(editions, r.Id), DateOf(editions, r.Id))).ToList();
    }

    /// <summary>Guarda un artículo publicado. Idempotente.</summary>
    /// <exception cref="NotFoundException">El artículo no existe o no se ha publicado.</exception>
    public async Task SaveAsync(Guid userId, Guid articleId, CancellationToken cancellationToken)
    {
        await EnsureReadableArticleAsync(articleId, cancellationToken);
        var now = clock.GetUtcNow();
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO app.saved_articles (user_id, article_id, saved_at) VALUES ({userId}, {articleId}, {now}) ON CONFLICT (user_id, article_id) DO NOTHING",
            cancellationToken);
    }

    /// <summary>Quita un artículo de guardados. Idempotente.</summary>
    public Task RemoveSavedAsync(Guid userId, Guid articleId, CancellationToken cancellationToken) =>
        db.SavedArticles.Where(s => s.UserId == userId && s.ArticleId == articleId).ExecuteDeleteAsync(cancellationToken);

    /// <summary>
    /// Responde una pregunta de un artículo que el lector ha abierto (o del archivo, si se lee libremente y
    /// por tanto no deja sesión). Solo cuenta la primera respuesta: repetir devuelve el resultado ya registrado.
    /// </summary>
    /// <exception cref="NotFoundException">La pregunta no existe, no es de ese artículo o el lector no lo ha abierto.</exception>
    public async Task<AnswerResultDto> AnswerAsync(Guid userId, Guid articleId, Guid questionId, int selectedOption, CancellationToken cancellationToken)
    {
        var question = await db.ArticleQuestions.AsNoTracking()
            .SingleOrDefaultAsync(q => q.Id == questionId && q.ArticleId == articleId, cancellationToken);
        var opened = await db.ReadingHistory.AnyAsync(h => h.UserId == userId && h.ArticleId == articleId, cancellationToken)
            || ((await settings.GetAsync(cancellationToken)).Values.Archive.ReadingPolicy == Domain.Reading.ArchiveReadingPolicy.Unlimited
                && await db.DailyEditions.AnyAsync(
                    e => e.Status == EditionStatus.Archived && e.PublishedAt != null && e.Articles.Any(a => a.ArticleId == articleId), cancellationToken));
        if (question is null || !opened)
        {
            throw new NotFoundException("question-not-found", "La pregunta no existe o no has abierto el artículo.");
        }

        var answer = QuestionAnswer.Answer(Guid.CreateVersion7(), userId, question, selectedOption, clock.GetUtcNow());
        await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO app.user_question_answers (id, user_id, question_id, selected_option, is_correct, answered_at)
             VALUES ({answer.Id}, {userId}, {questionId}, {answer.SelectedOption}, {answer.IsCorrect}, {answer.AnsweredAt})
             ON CONFLICT (user_id, question_id) DO NOTHING
             """,
            cancellationToken);

        var stored = await db.QuestionAnswers.AsNoTracking().SingleAsync(a => a.UserId == userId && a.QuestionId == questionId, cancellationToken);
        return new AnswerResultDto(stored.SelectedOption, stored.IsCorrect, question.CorrectOption, question.Explanation);
    }

    /// <summary>Datos de lectura para la exportación RGPD.</summary>
    public async Task<ReadingDataExportDto> ExportAsync(Guid userId, CancellationToken cancellationToken)
    {
        var usage = await db.DailyUsage.AsNoTracking()
            .Where(u => u.UserId == userId)
            .OrderBy(u => u.UsageDate)
            .Select(u => new DailyUsageExportDto(u.UsageDate, u.ConsumedSeconds, u.ExhaustedAt))
            .ToListAsync(cancellationToken);
        var answers = await (
                from a in db.QuestionAnswers.AsNoTracking().Where(a => a.UserId == userId)
                join q in db.ArticleQuestions.AsNoTracking() on a.QuestionId equals q.Id
                orderby a.AnsweredAt
                select new AnswerExportDto(q.Id, q.Prompt, a.SelectedOption, a.IsCorrect, a.AnsweredAt))
            .ToListAsync(cancellationToken);
        return new ReadingDataExportDto(await HistoryAsync(userId, cancellationToken), await SavedAsync(userId, cancellationToken), usage, answers);
    }

    private async Task EnsureReadableArticleAsync(Guid articleId, CancellationToken cancellationToken)
    {
        var exists = await db.Articles.AnyAsync(
            a => a.Id == articleId && a.DeletedAt == null && !a.IsSample && (a.Status == ArticleStatus.Published || a.Status == ArticleStatus.Archived),
            cancellationToken);
        if (!exists)
        {
            throw new NotFoundException("article-not-found", "El artículo no existe.");
        }
    }

    private static bool IsCurrent(Dictionary<Guid, (DateOnly Date, bool Current)> editions, Guid articleId) =>
        editions.TryGetValue(articleId, out var e) && e.Current;

    private static DateOnly? DateOf(Dictionary<Guid, (DateOnly Date, bool Current)> editions, Guid articleId) =>
        editions.TryGetValue(articleId, out var e) ? e.Date : null;

    /// <summary>Edición publicada (vigente o archivada) de cada artículo; un artículo está como mucho en una.</summary>
    private async Task<Dictionary<Guid, (DateOnly Date, bool Current)>> PublishedEditionsAsync(IEnumerable<Guid> articleIds, CancellationToken cancellationToken)
    {
        var ids = articleIds.ToList();
        var rows = await db.DailyEditions.AsNoTracking()
            .Where(e => e.PublishedAt != null && (e.Status == EditionStatus.Published || e.Status == EditionStatus.Archived))
            .SelectMany(e => e.Articles.Where(a => ids.Contains(a.ArticleId)).Select(a => new { a.ArticleId, e.EditionDate, Current = e.Status == EditionStatus.Published }))
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(r => r.ArticleId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Current).ThenByDescending(r => r.EditionDate).Select(r => (r.EditionDate, r.Current)).First());
    }
}
