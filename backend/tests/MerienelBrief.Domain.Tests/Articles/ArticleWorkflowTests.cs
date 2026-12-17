using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Tests.Articles;

public sealed class ArticleWorkflowTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    internal static Article NewArticle(ArticleKind kind = ArticleKind.Explainer, bool withSource = true, bool isSample = false)
    {
        var article = Article.Create(
            Guid.CreateVersion7(), "la-piedra-de-rosetta", kind, Guid.CreateVersion7(), "La piedra de Rosetta", "Subtítulo",
            "Resumen", "Primer párrafo.\n\nSegundo párrafo.", null, ["Un dato clave."], isSample);
        if (withSource)
        {
            article.AddSource(Guid.CreateVersion7(), SourceRole.Primary, "British Museum", "Rosetta Stone", "https://www.britishmuseum.org/collection/object/Y_EA24", Now);
        }

        return article;
    }

    private static EditorialReview Move(Article article, ArticleStatus to, ReviewAction action) =>
        ArticleWorkflow.Transition(article, to, action, null, "nota", Now, Guid.CreateVersion7());

    [Fact]
    public void The_happy_path_reaches_published_and_records_every_step()
    {
        var article = NewArticle();

        var reviews = new[]
        {
            Move(article, ArticleStatus.Processing, ReviewAction.Process),
            Move(article, ArticleStatus.PendingReview, ReviewAction.SubmitForReview),
            Move(article, ArticleStatus.Approved, ReviewAction.Approve),
            Move(article, ArticleStatus.Published, ReviewAction.Publish),
        };

        Assert.Equal(ArticleStatus.Published, article.Status);
        Assert.Equal(Now, article.PublishedAt);
        Assert.Equal([ArticleStatus.Discovered, ArticleStatus.Processing, ArticleStatus.PendingReview, ArticleStatus.Approved], reviews.Select(r => r.FromStatus));
        Assert.All(reviews, r => Assert.Equal(article.Id, r.ArticleId));
    }

    [Fact]
    public void A_transition_outside_the_table_is_rejected()
    {
        var article = NewArticle();

        var ex = Assert.Throws<DomainException>(() => Move(article, ArticleStatus.Published, ReviewAction.Publish));

        Assert.Equal("invalid-transition", ex.Code);
        Assert.Equal(ArticleStatus.Discovered, article.Status);
    }

    [Fact]
    public void An_article_without_sources_cannot_be_approved()
    {
        var article = NewArticle(withSource: false);
        Move(article, ArticleStatus.Processing, ReviewAction.Process);
        Move(article, ArticleStatus.PendingReview, ReviewAction.SubmitForReview);

        var ex = Assert.Throws<DomainException>(() => Move(article, ArticleStatus.Approved, ReviewAction.Approve));

        Assert.Equal("missing-sources", ex.Code);
        Assert.Equal(ArticleStatus.PendingReview, article.Status);
    }

    [Fact]
    public void A_news_piece_needs_a_primary_source()
    {
        var article = Article.Create(
            Guid.CreateVersion7(), "noticia", ArticleKind.News, Guid.CreateVersion7(), "Titular", "", "Resumen", "Cuerpo.", null, ["Dato."]);
        article.AddSource(Guid.CreateVersion7(), SourceRole.Background, "Medio", "Título", "https://example.org/a", Now);
        Move(article, ArticleStatus.Processing, ReviewAction.Process);
        Move(article, ArticleStatus.PendingReview, ReviewAction.SubmitForReview);

        var ex = Assert.Throws<DomainException>(() => Move(article, ArticleStatus.Approved, ReviewAction.Approve));

        Assert.Equal("missing-primary-source", ex.Code);
    }

    [Fact]
    public void Sample_content_is_never_approved()
    {
        var article = NewArticle(isSample: true);
        Move(article, ArticleStatus.Processing, ReviewAction.Process);
        Move(article, ArticleStatus.PendingReview, ReviewAction.SubmitForReview);

        var ex = Assert.Throws<DomainException>(() => Move(article, ArticleStatus.Approved, ReviewAction.Approve));

        Assert.Equal("sample-not-publishable", ex.Code);
    }

    [Fact]
    public void Sources_must_be_https_and_unique()
    {
        var article = NewArticle(withSource: false);

        Assert.Equal("invalid_source_url", Assert.Throws<DomainException>(() =>
            article.AddSource(Guid.CreateVersion7(), SourceRole.Primary, "M", "T", "http://example.org", Now)).Code);
        article.AddSource(Guid.CreateVersion7(), SourceRole.Primary, "M", "T", "https://example.org/x", Now);
        Assert.Equal("duplicate_source", Assert.Throws<DomainException>(() =>
            article.AddSource(Guid.CreateVersion7(), SourceRole.Primary, "M", "T", "https://example.org/x", Now)).Code);
    }

    [Fact]
    public void Reading_time_is_estimated_from_the_words_of_the_whole_piece()
    {
        var article = NewArticle();
        var words = string.Join(' ', Enumerable.Repeat("palabra", 400));

        article.AddSection(Guid.CreateVersion7(), "Ladillo", words);

        Assert.InRange(article.ReadingTimeSeconds, 120, 130);
    }

    [Fact]
    public void Questions_validate_their_options()
    {
        var article = NewArticle();

        Assert.Throws<DomainException>(() => article.AddQuestion(Guid.CreateVersion7(), "¿?", ["Sí"], 0, "Porque."));
        Assert.Throws<DomainException>(() => article.AddQuestion(Guid.CreateVersion7(), "¿?", ["Sí", "sí"], 0, "Porque."));
        Assert.Throws<DomainException>(() => article.AddQuestion(Guid.CreateVersion7(), "¿?", ["Sí", "No"], 2, "Porque."));
        article.AddQuestion(Guid.CreateVersion7(), "¿?", ["Sí", "No"], 1, "Porque.");
        Assert.Single(article.Questions);
    }

    [Fact]
    public void An_editor_can_correct_an_article_in_review_and_it_is_recorded()
    {
        var article = NewArticle();
        Move(article, ArticleStatus.Processing, ReviewAction.Process);
        Move(article, ArticleStatus.PendingReview, ReviewAction.SubmitForReview);
        var editor = Guid.CreateVersion7();

        var review = ArticleWorkflow.RecordEdit(article, editor, "Titular más preciso", Now, Guid.CreateVersion7());
        article.Edit("La piedra de Rosetta, descifrada", "Sub", "Resumen nuevo", string.Join(' ', Enumerable.Repeat("palabra", 400)), null, ["Dato 1", "Dato 2"]);

        Assert.Equal(ReviewAction.Edit, review.Action);
        Assert.Equal(ArticleStatus.PendingReview, review.FromStatus);
        Assert.Equal(ArticleStatus.PendingReview, review.ToStatus);
        Assert.Equal(editor, review.ReviewerId);
        Assert.Equal("La piedra de Rosetta, descifrada", article.Headline);
        Assert.Equal(["Dato 1", "Dato 2"], article.KeyFacts);
        Assert.True(article.ReadingTimeSeconds > 60);
    }

    [Fact]
    public void A_published_article_cannot_be_edited()
    {
        var article = NewArticle();
        Move(article, ArticleStatus.Processing, ReviewAction.Process);
        Move(article, ArticleStatus.PendingReview, ReviewAction.SubmitForReview);
        Move(article, ArticleStatus.Approved, ReviewAction.Approve);
        Move(article, ArticleStatus.Published, ReviewAction.Publish);

        var ex = Assert.Throws<DomainException>(() => ArticleWorkflow.RecordEdit(article, Guid.CreateVersion7(), null, Now, Guid.CreateVersion7()));

        Assert.Equal("article_locked", ex.Code);
    }

    [Fact]
    public void An_edit_needs_between_one_and_five_key_facts()
    {
        var article = NewArticle();

        var ex = Assert.Throws<DomainException>(() => article.Edit("T", "S", "R", "Cuerpo", null, []));

        Assert.Equal("invalid_key_facts", ex.Code);
    }
}
