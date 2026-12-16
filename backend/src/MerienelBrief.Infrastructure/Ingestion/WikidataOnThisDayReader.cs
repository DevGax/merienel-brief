using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using MerienelBrief.Application.Pipeline;

namespace MerienelBrief.Infrastructure.Ingestion;

/// <summary>
/// Efemérides desde el servicio de consultas SPARQL oficial de Wikidata (v2, QLever; datos CC0).
/// Para un día se piden dos grupos con cupo propio: hechos con fecha (P585) y nacimientos (P569),
/// ordenados por número de Wikipedias que los tratan, con artículo en la Wikipedia del idioma de la
/// fuente y etiqueta en ese idioma. Solo cuentan las fechas con precisión de día registradas en
/// calendario gregoriano: Wikidata normaliza las fechas julianas al gregoriano y darían un día
/// distinto al que se conmemora (ADR-027). La consulta usa solo SPARQL 1.1 estándar.
/// </summary>
internal static partial class WikidataOnThisDayReader
{
    public const string ResultsMediaType = "application/sparql-results+json";

    internal const int EventLimit = 30;
    internal const int EventMinSitelinks = 15;
    internal const int BirthLimit = 20;
    internal const int BirthMinSitelinks = 60;

    private const string GregorianCalendar = "http://www.wikidata.org/entity/Q1985727";

    public static Uri BuildUri(string endpoint, DateOnly date, string language)
    {
        if (!LanguagePattern().IsMatch(language))
        {
            throw new SourceFetchException($"Idioma de fuente no válido para Wikidata: «{language}».");
        }

        var query = Query(date.Month, date.Day, language);
        return new Uri($"{endpoint}?query={Uri.EscapeDataString(query)}");
    }

    internal static string Query(int month, int day, string language) => $$"""
        PREFIX p: <http://www.wikidata.org/prop/>
        PREFIX psv: <http://www.wikidata.org/prop/statement/value/>
        PREFIX wikibase: <http://wikiba.se/ontology#>
        PREFIX schema: <http://schema.org/>
        PREFIX rdfs: <http://www.w3.org/2000/01/rdf-schema#>
        SELECT ?item ?kind ?label ?description ?date ?article ?links WHERE {
          { {{Group("P585", "event", EventLimit, EventMinSitelinks, month, day)}} }
          UNION
          { {{Group("P569", "birth", BirthLimit, BirthMinSitelinks, month, day)}} }
          ?article schema:about ?item ; schema:isPartOf <https://{{language}}.wikipedia.org/> .
          ?item rdfs:label ?label . FILTER(LANG(?label) = "{{language}}")
          OPTIONAL { ?item schema:description ?description . FILTER(LANG(?description) = "{{language}}") }
        }
        ORDER BY ?kind DESC(?links)
        """;

    private static string Group(string property, string kind, int limit, int minSitelinks, int month, int day) => $$"""
        { SELECT DISTINCT ?item ?date ?links ("{{kind}}" AS ?kind) WHERE {
            ?item p:{{property}}/psv:{{property}} ?value .
            ?value wikibase:timePrecision 11 ; wikibase:timeValue ?date ; wikibase:timeCalendarModel <{{GregorianCalendar}}> .
            FILTER(MONTH(?date) = {{month.ToString(CultureInfo.InvariantCulture)}} && DAY(?date) = {{day.ToString(CultureInfo.InvariantCulture)}})
            ?item wikibase:sitelinks ?links .
            FILTER(?links >= {{minSitelinks.ToString(CultureInfo.InvariantCulture)}})
          } ORDER BY DESC(?links) LIMIT {{limit.ToString(CultureInfo.InvariantCulture)}} }
        """;

    public static IReadOnlyList<FetchedEntry> Read(Stream body, DateOnly date)
    {
        try
        {
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 32 });
            if (!document.RootElement.TryGetProperty("results", out var results)
                || !results.TryGetProperty("bindings", out var bindings)
                || bindings.ValueKind != JsonValueKind.Array)
            {
                throw new SourceFetchException("Respuesta de Wikidata sin «results.bindings».");
            }

            var entries = new List<FetchedEntry>();
            foreach (var binding in bindings.EnumerateArray())
            {
                if (ToEntry(binding, date) is { } entry)
                {
                    entries.Add(entry);
                }
            }

            // Un elemento puede salir varias veces (varias declaraciones de fecha o de etiqueta).
            return entries.DistinctBy(e => e.ExternalId, StringComparer.Ordinal).ToList();
        }
        catch (JsonException ex)
        {
            throw new SourceFetchException($"JSON de Wikidata no válido: {ex.Message}", ex);
        }
    }

    private static FetchedEntry? ToEntry(JsonElement binding, DateOnly date)
    {
        var item = Value(binding, "item");
        var kind = Value(binding, "kind");
        var label = Value(binding, "label");
        var article = Value(binding, "article");
        var description = Value(binding, "description");
        var qid = item is null ? null : EntityPattern().Match(item) is { Success: true } m ? m.Groups[1].Value : null;
        var parsed = ParseDate(Value(binding, "date"));
        if (qid is null || string.IsNullOrWhiteSpace(label) || kind is not ("event" or "birth")
            || article is null || !article.StartsWith("https://", StringComparison.Ordinal)
            || parsed is not { } when || when.Month != date.Month || when.Day != date.Day)
        {
            return null;
        }

        var entityUrl = $"https://www.wikidata.org/wiki/{qid}";
        var title = kind == "birth" ? $"Nacimiento de {label}" : label;
        int.TryParse(Value(binding, "links"), NumberStyles.None, CultureInfo.InvariantCulture, out var sitelinks);
        var metadata = JsonSerializer.Serialize(new
        {
            month = date.Month,
            day = date.Day,
            year = when.Year,
            kind,
            wikidata = qid,
            label,
            sitelinks,
            article,
        });
        return new FetchedEntry(
            $"{date.Month:D2}-{date.Day:D2}:{kind}:{qid}",
            entityUrl,
            title,
            Excerpt: string.IsNullOrWhiteSpace(description) ? null : description,
            Author: null,
            PublishedAt: null,
            Metadata: metadata,
            Ephemeris: new EphemerisFact(date.Month, date.Day, when.Year, [entityUrl, article]));
    }

    private static string? Value(JsonElement binding, string name) =>
        binding.TryGetProperty(name, out var cell) && cell.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>Año (negativo antes de Cristo, convención de Wikidata), mes y día de un xsd:dateTime.</summary>
    private static (int Year, int Month, int Day)? ParseDate(string? value)
    {
        if (value is null || DatePattern().Match(value) is not { Success: true } match)
        {
            return null;
        }

        var year = int.Parse(match.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var month = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        var day = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
        return year == 0 ? null : (year, month, day);
    }

    [GeneratedRegex("^[a-z]{2,3}$", RegexOptions.CultureInvariant)]
    private static partial Regex LanguagePattern();

    [GeneratedRegex("^http://www\\.wikidata\\.org/entity/(Q[1-9][0-9]{0,11})$", RegexOptions.CultureInvariant)]
    private static partial Regex EntityPattern();

    [GeneratedRegex("^(-?[0-9]{1,6})-([0-9]{2})-([0-9]{2})T", RegexOptions.CultureInvariant)]
    private static partial Regex DatePattern();
}
