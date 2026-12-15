using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Reading;

public enum ReadingSessionKind
{
    DailyEdition,
    Archive,
}

/// <summary>
/// Una sesión por pestaña o dispositivo y artículo abierto. Solo identifica quién late: el tiempo
/// se cobra contra <see cref="DailyUsage"/>, nunca contra la sesión.
/// </summary>
public sealed class ReadingSession
{
    public const int ClientInstanceIdMaxLength = 64;

    private ReadingSession(
        Guid id, Guid userId, Guid articleId, Guid editionId, ReadingSessionKind kind, string clientInstanceId, DateOnly usageDate, DateTimeOffset startedAt)
    {
        Id = id;
        UserId = userId;
        ArticleId = articleId;
        EditionId = editionId;
        Kind = kind;
        ClientInstanceId = clientInstanceId;
        UsageDate = usageDate;
        StartedAt = startedAt;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public Guid ArticleId { get; private set; }

    public Guid EditionId { get; private set; }

    public ReadingSessionKind Kind { get; private set; }

    /// <summary>Identificador aleatorio de la pestaña; solo diagnóstico, nunca autoriza nada.</summary>
    public string ClientInstanceId { get; private set; }

    /// <summary>Día de lectura del último latido (la sesión pasa al día siguiente si se lee tras la medianoche).</summary>
    public DateOnly UsageDate { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? LastHeartbeatAt { get; private set; }

    public long LastSequence { get; private set; }

    public int CreditedSeconds { get; private set; }

    public static ReadingSession Open(
        Guid id, Guid userId, Guid articleId, Guid editionId, ReadingSessionKind kind, string? clientInstanceId, DateOnly usageDate, DateTimeOffset now)
    {
        if (id == Guid.Empty || userId == Guid.Empty || articleId == Guid.Empty || editionId == Guid.Empty)
        {
            throw new DomainException("invalid_id", "La sesión de lectura necesita usuario, artículo y edición.");
        }

        var instance = (clientInstanceId ?? string.Empty).Trim();
        if (instance.Length > ClientInstanceIdMaxLength)
        {
            instance = instance[..ClientInstanceIdMaxLength];
        }

        return new ReadingSession(id, userId, articleId, editionId, kind, instance, usageDate, now);
    }

    /// <summary>
    /// Registra un latido. Devuelve <c>false</c> si la secuencia ya se vio (reintento de red o repetición):
    /// en ese caso no debe cobrarse nada.
    /// </summary>
    public bool TryAcceptSequence(long sequence)
    {
        if (sequence <= LastSequence)
        {
            return false;
        }

        LastSequence = sequence;
        return true;
    }

    public void RecordHeartbeat(DateOnly usageDate, DateTimeOffset now, int credited)
    {
        UsageDate = usageDate;
        LastHeartbeatAt = now;
        CreditedSeconds += credited;
    }
}
