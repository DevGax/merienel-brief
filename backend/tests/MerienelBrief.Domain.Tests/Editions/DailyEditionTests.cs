using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Tests.Articles;

namespace MerienelBrief.Domain.Tests.Editions;

public sealed class DailyEditionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    private static Article Approved()
    {
        var article = ArticleWorkflowTests.NewArticle();
        foreach (var (to, action) in new[]
                 {
                     (ArticleStatus.Processing, ReviewAction.Process),
                     (ArticleStatus.PendingReview, ReviewAction.SubmitForReview),
                     (ArticleStatus.Approved, ReviewAction.Approve),
                 })
        {
            ArticleWorkflow.Transition(article, to, action, null, null, Now, Guid.CreateVersion7());
        }

        return article;
    }

    private static DailyEdition NewEdition() =>
        DailyEdition.CreateDraft(Guid.CreateVersion7(), new DateOnly(2026, 12, 15), 1, EditionKind.Full, "Edición", null);

    [Fact]
    public void An_edition_is_composed_in_order_and_published()
    {
        var edition = NewEdition();
        edition.AddArticle(Approved(), EditionSlot.Lead);
        edition.AddArticle(Approved(), EditionSlot.Explainer);

        edition.MarkReady();
        edition.Publish(Now);

        Assert.Equal(EditionStatus.Published, edition.Status);
        Assert.Equal([1, 2], edition.Articles.Select(a => a.Position));
    }

    [Fact]
    public void Only_approved_non_sample_articles_enter_an_edition()
    {
        var edition = NewEdition();

        Assert.Equal("article_not_eligible", Assert.Throws<DomainException>(() =>
            edition.AddArticle(ArticleWorkflowTests.NewArticle(), EditionSlot.Explainer)).Code);
    }

    [Fact]
    public void An_edition_has_one_lead_and_no_duplicates()
    {
        var edition = NewEdition();
        var article = Approved();
        edition.AddArticle(article, EditionSlot.Lead);

        Assert.Equal("duplicate_article", Assert.Throws<DomainException>(() => edition.AddArticle(article, EditionSlot.News)).Code);
        Assert.Equal("duplicate_lead", Assert.Throws<DomainException>(() => edition.AddArticle(Approved(), EditionSlot.Lead)).Code);
    }

    [Fact]
    public void An_empty_edition_cannot_be_published()
    {
        var edition = NewEdition();

        Assert.Equal("empty_edition", Assert.Throws<DomainException>(edition.MarkReady).Code);
        Assert.Equal("invalid-transition", Assert.Throws<DomainException>(() => edition.Publish(Now)).Code);
    }

    [Fact]
    public void A_ready_edition_can_be_recomposed_but_a_published_one_cannot()
    {
        var edition = NewEdition();
        edition.AddArticle(Approved(), EditionSlot.Lead);
        edition.RecordRationale("{}");
        edition.MarkReady();

        edition.ResetComposition(EditionKind.Reduced, "Nota");

        Assert.Empty(edition.Articles);
        Assert.Equal(EditionStatus.Draft, edition.Status);
        Assert.Equal(EditionKind.Reduced, edition.Kind);
        Assert.Null(edition.SelectionRationale);

        edition.AddArticle(Approved(), EditionSlot.Lead);
        edition.MarkReady();
        edition.Publish(Now);
        Assert.Equal("edition_locked", Assert.Throws<DomainException>(() => edition.ResetComposition(EditionKind.Full, null)).Code);
    }
}
