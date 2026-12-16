namespace MerienelBrief.Domain.Sources;

/// <summary>
/// Agrupa las entradas que cuentan la misma historia (misma huella o titular muy parecido) para no
/// tratarlas dos veces y para contrastar fuentes. Se cierra cuando lleva un tiempo sin novedades.
/// </summary>
public sealed class StoryCluster
{
    public const int TopicMaxLength = SourceItem.TitleMaxLength;

    /// <summary>Sin entradas nuevas en este tiempo, el grupo se cierra.</summary>
    public static readonly TimeSpan OpenWindow = TimeSpan.FromHours(72);

    private StoryCluster(Guid id) => Id = id;

    public Guid Id { get; private set; }

    public string TopicLabel { get; private set; } = string.Empty;

    public Guid? CategoryId { get; private set; }

    public DateTimeOffset FirstSeenAt { get; private set; }

    public DateTimeOffset LastSeenAt { get; private set; }

    public int ItemCount { get; private set; }

    public StoryClusterStatus Status { get; private set; }

    public TriageStatus TriageStatus { get; private set; }

    /// <summary>Interés para un público general (0–1) según el triaje.</summary>
    public double? Relevance { get; private set; }

    public bool Sensitive { get; private set; }

    public string TriageReason { get; private set; } = string.Empty;

    /// <summary>Versión del prompt de triaje: con otra versión, la historia se puede volver a evaluar.</summary>
    public string TriagePromptVersion { get; private set; } = string.Empty;

    public DateTimeOffset? TriagedAt { get; private set; }

    public static StoryCluster StartWith(Guid id, SourceItem item, Guid? categoryId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(item);
        var cluster = new StoryCluster(id)
        {
            TopicLabel = item.Title,
            CategoryId = categoryId,
            FirstSeenAt = now,
            LastSeenAt = now,
            Status = StoryClusterStatus.Open,
        };
        cluster.Add(item, now);
        return cluster;
    }

    public void Add(SourceItem item, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.AssignTo(this);
        ItemCount++;
        LastSeenAt = now;
    }

    public void Close() => Status = StoryClusterStatus.Closed;

    public void RecordTriage(TriageVerdict verdict, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(verdict);
        if (TriageStatus == TriageStatus.Used)
        {
            throw new Common.DomainException("cluster-used", "La historia ya generó un artículo.");
        }

        Relevance = Triage.Clamp(verdict.Relevance);
        Sensitive = verdict.Sensitive;
        CategoryId = verdict.CategoryId ?? CategoryId;
        TriageReason = Triage.Reason(verdict.Reason);
        TriagePromptVersion = verdict.PromptVersion;
        TriagedAt = now;
        TriageStatus = verdict.Suitable ? TriageStatus.Selected : TriageStatus.Discarded;
    }

    public void MarkUsed() => TriageStatus = TriageStatus.Used;

    /// <summary>No se pudo redactar (rechazo del modelo o salida no válida): no se vuelve a intentar solo.</summary>
    public void Discard(string reason)
    {
        TriageStatus = TriageStatus.Discarded;
        TriageReason = Triage.Reason(reason);
    }
}
