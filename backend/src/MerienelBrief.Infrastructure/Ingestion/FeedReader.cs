using System.ServiceModel.Syndication;
using System.Xml;
using MerienelBrief.Application.Pipeline;

namespace MerienelBrief.Infrastructure.Ingestion;

/// <summary>
/// RSS 2.0 y Atom 1.0 con <see cref="SyndicationFeed"/>. El XML se lee sin DTD ni resolución de
/// entidades externas (XXE) y con tamaño acotado.
/// </summary>
internal static class FeedReader
{
    public static IReadOnlyList<FetchedEntry> Read(Stream body, Uri baseUri)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            MaxCharactersFromEntities = 1024,
            MaxCharactersInDocument = 50_000_000,
        };

        SyndicationFeed feed;
        try
        {
            using var reader = XmlReader.Create(body, settings);
            feed = SyndicationFeed.Load(reader);
        }
        catch (Exception ex) when (ex is XmlException or InvalidOperationException or FormatException or NotSupportedException)
        {
            throw new SourceFetchException($"Feed no válido: {ex.Message}", ex);
        }

        return feed.Items.Select(item => ToEntry(item, feed.BaseUri ?? baseUri)).OfType<FetchedEntry>().ToList();
    }

    private static FetchedEntry? ToEntry(SyndicationItem item, Uri baseUri)
    {
        var link = item.Links.FirstOrDefault(l => l.RelationshipType is null or "alternate") ?? item.Links.FirstOrDefault();
        var url = link?.Uri is { } uri
            ? (uri.IsAbsoluteUri ? uri : new Uri(link.BaseUri ?? item.BaseUri ?? baseUri, uri)).AbsoluteUri
            : Uri.TryCreate(item.Id, UriKind.Absolute, out var idUri) ? idUri.AbsoluteUri : null;
        var title = item.Title?.Text;
        if (url is null || string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var excerpt = item.Summary?.Text ?? (item.Content as TextSyndicationContent)?.Text;
        var author = item.Authors.Select(a => a.Name ?? a.Email).FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));
        DateTimeOffset? published = item.PublishDate != default ? item.PublishDate
            : item.LastUpdatedTime != default ? item.LastUpdatedTime
            : null;
        return new FetchedEntry(item.Id ?? url, url, title, excerpt, author, published);
    }
}
