using System.Net;
using System.Text;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Infrastructure.Ingestion;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Api.IntegrationTests.Pipeline;

/// <summary>Conector HTTP con respuestas simuladas: formatos, peticiones condicionales, límites y XXE.</summary>
public sealed class SourceConnectorTests
{
    private static readonly DateOnly Day = new(2026, 12, 15);

    [Fact]
    public async Task Rss_items_become_entries_with_absolute_links_and_plain_dates()
    {
        var (connector, _) = Connector(Xml("""
            <?xml version="1.0" encoding="UTF-8"?>
            <rss version="2.0"><channel><title>Prensa</title><link>https://fuente.test/</link><description>d</description>
              <item><title>Primera &amp; única</title><link>https://fuente.test/n/1</link><guid isPermaLink="false">id-1</guid>
                <description>&lt;p&gt;Resumen &lt;b&gt;breve&lt;/b&gt;&lt;/p&gt;</description><pubDate>Tue, 15 Dec 2026 09:30:00 GMT</pubDate></item>
              <item><title>Sin guid</title><link>/n/2</link></item>
              <item><title></title><link>https://fuente.test/n/3</link></item>
            </channel></rss>
            """, "application/rss+xml"));

        var result = await connector.FetchAsync(Feed(), Day, CancellationToken.None);

        Assert.False(result.NotModified);
        Assert.Equal(2, result.Entries.Count);
        var first = result.Entries[0];
        Assert.Equal(("id-1", "https://fuente.test/n/1", "Primera & única"), (first.ExternalId, first.Url, first.Title));
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 9, 30, 0, TimeSpan.Zero), first.PublishedAt);
        Assert.Contains("breve", first.Excerpt, StringComparison.Ordinal);
        Assert.Equal("https://fuente.test/n/2", result.Entries[1].Url);
    }

    [Fact]
    public async Task Atom_entries_are_read()
    {
        var (connector, _) = Connector(Xml("""
            <?xml version="1.0" encoding="utf-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom"><title>Eurostat</title><id>urn:feed</id><updated>2026-12-15T10:00:00Z</updated>
              <entry><title>Inflación anual</title><id>urn:e:1</id><updated>2026-12-15T09:00:00Z</updated>
                <link rel="alternate" href="https://ec.test/news/1"/><summary>La inflación bajó.</summary><author><name>Eurostat</name></author></entry>
            </feed>
            """, "application/atom+xml"));

        var entry = Assert.Single((await connector.FetchAsync(Feed(), Day, CancellationToken.None)).Entries);

        Assert.Equal(("urn:e:1", "https://ec.test/news/1", "Inflación anual", "La inflación bajó.", "Eurostat"), (entry.ExternalId, entry.Url, entry.Title, entry.Excerpt, entry.Author));
    }

    [Fact]
    public async Task External_entities_are_never_resolved()
    {
        var secret = Path.GetTempFileName();
        await File.WriteAllTextAsync(secret, "SECRETO-LOCAL", TestContext.Current.CancellationToken);
        try
        {
            var (connector, _) = Connector(Xml($"""
                <?xml version="1.0"?>
                <!DOCTYPE rss [<!ENTITY xxe SYSTEM "file:///{secret.Replace('\\', '/')}">]>
                <rss version="2.0"><channel><title>t</title><link>https://f.test</link><description>d</description>
                  <item><title>&xxe;</title><link>https://f.test/1</link></item></channel></rss>
                """, "application/rss+xml"));

            var outcome = await Record.ExceptionAsync(async () =>
            {
                var result = await connector.FetchAsync(Feed(), Day, CancellationToken.None);
                Assert.DoesNotContain(result.Entries, e => e.Title.Contains("SECRETO", StringComparison.Ordinal));
            });

            Assert.True(outcome is null or SourceFetchException, outcome?.ToString());
        }
        finally
        {
            File.Delete(secret);
        }
    }

    [Fact]
    public async Task Conditional_requests_send_the_stored_validators_and_304_is_unchanged()
    {
        var (connector, handler) = Connector(_ => new HttpResponseMessage(HttpStatusCode.NotModified));
        var source = Feed();
        source.RecordSuccess(DateTimeOffset.UtcNow, "\"abc\"", "Tue, 15 Dec 2026 09:00:00 GMT");

        var result = await connector.FetchAsync(source, Day, CancellationToken.None);

        Assert.True(result.NotModified);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("\"abc\"", request.Headers.IfNoneMatch.Single().Tag);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero), request.Headers.IfModifiedSince);
        Assert.StartsWith("MerienelBrief/1.0 (+https://contacto.test/fuentes)", request.Headers.UserAgent.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "HTTP 503")]
    [InlineData(HttpStatusCode.NotFound, "HTTP 404")]
    public async Task Http_errors_become_source_failures(HttpStatusCode status, string expected)
    {
        var (connector, _) = Connector(_ => new HttpResponseMessage(status));

        var error = await Assert.ThrowsAsync<SourceFetchException>(() => connector.FetchAsync(Feed(), Day, CancellationToken.None));

        Assert.StartsWith(expected, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Oversized_or_malformed_responses_are_rejected()
    {
        var (big, _) = Connector(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new string('x', 200_000)) }, maxBytes: 64 * 1024);
        var (broken, _) = Connector(Xml("<rss><channel><item>", "application/rss+xml"));

        Assert.Contains("demasiado grande", (await Assert.ThrowsAsync<SourceFetchException>(() => big.FetchAsync(Feed(), Day, CancellationToken.None))).Message, StringComparison.Ordinal);
        Assert.StartsWith("Feed no válido", (await Assert.ThrowsAsync<SourceFetchException>(() => broken.FetchAsync(Feed(), Day, CancellationToken.None))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task On_this_day_returns_facts_with_their_reference_pages_and_never_the_extracts()
    {
        const string json = """
            {"selected":[
              {"text":"Se inaugura el puente.","year":1910,"pages":[
                {"titles":{"normalized":"Puente"},"wikibase_item":"Q1","extract":"TEXTO CC BY-SA","content_urls":{"desktop":{"page":"https://es.wikipedia.org/wiki/Puente"}}},
                {"titles":{"normalized":"1910"},"content_urls":{"desktop":{"page":"https://es.wikipedia.org/wiki/1910"}}}]},
              {"text":"Hecho sin páginas.","year":1800,"pages":[]},
              {"year":1700,"pages":[{"titles":{"normalized":"X"},"content_urls":{"desktop":{"page":"https://es.wikipedia.org/wiki/X"}}}]}
            ]}
            """;
        var (connector, handler) = Connector(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        var source = ContentSource.Create(Guid.CreateVersion7(), "Efemérides", SourceConnector.WikimediaOnThisDay,
            "https://api.wikimedia.test/feed/v1/wikipedia/es/onthisday/selected/{MM}/{DD}", "https://es.wikipedia.org", "es", UsageMode.MetadataOnly, 2, null, 1440);

        var result = await connector.FetchAsync(source, new DateOnly(2026, 3, 7), CancellationToken.None);

        Assert.Equal("https://api.wikimedia.test/feed/v1/wikipedia/es/onthisday/selected/03/07", handler.Requests.Single().RequestUri!.AbsoluteUri);
        var fact = Assert.Single(result.Entries);
        Assert.Equal(("03-07:1910:Q1", "https://es.wikipedia.org/wiki/Puente", "Se inaugura el puente."), (fact.ExternalId, fact.Url, fact.Title));
        Assert.Equal((3, 7, 1910), (fact.Ephemeris!.Month, fact.Ephemeris.Day, fact.Ephemeris.Year!.Value));
        Assert.Equal(["https://es.wikipedia.org/wiki/Puente", "https://es.wikipedia.org/wiki/1910"], fact.Ephemeris.ReferenceUrls);
        Assert.Null(fact.Excerpt);
        Assert.DoesNotContain("CC BY-SA", fact.Metadata, StringComparison.Ordinal);
        Assert.Contains("\"wikidata\":\"Q1\"", fact.Metadata, StringComparison.Ordinal);
        Assert.Null(result.ETag);
    }

    [Fact]
    public async Task Wikidata_returns_events_and_births_of_the_day_with_their_references()
    {
        // Forma de application/sparql-results+json (W3C) tal como la devuelve WDQS v2 (QLever), «meta» incluido;
        // contrastada con una respuesta real de la misma consulta el 2026-12-16.
        const string json = """
            {"head":{"vars":["item","kind","label","description","date","article","links"]},"results":{"bindings":[
              {"item":{"type":"uri","value":"http://www.wikidata.org/entity/Q255"},"kind":{"type":"literal","value":"birth"},
               "label":{"type":"literal","value":"Ludwig van Beethoven","xml:lang":"es"},"description":{"type":"literal","value":"compositor alemán","xml:lang":"es"},
               "date":{"type":"literal","datatype":"http://www.w3.org/2001/XMLSchema#dateTime","value":"1770-12-16T00:00:00Z"},
               "article":{"type":"uri","value":"https://es.wikipedia.org/wiki/Ludwig_van_Beethoven"},"links":{"type":"literal","value":"275"}},
              {"item":{"type":"uri","value":"http://www.wikidata.org/entity/Q19024"},"kind":{"type":"literal","value":"event"},
               "label":{"type":"literal","value":"Motín del té","xml:lang":"es"},
               "date":{"type":"literal","value":"1773-12-16T00:00:00Z"},
               "article":{"type":"uri","value":"https://es.wikipedia.org/wiki/Mot%C3%ADn_del_t%C3%A9"},"links":{"type":"literal","value":"73"}},
              {"item":{"type":"uri","value":"http://www.wikidata.org/entity/Q19024"},"kind":{"type":"literal","value":"event"},
               "label":{"type":"literal","value":"Motín del té","xml:lang":"es"},
               "date":{"type":"literal","value":"1773-12-16T00:00:00Z"},
               "article":{"type":"uri","value":"https://es.wikipedia.org/wiki/Mot%C3%ADn_del_t%C3%A9"},"links":{"type":"literal","value":"73"}},
              {"item":{"type":"uri","value":"http://www.wikidata.org/entity/Q100"},"kind":{"type":"literal","value":"event"},
               "label":{"type":"literal","value":"Batalla antigua","xml:lang":"es"},
               "date":{"type":"literal","value":"-0217-12-16T00:00:00Z"},
               "article":{"type":"uri","value":"https://es.wikipedia.org/wiki/Batalla_antigua"},"links":{"type":"literal","value":"20"}},
              {"item":{"type":"uri","value":"http://www.wikidata.org/entity/Q101"},"kind":{"type":"literal","value":"event"},
               "label":{"type":"literal","value":"Otro día","xml:lang":"es"},
               "date":{"type":"literal","value":"1900-12-17T00:00:00Z"},
               "article":{"type":"uri","value":"https://es.wikipedia.org/wiki/Otro"},"links":{"type":"literal","value":"20"}},
              {"item":{"type":"uri","value":"http://www.wikidata.org/entity/Q102"},"kind":{"type":"literal","value":"event"},
               "label":{"type":"literal","value":"Sin artículo seguro","xml:lang":"es"},
               "date":{"type":"literal","value":"1900-12-16T00:00:00Z"},
               "article":{"type":"uri","value":"http://es.wikipedia.org/wiki/X"},"links":{"type":"literal","value":"20"}},
              {"item":{"type":"uri","value":"https://evil.test/entity/Q103"},"kind":{"type":"literal","value":"event"},
               "label":{"type":"literal","value":"Entidad ajena","xml:lang":"es"},
               "date":{"type":"literal","value":"1900-12-16T00:00:00Z"},
               "article":{"type":"uri","value":"https://es.wikipedia.org/wiki/Y"},"links":{"type":"literal","value":"20"}},
              {"item":{"type":"uri","value":"http://www.wikidata.org/entity/Q104"},"kind":{"type":"literal","value":"event"},
               "date":{"type":"literal","value":"1900-12-16T00:00:00Z"},
               "article":{"type":"uri","value":"https://es.wikipedia.org/wiki/Z"},"links":{"type":"literal","value":"20"}}
            ]},"meta":{"query-time-ms":248,"result-size-total":8,"warnings":[]}}
            """;
        var (connector, handler) = Connector(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/sparql-results+json") });

        var result = await connector.FetchAsync(Wikidata(), new DateOnly(2026, 12, 16), CancellationToken.None);

        var request = handler.Requests.Single();
        Assert.Equal("query.wikidata.test", request.RequestUri!.Host);
        Assert.Equal("/sparql", request.RequestUri.AbsolutePath);
        Assert.Equal("application/sparql-results+json", request.Headers.Accept.Single().MediaType);
        var query = Uri.UnescapeDataString(request.RequestUri.Query);
        Assert.Contains("MONTH(?date) = 12 && DAY(?date) = 16", query, StringComparison.Ordinal);
        Assert.Contains("wikibase:timeCalendarModel <http://www.wikidata.org/entity/Q1985727>", query, StringComparison.Ordinal);
        Assert.Contains("<https://es.wikipedia.org/>", query, StringComparison.Ordinal);

        Assert.Equal(["12-16:birth:Q255", "12-16:event:Q19024", "12-16:event:Q100"], result.Entries.Select(e => e.ExternalId));
        var birth = result.Entries[0];
        Assert.Equal(("https://www.wikidata.org/wiki/Q255", "Nacimiento de Ludwig van Beethoven", "compositor alemán"), (birth.Url, birth.Title, birth.Excerpt));
        Assert.Equal((12, 16, 1770), (birth.Ephemeris!.Month, birth.Ephemeris.Day, birth.Ephemeris.Year!.Value));
        Assert.Equal(["https://www.wikidata.org/wiki/Q255", "https://es.wikipedia.org/wiki/Ludwig_van_Beethoven"], birth.Ephemeris.ReferenceUrls);
        Assert.Contains("\"sitelinks\":275", birth.Metadata, StringComparison.Ordinal);
        Assert.Equal(("Motín del té", null), (result.Entries[1].Title, result.Entries[1].Excerpt));
        Assert.Equal(-217, result.Entries[2].Ephemeris!.Year);
    }

    [Theory]
    [InlineData("es\" } DELETE")]
    [InlineData("ES")]
    [InlineData("es-x")]
    public void Wikidata_rejects_a_language_that_could_alter_the_query(string language) =>
        Assert.Throws<SourceFetchException>(() => WikidataOnThisDayReader.BuildUri("https://query.wikidata.test/sparql", Day, language));

    [Fact]
    public async Task Wikidata_response_without_bindings_is_a_source_failure()
    {
        var (connector, _) = Connector(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"head\":{}}", Encoding.UTF8, "application/sparql-results+json") });

        var error = await Assert.ThrowsAsync<SourceFetchException>(() => connector.FetchAsync(Wikidata(), Day, CancellationToken.None));
        Assert.Contains("results.bindings", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 29)]
    [InlineData(12, 31)]
    public void Wikidata_query_targets_the_requested_day(int month, int day)
    {
        var uri = WikidataOnThisDayReader.BuildUri("https://query.wikidata.test/sparql", new DateOnly(2028, month, day), "es");

        var query = Uri.UnescapeDataString(uri.Query);
        Assert.StartsWith("?query=", query, StringComparison.Ordinal);
        Assert.Contains($"MONTH(?date) = {month} && DAY(?date) = {day}", query, StringComparison.Ordinal);
        Assert.Contains("LIMIT 30", query, StringComparison.Ordinal);
        Assert.Contains("LIMIT 20", query, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.31.255.255", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("198.18.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("::", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("64:ff9b::a00:1", false)]
    [InlineData("2002:a00:1::1", false)]
    [InlineData("2001:db8::1", false)]
    [InlineData("172.32.0.1", true)]
    [InlineData("8.8.8.8", true)]
    [InlineData("147.67.34.30", true)]
    [InlineData("::ffff:8.8.8.8", true)]
    [InlineData("2a00:1450:4001::1", true)]
    public void Only_global_unicast_addresses_are_reachable(string address, bool expected) =>
        Assert.Equal(expected, SourceHttpHandler.IsPublic(System.Net.IPAddress.Parse(address)));

    [Theory]
    [InlineData("https://127.0.0.1/feed.xml")]
    [InlineData("https://localhost/feed.xml")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    public async Task The_real_handler_refuses_internal_destinations(string url)
    {
        var options = new IngestionHttpOptions { ContactUrl = "https://contacto.test/fuentes" };
        using var client = new HttpClient(SourceHttpHandler.Create());
        var connector = new HttpSourceConnector(new SingleClientFactory(client), Options.Create(options));
        var source = ContentSource.Create(Guid.CreateVersion7(), "Interna", SourceConnector.Feed, url, "https://interna.test", "es", UsageMode.SummaryOnly, 1, null, 60);

        var error = await Assert.ThrowsAsync<SourceFetchException>(() => connector.FetchAsync(source, Day, CancellationToken.None));

        Assert.Contains("Destino no permitido", error.ToString(), StringComparison.Ordinal);
    }

    private static ContentSource Feed() =>
        ContentSource.Create(Guid.CreateVersion7(), "Fuente", SourceConnector.Feed, "https://fuente.test/feed.xml", "https://fuente.test", "es", UsageMode.SummaryOnly, 1, null, 60);

    private static ContentSource Wikidata() =>
        ContentSource.Create(Guid.CreateVersion7(), "Wikidata", SourceConnector.WikidataOnThisDay, "https://query.wikidata.test/sparql", "https://www.wikidata.org", "es", UsageMode.FullTextAllowed, 1, null, 1440);

    private static Func<HttpRequestMessage, HttpResponseMessage> Xml(string xml, string mediaType) =>
        _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(xml, Encoding.UTF8, mediaType) };

    private static (HttpSourceConnector Connector, StubHandler Handler) Connector(Func<HttpRequestMessage, HttpResponseMessage> respond, int maxBytes = 5 * 1024 * 1024)
    {
        var options = new IngestionHttpOptions { ContactUrl = "https://contacto.test/fuentes", MaxResponseBytes = maxBytes };
        var handler = new StubHandler(respond);
        var client = new HttpClient(handler);
        client.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
        return (new HttpSourceConnector(new SingleClientFactory(client), Options.Create(options)), handler);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var response = respond(request);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }
}
