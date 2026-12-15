namespace MerienelBrief.Domain.Library;

/// <summary>Historial de lectura: una fila por usuario y artículo, con el tiempo activo acumulado.</summary>
public sealed class ReadingHistoryEntry
{
    private ReadingHistoryEntry(Guid userId, Guid articleId, DateTimeOffset firstReadAt)
    {
        UserId = userId;
        ArticleId = articleId;
        FirstReadAt = firstReadAt;
        LastReadAt = firstReadAt;
    }

    public Guid UserId { get; private set; }

    public Guid ArticleId { get; private set; }

    public DateTimeOffset FirstReadAt { get; private set; }

    public DateTimeOffset LastReadAt { get; private set; }

    public int TotalSeconds { get; private set; }

    /// <summary>El lector llegó al final del artículo.</summary>
    public bool Completed { get; private set; }

    public static ReadingHistoryEntry Start(Guid userId, Guid articleId, DateTimeOffset now) => new(userId, articleId, now);

    public void Touch(DateTimeOffset now) => LastReadAt = now;

    public void Record(DateTimeOffset now, int seconds, bool reachedEnd)
    {
        LastReadAt = now;
        TotalSeconds += Math.Max(0, seconds);
        Completed |= reachedEnd;
    }
}
