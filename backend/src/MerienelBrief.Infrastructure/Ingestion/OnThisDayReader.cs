using System.Text.Json;
using MerienelBrief.Application.Pipeline;

namespace MerienelBrief.Infrastructure.Ingestion;

/// <summary>
/// API «tal día como hoy» de Wikimedia (<c>feed/onthisday/selected</c>, perfil OnThisDay 0.5.0).
/// Se toma el hecho (frase y año), las URL de sus páginas y sus identificadores de Wikidata.
/// Los extractos de las páginas (texto CC BY-SA) no se leen.
/// </summary>
internal static class OnThisDayReader
{
    private const int MaxReferences = 5;

    public static IReadOnlyList<FetchedEntry> Read(Stream body, DateOnly date)
    {
        try
        {
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 32 });
            if (!document.RootElement.TryGetProperty("selected", out var selected) || selected.ValueKind != JsonValueKind.Array)
            {
                throw new SourceFetchException("Respuesta de efemérides sin la lista «selected».");
            }

            var entries = new List<FetchedEntry>();
            foreach (var fact in selected.EnumerateArray())
            {
                if (ToEntry(fact, date) is { } entry)
                {
                    entries.Add(entry);
                }
            }

            return entries;
        }
        catch (JsonException ex)
        {
            throw new SourceFetchException($"JSON de efemérides no válido: {ex.Message}", ex);
        }
    }

    private static FetchedEntry? ToEntry(JsonElement fact, DateOnly date)
    {
        var text = fact.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        int? year = fact.TryGetProperty("year", out var y) && y.TryGetInt32(out var value) ? value : null;
        var pages = fact.TryGetProperty("pages", out var p) && p.ValueKind == JsonValueKind.Array
            ? p.EnumerateArray().Select(Page).OfType<(string Url, string Title, string? Wikidata)>().Take(MaxReferences).ToList()
            : [];
        if (string.IsNullOrWhiteSpace(text) || pages.Count == 0)
        {
            return null;
        }

        var key = $"{date.Month:D2}-{date.Day:D2}:{year}:{pages[0].Wikidata ?? pages[0].Title}";
        var metadata = JsonSerializer.Serialize(new
        {
            month = date.Month,
            day = date.Day,
            year,
            pages = pages.Select(page => new { title = page.Title, url = page.Url, wikidata = page.Wikidata }),
        });
        return new FetchedEntry(
            key,
            pages[0].Url,
            text,
            Excerpt: null,
            Author: null,
            PublishedAt: null,
            Metadata: metadata,
            Ephemeris: new EphemerisFact(date.Month, date.Day, year, pages.Select(page => page.Url).ToList()));
    }

    private static (string Url, string Title, string? Wikidata)? Page(JsonElement page)
    {
        var url = page.TryGetProperty("content_urls", out var urls)
            && urls.TryGetProperty("desktop", out var desktop)
            && desktop.TryGetProperty("page", out var href)
            ? href.GetString()
            : null;
        var title = page.TryGetProperty("titles", out var titles) && titles.TryGetProperty("normalized", out var normalized) ? normalized.GetString() : null;
        var wikidata = page.TryGetProperty("wikibase_item", out var q) && q.ValueKind == JsonValueKind.String ? q.GetString() : null;
        return url is null || title is null || !url.StartsWith("https://", StringComparison.Ordinal) ? null : (url, title, wikidata);
    }
}
