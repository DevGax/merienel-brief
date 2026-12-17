using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Editions;

namespace MerienelBrief.Domain.Tests.Editions;

public sealed class EditionComposerTests
{
    private static readonly DateOnly Date = new(2026, 12, 17);
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 20, 0, 0, TimeSpan.Zero);
    private static readonly CompositionRules Rules = new();

    private static EditionCandidate Candidate(
        ArticleKind kind = ArticleKind.Explainer,
        Guid? category = null,
        int seconds = 150,
        decimal? quality = 0.8m,
        double hoursAgo = 10,
        DateOnly? anniversary = null,
        string headline = "Pieza") =>
        new(Guid.CreateVersion7(), headline, kind, category ?? Guid.CreateVersion7(), seconds, quality, Now.AddHours(-hoursAgo), anniversary);

    [Fact]
    public void Enough_candidates_make_a_full_edition_with_a_single_lead()
    {
        var candidates = Enumerable.Range(0, 8).Select(_ => Candidate()).ToList();

        var plan = EditionComposer.Compose(Date, Now, candidates, Rules);

        Assert.Equal(EditionKind.Full, plan.Kind);
        Assert.Equal(4, plan.Pieces.Count); // 4 × 150 s = 600; una quinta (750 s) supera los 720 s.
        Assert.Equal(EditionSlot.Lead, plan.Pieces[0].Slot);
        Assert.Single(plan.Pieces, p => p.Slot == EditionSlot.Lead);
        Assert.True(plan.TotalSeconds <= Rules.MaxTotalSeconds);
        Assert.Equal(candidates.Count - plan.Pieces.Count, plan.Excluded.Count);
        Assert.All(plan.Excluded, e => Assert.False(string.IsNullOrWhiteSpace(e.Reason)));
    }

    [Fact]
    public void Three_candidates_make_a_reduced_edition_and_two_make_none()
    {
        var reduced = EditionComposer.Compose(Date, Now, [Candidate(), Candidate(), Candidate()], Rules);
        var fallback = EditionComposer.Compose(Date, Now, [Candidate(), Candidate()], Rules);

        Assert.Equal(EditionKind.Reduced, reduced.Kind);
        Assert.Null(fallback.Kind);
    }

    [Fact]
    public void The_ephemeris_of_the_day_leads_and_past_or_future_ones_do_not_enter()
    {
        var today = Candidate(ArticleKind.Explainer, anniversary: Date, quality: 0.6m, headline: "Hoy");
        var past = Candidate(ArticleKind.Explainer, anniversary: Date.AddDays(-1), headline: "Ayer");
        var future = Candidate(ArticleKind.Explainer, anniversary: Date.AddDays(3), headline: "Dentro de tres días");
        var others = Enumerable.Range(0, 4).Select(_ => Candidate(quality: 0.95m)).ToList();

        var plan = EditionComposer.Compose(Date, Now, [past, future, .. others, today], Rules);

        Assert.Equal(today.ArticleId, plan.Pieces[0].ArticleId);
        Assert.Contains(plan.Expired, e => e.ArticleId == past.ArticleId);
        Assert.Contains(plan.Excluded, e => e.ArticleId == future.ArticleId);
        Assert.DoesNotContain(plan.Pieces, p => p.ArticleId == past.ArticleId || p.ArticleId == future.ArticleId);
    }

    [Fact]
    public void Stale_news_expires_and_news_is_capped()
    {
        var stale = Candidate(ArticleKind.News, hoursAgo: 60);
        var fresh = Enumerable.Range(0, 3).Select(_ => Candidate(ArticleKind.News, seconds: 100)).ToList();

        var plan = EditionComposer.Compose(Date, Now, [stale, .. fresh, Candidate(), Candidate()], Rules);

        Assert.Contains(plan.Expired, e => e.ArticleId == stale.ArticleId);
        Assert.Equal(Rules.MaxNews, plan.Pieces.Count(p => fresh.Any(f => f.ArticleId == p.ArticleId)));
    }

    [Fact]
    public void No_more_than_two_pieces_per_category()
    {
        var history = Guid.CreateVersion7();
        var candidates = Enumerable.Range(0, 5).Select(_ => Candidate(category: history, seconds: 100)).Append(Candidate(seconds: 100)).ToList();

        var plan = EditionComposer.Compose(Date, Now, candidates, Rules);

        Assert.Equal(Rules.MaxPerCategory, plan.Pieces.Count(p => candidates.Single(c => c.ArticleId == p.ArticleId).CategoryId == history));
    }

    [Fact]
    public void The_educational_reserve_comes_out_in_order_of_arrival_at_equal_quality()
    {
        var oldest = Candidate(hoursAgo: 300, seconds: 100);
        var newest = Candidate(hoursAgo: 1, seconds: 100);
        var middle = Enumerable.Range(0, 5).Select(i => Candidate(hoursAgo: 100 - i, seconds: 100)).ToList();

        var plan = EditionComposer.Compose(Date, Now, [newest, .. middle, oldest], Rules);

        Assert.Equal(oldest.ArticleId, plan.Pieces[0].ArticleId);
        Assert.DoesNotContain(plan.Pieces, p => p.ArticleId == newest.ArticleId);
    }

    [Fact]
    public void The_composition_is_deterministic()
    {
        var candidates = Enumerable.Range(0, 9).Select(i => Candidate(i % 3 == 0 ? ArticleKind.News : ArticleKind.Explainer, seconds: 90 + i)).ToList();

        var a = EditionComposer.Compose(Date, Now, candidates, Rules);
        var b = EditionComposer.Compose(Date, Now, candidates.AsEnumerable().Reverse(), Rules);

        Assert.Equal(a.Pieces.Select(p => p.ArticleId), b.Pieces.Select(p => p.ArticleId));
    }

    [Theory]
    [InlineData(5, 3, 6)]   // reducida por encima del mínimo
    [InlineData(4, 3, 3)]   // máximo por debajo del mínimo
    [InlineData(4, 3, 11)]  // más del máximo absoluto
    public void Incoherent_rules_are_rejected(int min, int minReduced, int max)
    {
        var rules = new CompositionRules(MinPieces: min, MinReducedPieces: minReduced, MaxPieces: max);
        if (minReduced > min || max < min || max > CompositionRules.AbsoluteMaxPieces)
        {
            Assert.NotEmpty(rules.Problems());
            Assert.Equal("invalid-composition-rules", Assert.Throws<DomainException>(rules.EnsureValid).Code);
        }
        else
        {
            Assert.Empty(rules.Problems());
        }
    }

    [Fact]
    public void The_default_rules_are_valid() => Assert.Empty(Rules.Problems());
}
