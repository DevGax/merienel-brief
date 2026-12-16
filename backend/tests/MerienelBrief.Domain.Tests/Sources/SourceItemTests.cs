using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Sources;

namespace MerienelBrief.Domain.Tests.Sources;

public sealed class SourceItemTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("http://Example.org/a?utm_source=x&id=3#top", "https://example.org/a?id=3")]
    [InlineData("https://example.org:443/a?fbclid=1", "https://example.org/a")]
    [InlineData("https://EXAMPLE.org/A", "https://example.org/A")]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("/relativa", null)]
    public void Urls_are_canonicalised(string url, string? expected)
    {
        Assert.Equal(expected, SourceText.CanonicalUrl(url));
    }

    [Fact]
    public void Html_becomes_plain_text_without_scripts()
    {
        var text = SourceText.PlainText("<p>Hola&nbsp;<b>mundo</b></p><script>alert(1)</script>\n\n<i>fin</i>", 100);

        Assert.Equal("Hola mundo fin", text);
        Assert.Equal("abc…", SourceText.PlainText("abcdef", 3));
    }

    [Fact]
    public void The_content_hash_ignores_case_accents_and_punctuation()
    {
        Assert.Equal(SourceText.ContentHash("La Comisión aprueba: ¡el plan!"), SourceText.ContentHash("la comision APRUEBA el plan"));
        Assert.NotEqual(SourceText.ContentHash("plan A"), SourceText.ContentHash("plan B"));
    }

    [Fact]
    public void A_metadata_only_source_never_stores_an_excerpt()
    {
        var source = ContentSourceTests.EnabledSource(UsageMode.MetadataOnly);

        var item = SourceItem.Create(Guid.CreateVersion7(), source, "id-1", "https://example.org/n/1", "Titular", "<p>Texto que no se puede guardar</p>", "Autora", T0, null, T0);

        Assert.Null(item.Excerpt);
        Assert.Equal("Titular", item.Title);
    }

    [Fact]
    public void A_summary_source_stores_a_clean_excerpt_and_falls_back_to_the_url_as_id()
    {
        var source = ContentSourceTests.EnabledSource(UsageMode.SummaryOnly);

        var item = SourceItem.Create(Guid.CreateVersion7(), source, "  ", "https://example.org/n/1?utm_medium=rss", "<b>Titular</b>", "<p>Resumen</p>", null, null, null, T0);

        Assert.Equal("Resumen", item.Excerpt);
        Assert.Equal("https://example.org/n/1", item.ExternalId);
        Assert.Equal(SourceItemStatus.New, item.Status);
    }

    [Fact]
    public void Items_without_title_or_valid_url_are_rejected()
    {
        var source = ContentSourceTests.EnabledSource();

        Assert.Equal("invalid-item-title", Assert.Throws<DomainException>(() => SourceItem.Create(Guid.CreateVersion7(), source, "1", "https://example.org/1", "<p> </p>", null, null, null, null, T0)).Code);
        Assert.Equal("invalid-item-url", Assert.Throws<DomainException>(() => SourceItem.Create(Guid.CreateVersion7(), source, "1", "mailto:a@b.c", "Titular", null, null, null, null, T0)).Code);
    }

    [Fact]
    public void A_cluster_counts_its_items_and_marks_them_clustered()
    {
        var source = ContentSourceTests.EnabledSource();
        var first = SourceItem.Create(Guid.CreateVersion7(), source, "1", "https://example.org/1", "Titular", null, null, null, null, T0);
        var second = SourceItem.Create(Guid.CreateVersion7(), source, "2", "https://example.org/2", "Titular parecido", null, null, null, null, T0);

        var cluster = StoryCluster.StartWith(Guid.CreateVersion7(), first, null, T0);
        cluster.Add(second, T0.AddHours(1));

        Assert.Equal(2, cluster.ItemCount);
        Assert.Equal("Titular", cluster.TopicLabel);
        Assert.Equal(T0.AddHours(1), cluster.LastSeenAt);
        Assert.All([first, second], i => Assert.Equal((SourceItemStatus.Clustered, cluster.Id), (i.Status, i.ClusterId)));
    }
}

public sealed class TitleSimilarityTests
{
    [Fact]
    public void Same_story_with_different_wording_scores_high_and_unrelated_scores_low()
    {
        var a = "La Comisión propone una ley de economía circular para Europa";
        var b = "Ley de economía circular: la Comisión propone el plan para Europa";
        var c = "Eurostat publica la inflación de noviembre";

        Assert.True(SourceText.TitleSimilarity(a, b) >= 0.5, SourceText.TitleSimilarity(a, b).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(SourceText.TitleSimilarity(a, c) < 0.2);
        Assert.Equal(1, SourceText.TitleSimilarity("ÉXITO rotundo", "exito, rotundo"));
        Assert.Equal(0, SourceText.TitleSimilarity("de la", "de la"));
    }
}
