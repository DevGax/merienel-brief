using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Quality;

namespace MerienelBrief.Domain.Tests.Quality;

public sealed class QualityScoringTests
{
    private static readonly AiEditorialScores GoodAi = new(0.95, 0.9, 0.95, 0.95, 0.95);

    private static QualityInputs Good(ArticleKind kind = ArticleKind.Explainer) => new(
        kind,
        ReadingTimeSeconds: 200,
        Sensitive: false,
        Claims: [(ClaimImportance.Key, ClaimSupport.Supported), (ClaimImportance.Key, ClaimSupport.Supported), (ClaimImportance.Supporting, ClaimSupport.Unsupported)],
        SourceCount: 2,
        IndependentPublishers: 2,
        BestReliabilityTier: 1,
        HasPrimarySource: true,
        Ai: GoodAi,
        Legibility: 0.9,
        LongestLiteralRunChars: 0,
        LiteralShare: 0,
        MaxSimilarityToRecent: 0.1);

    [Fact]
    public void A_strong_article_scores_above_the_approval_threshold_but_still_goes_to_review_while_calibrating()
    {
        var outcome = QualityScoring.Evaluate(Good(), new QualityThresholds());

        Assert.True(outcome.Score >= 0.85m, $"puntuación {outcome.Score}");
        Assert.Equal(QualityDecision.NeedsReview, outcome.Decision);
        Assert.Contains(outcome.Reasons, r => r.Contains("Calibración", StringComparison.Ordinal));
    }

    [Fact]
    public void With_auto_approval_on_a_strong_article_is_auto_publishable()
    {
        var outcome = QualityScoring.Evaluate(Good(), new QualityThresholds(AutoApprove: true));

        Assert.Equal(QualityDecision.AutoPublishable, outcome.Decision);
        Assert.Empty(outcome.Reasons);
    }

    [Fact]
    public void The_weights_add_up_to_one()
    {
        Assert.Equal(1.0, QualityScoring.Weights.Values.Sum(), 10);
    }

    [Fact]
    public void Without_sources_the_article_is_rejected_whatever_the_score()
    {
        var outcome = QualityScoring.Evaluate(Good() with { SourceCount = 0, BestReliabilityTier = null, HasPrimarySource = false }, new QualityThresholds(AutoApprove: true));

        Assert.Equal(QualityDecision.Reject, outcome.Decision);
        Assert.Contains("Sin fuentes trazables.", outcome.Reasons);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 3)]
    public void News_without_a_primary_A_or_B_source_is_rejected(bool hasPrimary, int tier)
    {
        var outcome = QualityScoring.Evaluate(Good(ArticleKind.News) with { HasPrimarySource = hasPrimary, BestReliabilityTier = tier }, new QualityThresholds(AutoApprove: true));

        Assert.Equal(QualityDecision.Reject, outcome.Decision);
    }

    [Fact]
    public void A_near_duplicate_of_a_recent_piece_is_rejected()
    {
        var outcome = QualityScoring.Evaluate(Good() with { MaxSimilarityToRecent = 0.8 }, new QualityThresholds(AutoApprove: true));

        Assert.Equal(QualityDecision.Reject, outcome.Decision);
    }

    [Theory]
    [InlineData(ClaimSupport.Unsupported)]
    [InlineData(ClaimSupport.Contradicted)]
    [InlineData(ClaimSupport.Pending)]
    public void An_unbacked_key_claim_sends_it_to_review_even_with_auto_approval(ClaimSupport support)
    {
        var inputs = Good() with { Claims = [(ClaimImportance.Key, ClaimSupport.Supported), (ClaimImportance.Key, support)] };

        var outcome = QualityScoring.Evaluate(inputs, new QualityThresholds(AutoApprove: true));

        Assert.Equal(QualityDecision.NeedsReview, outcome.Decision);
        Assert.Contains(outcome.Reasons, r => r.Contains("sin respaldo", StringComparison.Ordinal));
    }

    [Fact]
    public void Sensitive_topics_length_out_of_range_literal_copy_and_missing_ai_go_to_review()
    {
        var thresholds = new QualityThresholds(AutoApprove: true);

        Assert.Equal(QualityDecision.NeedsReview, QualityScoring.Evaluate(Good() with { Sensitive = true }, thresholds).Decision);
        Assert.Equal(QualityDecision.NeedsReview, QualityScoring.Evaluate(Good() with { ReadingTimeSeconds = 900 }, thresholds).Decision);
        Assert.Equal(QualityDecision.NeedsReview, QualityScoring.Evaluate(Good() with { LongestLiteralRunChars = 320 }, thresholds).Decision);
        Assert.Equal(QualityDecision.NeedsReview, QualityScoring.Evaluate(Good() with { LiteralShare = 0.2 }, thresholds).Decision);
        Assert.Equal(QualityDecision.NeedsReview, QualityScoring.Evaluate(Good() with { Ai = null }, thresholds).Decision);
    }

    [Fact]
    public void A_weak_article_below_the_reject_threshold_is_rejected()
    {
        var weak = Good() with { Ai = new AiEditorialScores(0.2, 0.2, 0.2, 0.2, 0.2), Legibility = 0.1, BestReliabilityTier = 3 };

        var outcome = QualityScoring.Evaluate(weak, new QualityThresholds());

        Assert.True(outcome.Score < 0.65m, $"puntuación {outcome.Score}");
        Assert.Equal(QualityDecision.Reject, outcome.Decision);
    }

    [Fact]
    public void A_middling_article_goes_to_review()
    {
        var middling = Good() with { Ai = new AiEditorialScores(0.7, 0.7, 0.7, 0.7, 0.7) };

        var outcome = QualityScoring.Evaluate(middling, new QualityThresholds(AutoApprove: true));

        Assert.InRange(outcome.Score, 0.65m, 0.8499m);
        Assert.Equal(QualityDecision.NeedsReview, outcome.Decision);
    }
}

