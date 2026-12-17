using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Application.Admin;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests.Editorial;

/// <summary>Mesa de revisión: cola, detalle, decisiones con las puertas de publicación, edición y verificación humana.</summary>
[Collection(PipelineCollection.Name)]
public sealed class EditorialReviewTests(PipelineApiFactory factory) : IAsyncLifetime
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    public async ValueTask InitializeAsync() => await factory.ResetPipelineAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<T> Read<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        Assert.True(expected == response.StatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private static async Task<string> ProblemCode(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return problem.GetProperty("type").GetString()!.Split('/')[^1];
    }

    [Theory]
    [InlineData("GET", "/api/v1/admin/articles")]
    [InlineData("GET", "/api/v1/admin/editions")]
    [InlineData("GET", "/api/v1/admin/overview")]
    [InlineData("GET", "/api/v1/admin/ai/status")]
    [InlineData("GET", "/api/v1/admin/settings")]
    [InlineData("GET", "/api/v1/admin/users")]
    public async Task Readers_cannot_use_the_editorial_desk(string method, string path)
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Reader);

        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/admin/settings")]
    [InlineData("/api/v1/admin/users")]
    public async Task Editors_cannot_touch_settings_or_users(string path)
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path, Ct)).StatusCode);
    }

    [Fact]
    public async Task The_queue_lists_pending_articles_with_their_unbacked_claims()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var backed = await factory.SeedArticleAsync(ArticleStatus.PendingReview);
        var unbacked = await factory.SeedArticleAsync(ArticleStatus.PendingReview, backed: false);
        await factory.SeedArticleAsync(ArticleStatus.Approved);

        var page = await Read<AdminArticlePage>(await client.GetAsync("/api/v1/admin/articles?status=pendingReview", Ct));

        Assert.Equal([backed.ArticleId, unbacked.ArticleId], page.Items.Select(i => i.Id).Order());
        Assert.Equal(1, page.Items.Single(i => i.Id == unbacked.ArticleId).UnbackedKeyClaims);
        Assert.Equal(0, page.Items.Single(i => i.Id == backed.ArticleId).UnbackedKeyClaims);
    }

    [Fact]
    public async Task The_queue_pages_with_a_cursor()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        for (var i = 0; i < 3; i++)
        {
            await factory.SeedArticleAsync(ArticleStatus.PendingReview);
            factory.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        var first = await Read<AdminArticlePage>(await client.GetAsync("/api/v1/admin/articles?limit=2", Ct));
        var second = await Read<AdminArticlePage>(await client.GetAsync($"/api/v1/admin/articles?limit=2&cursor={first.NextCursor}", Ct));

        Assert.Equal(2, first.Items.Count);
        Assert.NotNull(first.NextCursor);
        Assert.Single(second.Items);
        Assert.Null(second.NextCursor);
        Assert.Empty(first.Items.Select(i => i.Id).Intersect(second.Items.Select(i => i.Id)));
    }

    [Fact]
    public async Task The_detail_shows_sources_with_excerpt_claims_and_allowed_decisions()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var seeded = await factory.SeedArticleAsync(ArticleStatus.PendingReview, backed: false);

        var detail = await Read<AdminArticleDetail>(await client.GetAsync($"/api/v1/admin/articles/{seeded.ArticleId}", Ct));

        Assert.Equal(EditorialSeed.Excerpt, Assert.Single(detail.Sources).Excerpt);
        Assert.False(Assert.Single(detail.Claims).IsBacked);
        Assert.Contains(detail.Blockers, b => b.Contains("sin respaldo", StringComparison.Ordinal));
        Assert.Equal([ReviewDecision.Approve, ReviewDecision.Reject], detail.AllowedDecisions);
        Assert.True(detail.CanEdit);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/admin/articles/{Guid.CreateVersion7()}", Ct)).StatusCode);
    }

    [Fact]
    public async Task An_article_with_an_unbacked_key_claim_cannot_be_approved_until_an_editor_verifies_it()
    {
        var (client, editorId) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var seeded = await factory.SeedArticleAsync(ArticleStatus.PendingReview, backed: false);
        var approve = new ReviewArticleRequest(ReviewDecision.Approve, null);

        var blocked = await client.PostAsJsonAsync($"/api/v1/admin/articles/{seeded.ArticleId}/review", approve, Json, Ct);
        Assert.Equal("unbacked-key-claims", await ProblemCode(blocked, HttpStatusCode.UnprocessableEntity));

        var wrongQuote = await client.PostAsJsonAsync(
            $"/api/v1/admin/articles/{seeded.ArticleId}/claims/{seeded.ClaimId}/verify",
            new VerifyClaimRequest(ClaimSupport.Supported, seeded.SourceItemId, "una cita que no está", "Comprobado en la fuente"), Json, Ct);
        Assert.Equal("quote-not-found", await ProblemCode(wrongQuote, HttpStatusCode.UnprocessableEntity));

        var foreignSource = await client.PostAsJsonAsync(
            $"/api/v1/admin/articles/{seeded.ArticleId}/claims/{seeded.ClaimId}/verify",
            new VerifyClaimRequest(ClaimSupport.Supported, Guid.CreateVersion7(), null, "Comprobado"), Json, Ct);
        Assert.Equal("source-not-in-article", await ProblemCode(foreignSource, HttpStatusCode.UnprocessableEntity));

        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var verified = await Read<AdminArticleDetail>(await client.PostAsJsonAsync(
            $"/api/v1/admin/articles/{seeded.ArticleId}/claims/{seeded.ClaimId}/verify",
            new VerifyClaimRequest(ClaimSupport.Supported, seeded.SourceItemId, "167   arcos", "Comprobado en el extracto"), Json, Ct));
        Assert.True(Assert.Single(verified.Claims).IsBacked);
        Assert.Empty(verified.Blockers);

        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var approved = await Read<AdminArticleDetail>(await client.PostAsJsonAsync($"/api/v1/admin/articles/{seeded.ArticleId}/review", approve, Json, Ct));

        Assert.Equal(ArticleStatus.Approved, approved.Status);
        Assert.Equal([ReviewAction.Edit, ReviewAction.Approve], approved.Reviews.TakeLast(2).Select(r => r.Action));
        Assert.Equal(editorId, approved.Reviews[^1].ReviewerId);
        await factory.WithDbAsync(async db =>
        {
            var trail = await db.AuditLogs.Where(a => a.EntityId == seeded.ArticleId.ToString()).OrderBy(a => a.Id).Select(a => a.Action).ToListAsync();
            Assert.Equal(["article.claim-verified", "article.approve"], trail);
        });
    }

    [Fact]
    public async Task Rejecting_needs_a_note_and_an_impossible_decision_is_refused()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var seeded = await factory.SeedArticleAsync(ArticleStatus.PendingReview);
        var url = $"/api/v1/admin/articles/{seeded.ArticleId}/review";

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url, new ReviewArticleRequest(ReviewDecision.Reject, " "), Json, Ct)).StatusCode);
        Assert.Equal("invalid-transition", await ProblemCode(
            await client.PostAsJsonAsync(url, new ReviewArticleRequest(ReviewDecision.ReturnToReview, null), Json, Ct), HttpStatusCode.UnprocessableEntity));

        var rejected = await Read<AdminArticleDetail>(await client.PostAsJsonAsync(url, new ReviewArticleRequest(ReviewDecision.Reject, "Enfoque engañoso"), Json, Ct));

        Assert.Equal(ArticleStatus.Rejected, rejected.Status);
        Assert.Equal("Enfoque engañoso", rejected.Reviews[^1].Notes);
        Assert.Equal([ReviewDecision.Archive], rejected.AllowedDecisions);
    }

    [Fact]
    public async Task An_editor_corrects_the_text_and_the_change_is_audited_with_before_and_after()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var seeded = await factory.SeedArticleAsync(ArticleStatus.PendingReview, words: 200);
        var body = string.Join(' ', Enumerable.Repeat("texto", 600));

        var edited = await Read<AdminArticleDetail>(await client.PutAsJsonAsync(
            $"/api/v1/admin/articles/{seeded.ArticleId}",
            new EditArticleRequest("Titular corregido", "Subtítulo", "Resumen corregido", body, "Contexto", ["Dato 1", "Dato 2"], "Afino el titular"), Json, Ct));

        Assert.Equal("Titular corregido", edited.Headline);
        Assert.Equal(["Dato 1", "Dato 2"], edited.KeyFacts);
        Assert.Equal(182, edited.ReadingTimeSeconds); // 604 palabras a 200 por minuto.
        Assert.Equal(ReviewAction.Edit, edited.Reviews[^1].Action);
        await factory.WithDbAsync(async db =>
        {
            var log = await db.AuditLogs.SingleAsync(a => a.EntityId == seeded.ArticleId.ToString() && a.Action == "article.edit");
            Assert.Contains("El acueducto que no necesita argamasa", log.Before, StringComparison.Ordinal);
            Assert.Contains("Titular corregido", log.After, StringComparison.Ordinal);
        });

        var invalid = await client.PutAsJsonAsync(
            $"/api/v1/admin/articles/{seeded.ArticleId}",
            new EditArticleRequest("", "", "", "", null, [], null), Json, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task An_approved_article_in_a_prepared_edition_cannot_go_back_to_review()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var ids = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add((await factory.SeedArticleAsync(ArticleStatus.Approved, categoryId: await factory.NewCategoryIdAsync(i))).ArticleId);
        }

        var today = await factory.TodayAsync();
        var prepared = await Read<AdminPreparationDto>(await client.PostAsync($"/api/v1/admin/editions/{today:yyyy-MM-dd}/prepare", null, Ct));
        Assert.Equal(EditionKind.Reduced, prepared.Result.Kind);

        var back = await client.PostAsJsonAsync($"/api/v1/admin/articles/{ids[0]}/review", new ReviewArticleRequest(ReviewDecision.ReturnToReview, null), Json, Ct);

        Assert.Equal("article-in-edition", await ProblemCode(back, HttpStatusCode.UnprocessableEntity));
    }
}
