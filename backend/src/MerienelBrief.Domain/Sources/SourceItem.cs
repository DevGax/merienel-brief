using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Sources;

/// <summary>
/// Una entrada leída de una fuente. Solo guarda lo que la licencia permite: con
/// <see cref="UsageMode.MetadataOnly"/> no hay extracto. Nunca guarda el cuerpo de la página enlazada.
/// </summary>
public sealed class SourceItem
{
    public const int ExternalIdMaxLength = 512;
    public const int TitleMaxLength = 500;
    public const int ExcerptMaxLength = 4000;
    public const int AuthorMaxLength = 200;

    private SourceItem(Guid id) => Id = id;

    public Guid Id { get; private set; }

    public Guid SourceId { get; private set; }

    public string ExternalId { get; private set; } = string.Empty;

    public string CanonicalUrl { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    public string? Excerpt { get; private set; }

    public string? Author { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public DateTimeOffset FetchedAt { get; private set; }

    public string Language { get; private set; } = "es";

    public string ContentHash { get; private set; } = string.Empty;

    /// <summary>Metadatos estructurados permitidos (p. ej. año e identificadores de Wikidata de una efeméride), en JSON.</summary>
    public string? Metadata { get; private set; }

    public SourceItemStatus Status { get; private set; }

    public string DiscardReason { get; private set; } = string.Empty;

    public Guid? ClusterId { get; private set; }

    public static SourceItem Create(
        Guid id,
        ContentSource source,
        string externalId,
        string url,
        string title,
        string? excerpt,
        string? author,
        DateTimeOffset? publishedAt,
        string? metadata,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(source);
        var canonical = SourceText.CanonicalUrl(url) ?? throw new DomainException("invalid-item-url", "La entrada no tiene una URL válida.");
        var cleanTitle = SourceText.PlainText(title, TitleMaxLength);
        if (cleanTitle.Length == 0)
        {
            throw new DomainException("invalid-item-title", "La entrada no tiene titular.");
        }

        var cleanExcerpt = source.AllowsExcerpt ? SourceText.PlainText(excerpt, ExcerptMaxLength) : string.Empty;
        var cleanAuthor = SourceText.PlainText(author, AuthorMaxLength);
        var key = string.IsNullOrWhiteSpace(externalId) ? canonical : externalId.Trim();

        return new SourceItem(id)
        {
            SourceId = source.Id,
            ExternalId = key.Length > ExternalIdMaxLength ? key[..ExternalIdMaxLength] : key,
            CanonicalUrl = canonical,
            Title = cleanTitle,
            Excerpt = cleanExcerpt.Length == 0 ? null : cleanExcerpt,
            Author = cleanAuthor.Length == 0 ? null : cleanAuthor,
            PublishedAt = publishedAt,
            FetchedAt = now,
            Language = source.Language,
            ContentHash = SourceText.ContentHash(cleanTitle),
            Metadata = metadata,
            Status = SourceItemStatus.New,
        };
    }

    public void AssignTo(StoryCluster cluster)
    {
        ArgumentNullException.ThrowIfNull(cluster);
        ClusterId = cluster.Id;
        Status = SourceItemStatus.Clustered;
    }

    /// <summary>La entrada respalda un artículo: la limpieza ya no la purga (trazabilidad).</summary>
    public void MarkUsed() => Status = SourceItemStatus.Used;
}
