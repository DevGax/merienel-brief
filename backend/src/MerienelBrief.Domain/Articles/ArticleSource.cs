using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Articles;

/// <summary>
/// Fuente citada por un artículo (bloque «Fuentes»). En M5 se enlazará con el elemento de fuente ingerido
/// (<c>source_items</c>); hasta entonces se guarda la cita completa.
/// </summary>
public sealed class ArticleSource
{
    public const int PublisherMaxLength = 120;
    public const int TitleMaxLength = 300;
    public const int UrlMaxLength = 2048;

    private ArticleSource(Guid id, int position, SourceRole role, string publisher, string citedTitle, string citedUrl, DateTimeOffset accessedAt)
    {
        Id = id;
        Position = position;
        Role = role;
        Publisher = publisher;
        CitedTitle = citedTitle;
        CitedUrl = citedUrl;
        AccessedAt = accessedAt;
    }

    public Guid Id { get; private set; }

    public Guid ArticleId { get; private set; }

    public int Position { get; private set; }

    public SourceRole Role { get; private set; }

    public string Publisher { get; private set; }

    public string CitedTitle { get; private set; }

    public string CitedUrl { get; private set; }

    public DateTimeOffset AccessedAt { get; private set; }

    internal static ArticleSource Create(Guid id, int position, SourceRole role, string publisher, string citedTitle, string citedUrl, DateTimeOffset accessedAt)
    {
        if (!Uri.TryCreate(citedUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || citedUrl.Length > UrlMaxLength)
        {
            throw new DomainException("invalid_source_url", "Cada fuente necesita una URL https absoluta.");
        }

        return new ArticleSource(
            id,
            position,
            role,
            Text.Require(publisher, PublisherMaxLength, "source_publisher"),
            Text.Require(citedTitle, TitleMaxLength, "source_title"),
            uri.AbsoluteUri,
            accessedAt);
    }
}