public sealed class TextMetricsTests
{
    [Theory]
    [InlineData("casa", 2)]
    [InlineData("piedra", 2)]
    [InlineData("país", 2)]
    [InlineData("leer", 2)]
    [InlineData("océano", 4)]
    [InlineData("murciélago", 4)]
    [InlineData("y", 1)]
    public void Syllables_follow_diphthongs_and_hiatus(string word, int expected)
    {
        Assert.Equal(expected, TextMetrics.Syllables(word));
    }

    [Fact]
    public void Plain_short_sentences_read_easier_than_dense_long_ones()
    {
        const string easy = "El sol sale por el este. La luz llega en ocho minutos. Así empieza el día.";
        const string hard = "La caracterización termodinámica de las interacciones intermoleculares " +
            "condiciona significativamente la reproducibilidad experimental, independientemente de la metodología computacional considerada";

        Assert.True(TextMetrics.FernandezHuerta(easy) > TextMetrics.FernandezHuerta(hard));
        Assert.True(TextMetrics.Legibility(easy) > 0.8);
        Assert.Equal(0, TextMetrics.Legibility(hard));
        Assert.Equal(0, TextMetrics.FernandezHuerta(string.Empty));
    }

    [Fact]
    public void Literal_overlap_finds_copied_runs_and_ignores_paraphrase()
    {
        const string source = "El telescopio espacial observó por primera vez la atmósfera de un planeta rocoso situado a cuarenta años luz de la Tierra";
        const string copied = "Según la agencia, el telescopio espacial observó por primera vez la atmósfera de un planeta rocoso situado a cuarenta años luz.";
        const string paraphrased = "Un planeta rocoso a cuarenta años luz ha dejado ver su atmósfera gracias a un telescopio en el espacio.";

        var (longest, share) = TextMetrics.LiteralOverlap(copied, [source]);
        var (none, zero) = TextMetrics.LiteralOverlap(paraphrased, [source]);

        Assert.True(longest > 80, $"tramo {longest}");
        Assert.True(share > 0.7, $"fracción {share}");
        Assert.Equal((0, 0.0), (none, zero));
    }
}
