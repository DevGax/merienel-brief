using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.Common;
using MerienelBrief.Application.Editions;
using MerienelBrief.Application.Settings;
using MerienelBrief.Domain.Library;
using MerienelBrief.Domain.Reading;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Reading;

/// <summary>
/// Protocolo de lectura (docs/ARCHITECTURE.md §6.3): abrir sesión, latir, pausar y cierre del día.
/// Cada operación que toca el tiempo es una única transacción con la fila del día bloqueada.
/// </summary>
public sealed class ReadingService(IAppDbContext db, ReadingClock readingClock, EditionQueries editions, EditorialSettingsStore settings)
{
    public Task<ReadingStatusDto> GetStatusAsync(Guid userId, CancellationToken cancellationToken) =>
        readingClock.StatusAsync(userId, cancellationToken);

    /// <summary>
    /// Abre una sesión sobre un artículo de la edición vigente o, si la política del archivo comparte el
    /// presupuesto diario, de una edición archivada. Con lectura libre del archivo no hay nada que medir.
    /// </summary>
    /// <exception cref="NotFoundException">El artículo no está en la edición vigente ni es lectura medida del archivo.</exception>
    /// <exception cref="Domain.Common.DomainException"><c>daily-limit-reached</c> si ya no queda tiempo.</exception>
    public async Task<OpenedSessionDto> OpenAsync(Guid userId, Guid articleId, string? clientInstanceId, CancellationToken cancellationToken)
    {
        var kind = ReadingSessionKind.DailyEdition;
        var editionId = await editions.CurrentEditionIdContainingAsync(articleId, cancellationToken);
        if (editionId is null
            && (await settings.GetAsync(cancellationToken)).Values.Archive.ReadingPolicy == ArchiveReadingPolicy.SharedDailyBudget)
        {
            editionId = await editions.ArchivedEditionIdContainingAsync(articleId, cancellationToken);
            kind = ReadingSessionKind.Archive;
        }

        if (editionId is null)
        {
            throw new NotFoundException("article-not-in-edition", "El artículo no está en la edición de hoy ni se lee con tiempo en el archivo.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var now = readingClock.Now();
        var (date, resetsAt) = await readingClock.TodayAsync(userId, now, cancellationToken);
        var usage = await readingClock.LockAsync(userId, date, cancellationToken);

        var session = ReadingSession.Open(
            Guid.CreateVersion7(), userId, articleId, editionId.Value, kind, clientInstanceId, date, now);
        var sameClient = false;
        if (usage.ActiveSessionId is { } activeId && session.ClientInstanceId.Length > 0)
        {
            var activeClient = await db.ReadingSessions.Where(s => s.Id == activeId).Select(s => s.ClientInstanceId).SingleOrDefaultAsync(cancellationToken);
            sameClient = string.Equals(activeClient, session.ClientInstanceId, StringComparison.Ordinal);
        }

        usage.OpenSession(session.Id, now, sameClient);
        db.ReadingSessions.Add(session);

        var history = await db.ReadingHistory.SingleOrDefaultAsync(h => h.UserId == userId && h.ArticleId == articleId, cancellationToken);
        if (history is null)
        {
            db.ReadingHistory.Add(ReadingHistoryEntry.Start(userId, articleId, now));
        }
        else
        {
            history.Touch(now);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new OpenedSessionDto(
            session.Id,
            ReadingPolicy.HeartbeatIntervalSeconds,
            ReadingPolicy.InactivityThresholdSeconds,
            ReadingClock.ToStatus(usage, session.Id, now, resetsAt));
    }

    /// <summary>
    /// Latido. Idempotente por <paramref name="sequence"/>: una secuencia repetida o antigua devuelve el
    /// estado actual sin cobrar nada.
    /// </summary>
    public async Task<ReadingStatusDto> HeartbeatAsync(
        Guid userId, Guid sessionId, long sequence, bool takeOver, bool reachedEnd, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var session = await LockSessionAsync(userId, sessionId, cancellationToken);
        var now = readingClock.Now();
        var (date, resetsAt) = await readingClock.TodayAsync(userId, now, cancellationToken);
        var usage = await readingClock.LockAsync(userId, date, cancellationToken);

        if (!session.TryAcceptSequence(sequence))
        {
            return ReadingClock.ToStatus(usage, session.Id, now, resetsAt);
        }

        var (credited, _) = usage.Heartbeat(session.Id, now, takeOver);
        session.RecordHeartbeat(date, now, credited);
        await RecordHistoryAsync(userId, session.ArticleId, now, credited, reachedEnd, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ReadingClock.ToStatus(usage, session.Id, now, resetsAt);
    }

    /// <summary>Pausa (pestaña oculta, sin foco, inactividad o salida del artículo). Cobra hasta ahora y suelta el reloj.</summary>
    public async Task<ReadingStatusDto> PauseAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var session = await LockSessionAsync(userId, sessionId, cancellationToken);
        var now = readingClock.Now();
        var (date, resetsAt) = await readingClock.TodayAsync(userId, now, cancellationToken);
        var usage = await readingClock.LockAsync(userId, date, cancellationToken);

        var credited = usage.Pause(session.Id, now);
        if (credited > 0)
        {
            session.RecordHeartbeat(date, now, credited);
            await RecordHistoryAsync(userId, session.ArticleId, now, credited, reachedEnd: false, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ReadingClock.ToStatus(usage, null, now, resetsAt);
    }

    /// <summary>Pantalla de cierre: lo leído hoy, sus datos clave y las respuestas dadas. No genera nada en el momento.</summary>
    public async Task<ClosingSummaryDto> GetClosingSummaryAsync(Guid userId, CancellationToken cancellationToken)
    {
        var status = await readingClock.StatusAsync(userId, cancellationToken);

        var readToday = await db.ReadingSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.UsageDate == status.UsageDate && s.CreditedSeconds > 0)
            .GroupBy(s => s.ArticleId)
            .Select(g => new { ArticleId = g.Key, Seconds = g.Sum(s => s.CreditedSeconds), FirstAt = g.Min(s => s.StartedAt) })
            .ToListAsync(cancellationToken);
        var articleIds = readToday.Select(r => r.ArticleId).ToList();

        var articles = await (
                from a in db.Articles.AsNoTracking()
                join c in db.Categories.AsNoTracking() on a.CategoryId equals c.Id
                join h in db.ReadingHistory.AsNoTracking().Where(h => h.UserId == userId) on a.Id equals h.ArticleId into hs
                from h in hs.DefaultIfEmpty()
                where articleIds.Contains(a.Id)
                select new { a.Id, a.Slug, a.Headline, a.KeyFacts, Category = c.Name, c.AccentToken, Completed = h != null && h.Completed })
            .ToListAsync(cancellationToken);

        var ordered = readToday
            .OrderBy(r => r.FirstAt)
            .Select(r => (Read: r, Article: articles.Single(a => a.Id == r.ArticleId)))
            .ToList();

        var learned = ordered
            .SelectMany(x => x.Article.KeyFacts.Take(2).Select(f => new LearnedFactDto(f, x.Article.Headline)))
            .Take(5)
            .ToList();

        var answers = await (
                from ans in db.QuestionAnswers.AsNoTracking()
                join q in db.ArticleQuestions.AsNoTracking() on ans.QuestionId equals q.Id
                where ans.UserId == userId && articleIds.Contains(q.ArticleId)
                orderby ans.AnsweredAt
                select new { q.Prompt, q.Options, q.CorrectOption, q.Explanation, ans.SelectedOption, ans.IsCorrect })
            .ToListAsync(cancellationToken);

        return new ClosingSummaryDto(
            status,
            ordered.Select(x => new ClosingArticleDto(
                x.Article.Id, x.Article.Slug, x.Article.Headline, x.Article.Category, x.Article.AccentToken, x.Read.Seconds, x.Article.Completed)).ToList(),
            learned,
            answers.Select(a => new ClosingAnswerDto(a.Prompt, a.Options[a.SelectedOption], a.Options[a.CorrectOption], a.IsCorrect, a.Explanation)).ToList());
    }

    private async Task<ReadingSession> LockSessionAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        var rows = await db.ReadingSessions
            .FromSql($"SELECT * FROM app.reading_sessions WHERE id = {sessionId} AND user_id = {userId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return rows.SingleOrDefault() ?? throw new NotFoundException("reading-session-not-found", "La sesión de lectura no existe.");
    }

    private async Task RecordHistoryAsync(Guid userId, Guid articleId, DateTimeOffset now, int credited, bool reachedEnd, CancellationToken cancellationToken)
    {
        if (credited == 0 && !reachedEnd)
        {
            return;
        }

        var history = await db.ReadingHistory.SingleOrDefaultAsync(h => h.UserId == userId && h.ArticleId == articleId, cancellationToken);
        if (history is null)
        {
            history = ReadingHistoryEntry.Start(userId, articleId, now);
            db.ReadingHistory.Add(history);
        }

        history.Record(now, credited, reachedEnd);
    }
}
