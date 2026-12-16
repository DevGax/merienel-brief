using MerienelBrief.Domain.Sources;

namespace MerienelBrief.Application.Pipeline;

/// <summary>
/// Lee una fuente por su feed RSS/Atom o su API oficial (nunca scraping). La infraestructura implementa
/// las peticiones condicionales, el User-Agent identificable y los límites de tamaño y tiempo.
/// </summary>
public interface ISourceConnector
{
    /// <exception cref="SourceFetchException">La fuente no respondió bien o el contenido no es válido.</exception>
    Task<FetchResult> FetchAsync(ContentSource source, DateOnly editionDate, CancellationToken cancellationToken);
}

/// <param name="NotModified">304: nada nuevo desde la última lectura.</param>
public sealed record FetchResult(bool NotModified, IReadOnlyList<FetchedEntry> Entries, string? ETag, string? LastModified)
{
    public static FetchResult Unchanged(string? etag, string? lastModified) => new(true, [], etag, lastModified);
}

/// <summary>Una entrada tal como llega; el dominio la limpia y aplica la licencia al crear el <see cref="SourceItem"/>.</summary>
public sealed record FetchedEntry(
    string ExternalId,
    string Url,
    string Title,
    string? Excerpt,
    string? Author,
    DateTimeOffset? PublishedAt,
    string? Metadata = null,
    EphemerisFact? Ephemeris = null);

/// <summary>Hecho histórico de una efeméride: fecha, año y páginas de referencia.</summary>
public sealed record EphemerisFact(int Month, int Day, int? Year, IReadOnlyList<string> ReferenceUrls);

public sealed class SourceFetchException : Exception
{
    public SourceFetchException()
    {
    }

    public SourceFetchException(string message)
        : base(message)
    {
    }

    public SourceFetchException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
