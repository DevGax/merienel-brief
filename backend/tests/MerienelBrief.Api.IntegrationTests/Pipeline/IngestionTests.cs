using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Domain.Topics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MerienelBrief.Api.IntegrationTests.Pipeline;

[Collection(PipelineCollection.Name)]
public sealed class IngestionTests(PipelineApiFactory factory) : IAsyncLifetime
{
    private int _run;

    public async ValueTask InitializeAsync() => await factory.ResetPipelineAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task New_entries_are_stored_once_and_reruns_do_not_duplicate_them()
    {
        var source = await factory.AddSourceAsync(intervalMinutes: 15);
        factory.Sources.Respond(source.Id, Entries.News("a", "Primera"), Entries.News("b", "Segunda"), Entries.News("a", "Primera repetida en el lote"));

        var first = await IngestAsync();
        factory.Clock.Advance(TimeSpan.FromMinutes(15));
        var second = await IngestAsync();

        Assert.Equal((3, 2), (first.ItemsIn, first.ItemsOut));
        Assert.Equal((3, 0), (second.ItemsIn, second.ItemsOut));
        await factory.WithDbAsync(async db => Assert.Equal(2, await db.SourceItems.CountAsync(i => i.SourceId == source.Id)));
    }

    [Fact]
    public async Task The_same_news_url_from_two_feeds_is_stored_once()
    {
        var a = await factory.AddSourceAsync();
        var b = await factory.AddSourceAsync();
        factory.Sources.Respond(a.Id, Entries.News("a-1", "Titular", url: "https://noticias.test/x?utm_source=rss"));
        factory.Sources.Respond(b.Id, Entries.News("b-1", "Titular", url: "https://NOTICIAS.test/x#ancla"));

        await IngestAsync();

        await factory.WithDbAsync(async db => Assert.Equal(1, await db.SourceItems.CountAsync(i => i.CanonicalUrl == "https://noticias.test/x")));
    }

    [Fact]
    public async Task A_metadata_only_source_never_stores_text()
    {
        var source = await factory.AddSourceAsync(usage: UsageMode.MetadataOnly);
        factory.Sources.Respond(source.Id, Entries.News("m", "Titular", excerpt: "<p>Texto que la licencia no permite guardar</p>"));

        await IngestAsync();

        await factory.WithDbAsync(async db => Assert.Null((await db.SourceItems.SingleAsync(i => i.SourceId == source.Id)).Excerpt));
    }

    [Fact]
    public async Task Disabled_and_not_yet_due_sources_are_not_fetched()
    {
        var due = await factory.AddSourceAsync(intervalMinutes: 60);
        await IngestAsync();
        Assert.Single(factory.Sources.Calls);

        factory.Clock.Advance(TimeSpan.FromMinutes(59));
        await IngestAsync();
        Assert.Single(factory.Sources.Calls);

        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await IngestAsync();
        Assert.Equal(2, factory.Sources.Calls.Count);
        Assert.All(factory.Sources.Calls, c => Assert.Equal(due.Id, c.SourceId));
    }

