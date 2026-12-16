using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Sources;

namespace MerienelBrief.Domain.Tests.Sources;

public sealed class ContentSourceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    internal static ContentSource NewSource(UsageMode usage = UsageMode.FullTextAllowed, int interval = 60) =>
        ContentSource.Create(Guid.CreateVersion7(), "Fuente", SourceConnector.Feed, "https://example.org/feed.xml", "https://example.org", "es", usage, 1, null, interval);

    internal static ContentSource EnabledSource(UsageMode usage = UsageMode.FullTextAllowed, int interval = 60)
    {
        var source = NewSource(usage, interval);
        source.RecordLicense(LicenseType.CcBy40, "https://example.org/legal", "Aviso legal leído", null, T0);
        source.Enable(T0);
        return source;
    }

    [Fact]
    public void A_source_without_a_verified_license_cannot_be_enabled()
    {
        var source = NewSource();

        var error = Assert.Throws<DomainException>(() => source.Enable(T0));

        Assert.Equal("license-not-verified", error.Code);
        Assert.False(source.IsEnabled);
    }

    [Fact]
    public void Recording_unverified_as_the_license_is_refused()
    {
        var source = NewSource();

        Assert.Equal("license-required", Assert.Throws<DomainException>(() => source.RecordLicense(LicenseType.Unverified, "https://example.org/legal", "x", null, T0)).Code);
    }

    [Theory]
    [InlineData("http://example.org/feed.xml")]
    [InlineData("ftp://example.org/feed.xml")]
    [InlineData("https://user:pass@example.org/feed.xml")]
    [InlineData("no es una url")]
    public void Only_https_urls_without_credentials_are_accepted(string url)
    {
        Assert.Throws<DomainException>(() =>
            ContentSource.Create(Guid.CreateVersion7(), "Fuente", SourceConnector.Feed, url, "https://example.org", "es", UsageMode.FullTextAllowed, 1, null, 60));
    }

    [Fact]
    public void An_on_this_day_endpoint_needs_month_and_day_placeholders()
    {
        Assert.Throws<DomainException>(() =>
            ContentSource.Create(Guid.CreateVersion7(), "Efemérides", SourceConnector.WikimediaOnThisDay, "https://es.wikipedia.org/api/rest_v1/feed/onthisday/selected", "https://es.wikipedia.org", "es", UsageMode.SummaryOnly, 2, null, 1440));

        var source = ContentSource.Create(Guid.CreateVersion7(), "Efemérides", SourceConnector.WikimediaOnThisDay, "https://es.wikipedia.org/api/rest_v1/feed/onthisday/selected/{MM}/{DD}", "https://es.wikipedia.org", "es", UsageMode.SummaryOnly, 2, null, 1440);
        Assert.Equal("https://es.wikipedia.org/api/rest_v1/feed/onthisday/selected/03/07", source.EndpointFor(new DateOnly(2026, 3, 7)));
    }

    [Theory]
    [InlineData("https://query-next.wikidata.org/sparql?query=SELECT")]
    [InlineData("https://query-next.wikidata.org/sparql/{MM}")]
    public void A_wikidata_endpoint_carries_no_query_because_the_connector_builds_it(string endpoint)
    {
        var error = Assert.Throws<DomainException>(() =>
            ContentSource.Create(Guid.CreateVersion7(), "Wikidata", SourceConnector.WikidataOnThisDay, endpoint, "https://www.wikidata.org", "es", UsageMode.FullTextAllowed, 1, null, 1440));
        Assert.Equal("invalid_endpoint_url", error.Code);
    }

    [Fact]
    public void Both_on_this_day_connectors_are_ephemerides_and_feeds_are_not()
    {
        Assert.True(SourceConnector.WikimediaOnThisDay.IsEphemeris());
        Assert.True(SourceConnector.WikidataOnThisDay.IsEphemeris());
        Assert.False(SourceConnector.Feed.IsEphemeris());
    }

    [Fact]
    public void A_source_is_due_only_when_enabled_and_its_interval_has_passed()
    {
        var source = EnabledSource(interval: 60);
        Assert.True(source.IsDue(T0));

        source.RecordSuccess(T0, "\"v1\"", null);

        Assert.False(source.IsDue(T0.AddMinutes(59)));
        Assert.True(source.IsDue(T0.AddMinutes(60)));
        Assert.Equal("\"v1\"", source.ETag);
    }

    [Fact]
    public void Failures_back_off_exponentially_up_to_a_day()
    {
        var source = EnabledSource(interval: 60);

        source.RecordFailure(T0, "timeout");
        Assert.Equal(T0.AddHours(2), source.NextFetchAt);
        source.RecordFailure(T0, "timeout");
        Assert.Equal(T0.AddHours(4), source.NextFetchAt);
        source.RecordFailure(T0, "timeout");
        source.RecordFailure(T0, "timeout");
        Assert.Equal(T0.AddHours(16), source.NextFetchAt);

        var slow = EnabledSource(interval: 1440);
        slow.RecordFailure(T0, "timeout");
        Assert.Equal(T0.AddHours(24), slow.NextFetchAt);
    }

    [Fact]
    public void Five_consecutive_failures_disable_the_source_and_a_success_resets_the_count()
    {
        var source = EnabledSource();
        for (var i = 0; i < 4; i++)
        {
            Assert.False(source.RecordFailure(T0, "HTTP 503"));
        }

        source.RecordSuccess(T0, null, null);
        Assert.Equal(0, source.ConsecutiveFailures);

        var disabled = false;
        for (var i = 0; i < 5; i++)
        {
            disabled = source.RecordFailure(T0, "HTTP 503");
        }

        Assert.True(disabled);
        Assert.False(source.IsEnabled);
        Assert.Contains("5 fallos", source.DisabledReason, StringComparison.Ordinal);
        Assert.False(source.RecordFailure(T0, "HTTP 503"));
    }

    [Fact]
    public void Re_enabling_clears_failures_and_fetches_at_once()
    {
        var source = EnabledSource();
        for (var i = 0; i < 5; i++)
        {
            source.RecordFailure(T0, "HTTP 503");
        }

        source.Enable(T0.AddDays(1));

        Assert.True(source.IsEnabled);
        Assert.Equal(0, source.ConsecutiveFailures);
        Assert.True(source.IsDue(T0.AddDays(1)));
    }
}
