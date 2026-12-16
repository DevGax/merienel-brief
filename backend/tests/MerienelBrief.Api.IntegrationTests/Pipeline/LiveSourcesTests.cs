using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Infrastructure.Ingestion;
using MerienelBrief.Infrastructure.Persistence.Seed;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Api.IntegrationTests.Pipeline;

/// <summary>
/// Ingesta real contra las fuentes del seed (y candidatas), con el conector de producción. Depende de
/// la red y de terceros, así que solo corre con <c>MERIENEL_LIVE_SOURCES=1</c>; CI no la ejecuta.
/// </summary>
public sealed class LiveSourcesTests
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("MERIENEL_LIVE_SOURCES") == "1";
    private static readonly string? ContactUrl = Environment.GetEnvironmentVariable("MERIENEL_LIVE_CONTACT_URL");

    public static TheoryData<string> SeededSources() => new(SourceSeed.Items.Select(i => i.Name));

    [Theory]
    [MemberData(nameof(SeededSources))]
    public async Task Seeded_sources_answer_with_usable_entries(string name)
    {
        Assert.SkipUnless(Enabled, "Prueba en vivo: define MERIENEL_LIVE_SOURCES=1.");
        var seed = SourceSeed.Items.Single(i => i.Name == name);
        // El servicio de consultas de Wikidata responde 403 a un User-Agent sin contacto real.
        Assert.SkipWhen(
            seed.Connector == SourceConnector.WikidataOnThisDay && string.IsNullOrEmpty(ContactUrl),
            "Wikidata exige un contacto real en el User-Agent: define MERIENEL_LIVE_CONTACT_URL (https).");
        var source = ContentSource.Create(seed.Id, seed.Name, seed.Connector, seed.EndpointUrl, seed.HomepageUrl, seed.Language, seed.Usage, seed.Tier, null, seed.IntervalMinutes);

        await AssertUsableAsync(source);
    }

    [Fact]
    public async Task Our_world_in_data_candidate_feed_is_readable()
    {
        Assert.SkipUnless(Enabled, "Prueba en vivo: define MERIENEL_LIVE_SOURCES=1.");
        var source = ContentSource.Create(Guid.CreateVersion7(), "Our World in Data", SourceConnector.Feed,
            "https://ourworldindata.org/atom.xml", "https://ourworldindata.org", "en", UsageMode.SummaryOnly, 1, null, 360);

        await AssertUsableAsync(source);
    }

    private static async Task AssertUsableAsync(ContentSource source)
    {
        var result = await Connector().FetchAsync(source, DateOnly.FromDateTime(DateTime.UtcNow), TestContext.Current.CancellationToken);

        Assert.False(result.NotModified);
        Assert.NotEmpty(result.Entries);
        Assert.All(result.Entries, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Title));
            Assert.StartsWith("https://", e.Url, StringComparison.Ordinal);
            Assert.True(!source.Connector.IsEphemeris() || e.Ephemeris is not null, "Una efeméride llega con su fecha.");
            Assert.NotNull(SourceItem.Create(Guid.CreateVersion7(), source, e.ExternalId, e.Url, e.Title, e.Excerpt, e.Author, e.PublishedAt, e.Metadata, DateTimeOffset.UtcNow));
        });
        TestContext.Current.SendDiagnosticMessage($"{source.Name}: {result.Entries.Count} entradas; primera: «{result.Entries[0].Title}»");
    }

    private static HttpSourceConnector Connector()
    {
        var options = new IngestionHttpOptions
        {
            ContactUrl = ContactUrl ?? "https://example.org/merienel-brief-pruebas",
        };
        var client = new HttpClient(SourceHttpHandler.Create())
        {
            Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
        return new HttpSourceConnector(new Factory(client), Options.Create(options));
    }

    private sealed class Factory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }
}