    [Fact]
    public async Task The_database_refuses_to_enable_a_source_without_a_verified_license()
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => factory.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            "UPDATE app.content_sources SET is_enabled = true WHERE license_type = 'Unverified'")));

        Assert.Equal("ck_content_sources_enabled_requires_license", error.ConstraintName);
    }

    [Fact]
    public async Task Failures_back_off_and_five_in_a_row_disable_the_source_with_an_audit_record()
    {
        var failing = await factory.AddSourceAsync(intervalMinutes: 15);
        var healthy = await factory.AddSourceAsync(intervalMinutes: 15);
        factory.Sources.Fail(failing.Id, "HTTP 503 Service Unavailable");
        factory.Sources.Respond(healthy.Id, Entries.News("ok", "Sigue funcionando"));

        var first = await IngestAsync();
        Assert.Equal(JobRunStatus.PartiallySucceeded, first.Status);
        Assert.Contains("HTTP 503", first.ErrorSummary, StringComparison.Ordinal);

        for (var i = 0; i < 4; i++)
        {
            factory.Clock.Advance(ContentSource.MaxBackoff);
            await IngestAsync();
        }

        await factory.WithDbAsync(async db =>
        {
            var source = await db.ContentSources.SingleAsync(s => s.Id == failing.Id);
            Assert.False(source.IsEnabled);
            Assert.Equal(ContentSource.MaxConsecutiveFailures, source.ConsecutiveFailures);
            Assert.Contains("5 fallos", source.DisabledReason, StringComparison.Ordinal);
            var audit = await db.AuditLogs.SingleAsync(a => a.EntityId == failing.Id.ToString() && a.Action == "source.auto-disabled");
            Assert.Equal(("System", null), (audit.ActorRole, audit.ActorId));
            Assert.True((await db.ContentSources.SingleAsync(s => s.Id == healthy.Id)).IsEnabled);
        });
    }

    [Fact]
    public async Task Not_modified_counts_as_success_and_keeps_the_validators()
    {
        var source = await factory.AddSourceAsync(intervalMinutes: 15);
        factory.Sources.Respond(source.Id, (_, _) => new FetchResult(false, [Entries.News("1", "Uno")], "\"v1\"", "Tue, 15 Dec 2026 09:00:00 GMT"));
        await IngestAsync();

        factory.Sources.Respond(source.Id, (s, _) =>
        {
            Assert.Equal("\"v1\"", s.ETag);
            return FetchResult.Unchanged(null, null);
        });
        factory.Clock.Advance(TimeSpan.FromMinutes(15));
        var run = await IngestAsync();

        Assert.Equal(JobRunStatus.Succeeded, run.Status);
        await factory.WithDbAsync(async db =>
        {
            var stored = await db.ContentSources.SingleAsync(s => s.Id == source.Id);
            Assert.Equal(("\"v1\"", "Tue, 15 Dec 2026 09:00:00 GMT", 0), (stored.ETag, stored.LastModified, stored.ConsecutiveFailures));
        });
    }

    [Theory]
    [InlineData(SourceConnector.WikimediaOnThisDay, UsageMode.MetadataOnly)]
    [InlineData(SourceConnector.WikidataOnThisDay, UsageMode.FullTextAllowed)]
    public async Task Ephemerides_feed_the_topic_backlog_for_today_and_the_lookahead_days_once(SourceConnector connector, UsageMode usage)
    {
        var source = await factory.AddSourceAsync(connector, usage, intervalMinutes: 1440);
        factory.Sources.Respond(source.Id, (_, date) => new FetchResult(
            false,
            [
                new FetchedEntry($"{date:MM-dd}:1969:Q1", "https://es.wikipedia.org/wiki/Luna", $"Hecho del {date:dd/MM}", null, null, null, "{}",
                    new EphemerisFact(date.Month, date.Day, 1969, ["https://es.wikipedia.org/wiki/Luna", "https://es.wikipedia.org/wiki/Apolo_11"])),
            ],
            null,
            null));

        var run = await IngestAsync();
        factory.Clock.Advance(TimeSpan.FromDays(1));
        await IngestAsync();

        var lookahead = new PipelineOptions().EphemerisLookaheadDays;
        Assert.Equal(lookahead + 1, run.ItemsOut);
        await factory.WithDbAsync(async db =>
        {
            // Mismo enlace de referencia en días distintos: entradas distintas (la URL no es única en efemérides).
            Assert.Equal(lookahead + 2, await db.SourceItems.CountAsync(i => i.SourceId == source.Id));
            var topics = await db.TopicBacklog.ToListAsync();
            Assert.Equal(lookahead + 2, topics.Count);
            Assert.All(topics, t =>
            {
                Assert.Equal((TopicOrigin.Ephemeris, TopicStatus.Proposed, 1969), (t.Origin, t.Status, t.EventYear!.Value));
                Assert.Equal(2, t.ReferenceUrls.Length);
                Assert.NotNull(t.SourceItemId);
            });
        });
    }

    [Fact]
    public async Task The_seeded_sources_are_the_verified_ones_and_wikimedia_waits_for_verification()
    {
        await factory.WithDbAsync(async db =>
        {
            var seedIds = MerienelBrief.Infrastructure.Persistence.Seed.SourceSeed.Items.Select(i => i.Id).ToList();
            var seeded = await db.ContentSources.Where(s => seedIds.Contains(s.Id)).OrderBy(s => s.Name).ToListAsync();
            Assert.Equal(4, seeded.Count);
            var verified = seeded.Where(s => s.LicenseIsVerified).Select(s => (s.Name, s.LicenseType)).ToList();
            Assert.Equal(
                [
                    ("Comisión Europea — Sala de prensa", LicenseType.CcBy40),
                    ("Eurostat — Noticias", LicenseType.CcBy40),
                    ("Wikidata — Efemérides (consulta SPARQL oficial)", LicenseType.Cc0),
                ],
                verified);
            // La migración siembra habilitadas exactamente las verificadas (el reinicio de pruebas las apaga).
            Assert.All(MerienelBrief.Infrastructure.Persistence.Seed.SourceSeed.Items, i => Assert.Equal(i.License != LicenseType.Unverified, i.Enabled));
            var wikimedia = seeded.Single(s => s.Connector == SourceConnector.WikimediaOnThisDay);
            Assert.Equal(LicenseType.Unverified, wikimedia.LicenseType);
            var wikidata = seeded.Single(s => s.Connector == SourceConnector.WikidataOnThisDay);
            Assert.Equal(("https://query-next.wikidata.org/sparql", "es", 1), (wikidata.EndpointUrl, wikidata.Language, wikidata.ReliabilityTier));
            Assert.All(seeded, s => Assert.StartsWith("https://", s.EndpointUrl, StringComparison.Ordinal));
        });
    }

    private async Task<JobRun> IngestAsync() =>
        await factory.RunAsync(JobKind.Ingest, $"prueba:{Guid.NewGuid():N}:{++_run}") ?? throw new InvalidOperationException("Ejecución duplicada inesperada.");
}
