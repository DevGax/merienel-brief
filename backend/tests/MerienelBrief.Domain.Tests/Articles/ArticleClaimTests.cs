using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Catalog;
using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Domain.Topics;

namespace MerienelBrief.Domain.Tests.Articles;

public sealed class ArticleClaimTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    private static EditorialReview Move(Article article, ArticleStatus to, ReviewAction action) =>
        ArticleWorkflow.Transition(article, to, action, null, "nota", Now, Guid.CreateVersion7());

    [Fact]
    public void A_claim_backed_by_a_passage_is_supported_and_keeps_its_evidence()
    {
        var article = ArticleWorkflowTests.NewArticle();
        var claim = article.AddClaim(Guid.CreateVersion7(), "La piedra se descubrió en 1799.", ClaimImportance.Key);
        var item = Guid.CreateVersion7();

        claim.RecordVerification(ClaimSupport.Supported, [(item, "descubierta en 1799", "chars 10-29"), (item, "otra", "chars 0-4")]);

        Assert.Equal(1, claim.Position);
        Assert.True(claim.IsBacked);
        var evidence = Assert.Single(claim.Evidence);
        Assert.Equal((item, "descubierta en 1799"), (evidence.SourceItemId, evidence.QuoteSnippet));
    }

    [Fact]
    public void Supported_without_any_passage_counts_as_unsupported()
    {
        var claim = ArticleWorkflowTests.NewArticle().AddClaim(Guid.CreateVersion7(), "Dato sin cita.", ClaimImportance.Key);

        claim.RecordVerification(ClaimSupport.Supported, []);

        Assert.Equal(ClaimSupport.Unsupported, claim.Support);
        Assert.False(claim.IsBacked);
    }

    [Fact]
    public void Quotes_are_capped_and_licence_restricted_quotes_are_not_stored()
    {
        var claim = ArticleWorkflowTests.NewArticle().AddClaim(Guid.CreateVersion7(), "Dato.", ClaimImportance.Supporting);

        claim.RecordVerification(ClaimSupport.Partial, [(Guid.CreateVersion7(), new string('x', 500), "chars 0-500"), (Guid.CreateVersion7(), null, "chars 3-9")]);

        Assert.Equal(ClaimEvidence.QuoteMaxLength, claim.Evidence[0].QuoteSnippet!.Length);
        Assert.Null(claim.Evidence[1].QuoteSnippet);
        Assert.Throws<DomainException>(() => claim.RecordVerification(ClaimSupport.Pending, []));
    }

    [Fact]
    public void An_article_with_an_unbacked_key_claim_cannot_be_approved()
    {
        var article = ArticleWorkflowTests.NewArticle();
        article.AddClaim(Guid.CreateVersion7(), "Clave sin verificar.", ClaimImportance.Key);
        Move(article, ArticleStatus.Processing, ReviewAction.Process);
        Move(article, ArticleStatus.PendingReview, ReviewAction.SubmitForReview);

        var ex = Assert.Throws<DomainException>(() => Move(article, ArticleStatus.Approved, ReviewAction.Approve));

        Assert.Equal("unbacked-key-claims", ex.Code);
        Assert.Equal(ArticleStatus.PendingReview, article.Status);
    }

    [Fact]
    public void Generated_articles_come_from_exactly_one_story_or_topic()
    {
        var article = ArticleWorkflowTests.NewArticle();

        Assert.Throws<DomainException>(() => article.RecordGeneration(null, null, "v1", false));
        Assert.Throws<DomainException>(() => article.RecordGeneration(Guid.CreateVersion7(), Guid.CreateVersion7(), "v1", false));
        article.RecordGeneration(Guid.CreateVersion7(), null, "facts@1;draft@2", true);

        Assert.True(article.IsSensitive);
        Assert.Equal("facts@1;draft@2", article.PromptVersion);
    }

    [Theory]
    [InlineData("¿Qué es la Piedra de Rosetta? Una guía", "abc123", "que-es-la-piedra-de-rosetta-una-guia-abc123")]
    [InlineData("Ñandúes y pingüinos: 3 récords", "x1", "nandues-y-pinguinos-3-records-x1")]
    [InlineData("¡¡!!", "solo", "solo")]
    public void Slugs_from_headlines_are_ascii_and_end_with_the_suffix(string headline, string suffix, string expected)
    {
        Assert.Equal(expected, Slug.FromText(headline, suffix));
    }

    [Fact]
    public void Long_headlines_are_cut_on_a_whole_word()
    {
        var slug = Slug.FromText(string.Join(' ', Enumerable.Repeat("palabra", 30)), "12345678");

        Assert.True(slug.Length <= Slug.MaxLength);
        Assert.EndsWith("-palabra-12345678", slug, StringComparison.Ordinal);
    }
}

public sealed class TriageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    private static TopicBacklogItem Ephemeris(int month = 12, int day = 16) =>
        TopicBacklogItem.ProposeEphemeris(Guid.CreateVersion7(), "Nace Beethoven", month, day, 1770, ["https://www.wikidata.org/wiki/Q255"], null, null);

    [Fact]
    public void A_suitable_verdict_accepts_the_topic_and_clamps_relevance()
    {
        var topic = Ephemeris();
        var category = Guid.CreateVersion7();

        topic.RecordTriage(new TriageVerdict(category, 1.7, true, false, "Muy interesante", "triage@abc"));

        Assert.Equal((TopicStatus.Accepted, 1.0, category, "triage@abc"), (topic.Status, topic.Relevance!.Value, topic.CategoryId!.Value, topic.TriagePromptVersion));
        Assert.Throws<Common.DomainException>(() => topic.RecordTriage(new TriageVerdict(null, 0.5, true, false, "otra vez", "v")));
    }

    [Fact]
    public void Next_anniversary_handles_year_change_and_leap_days()
    {
        Assert.Equal(new DateOnly(2026, 12, 16), Ephemeris().NextAnniversary(new DateOnly(2026, 12, 16)));
        Assert.Equal(new DateOnly(2027, 1, 2), Ephemeris(1, 2).NextAnniversary(new DateOnly(2026, 12, 16)));
        Assert.Equal(new DateOnly(2028, 2, 29), Ephemeris(2, 29).NextAnniversary(new DateOnly(2026, 12, 16)));
    }

    [Fact]
    public void A_story_is_selected_or_discarded_and_cannot_be_triaged_once_used()
    {
        var source = ContentSource.Create(Guid.CreateVersion7(), "Fuente", SourceConnector.Feed, "https://f.test/rss", "https://f.test", "es", UsageMode.SummaryOnly, 1, null, 60);
        var item = SourceItem.Create(Guid.CreateVersion7(), source, "1", "https://f.test/1", "Titular", "Resumen", null, Now, null, Now);
        var cluster = StoryCluster.StartWith(Guid.CreateVersion7(), item, null, Now);

        cluster.RecordTriage(new TriageVerdict(null, 0.2, false, true, "Trivial", "triage@abc"), Now);
        Assert.Equal((TriageStatus.Discarded, true), (cluster.TriageStatus, cluster.Sensitive));

        cluster.RecordTriage(new TriageVerdict(null, 0.9, true, false, "Bien", "triage@def"), Now);
        cluster.MarkUsed();
        Assert.Equal(TriageStatus.Used, cluster.TriageStatus);
        Assert.Throws<Common.DomainException>(() => cluster.RecordTriage(new TriageVerdict(null, 0.9, true, false, "x", "v"), Now));
    }
}
