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
}
