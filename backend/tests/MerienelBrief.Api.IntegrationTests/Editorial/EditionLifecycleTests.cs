using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Application.Admin;
using MerienelBrief.Application.Editions;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests.Editorial;

/// <summary>
/// Ciclo de las ediciones (criterios de M7): revisión → aprobación → preparación → publicación desde la mesa,
/// publicaciones simultáneas sin duplicados, y el fallback cuando no hay contenido suficiente.
/// </summary>
[Collection(PipelineCollection.Name)]
public sealed class EditionLifecycleTests(PipelineApiFactory factory) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = EditorialReviewTests.Json;

    public async ValueTask InitializeAsync() => await factory.ResetPipelineAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private static async Task<string> ProblemCode(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return problem.GetProperty("type").GetString()!.Split('/')[^1];
    }

    /// <summary><paramref name="count"/> aprobados de 120 s, repartidos en secciones distintas de dos en dos.</summary>
    private async Task<List<Guid>> ApprovedAsync(int count)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            ids.Add((await factory.SeedArticleAsync(ArticleStatus.Approved, categoryId: await factory.NewCategoryIdAsync(i / 2))).ArticleId);
        }

        return ids;
    }

    private Task<PublishOutcome> PublishDirectAsync(Guid editionId) =>
        factory.InScopeAsync(sp => sp.GetRequiredService<EditionPublisher>().PublishAsync(editionId, null, "Prueba", CancellationToken.None));

    private Task<PreparationResult> PrepareDirectAsync(DateOnly date) =>
        factory.InScopeAsync(sp => sp.GetRequiredService<EditionPreparationService>().PrepareAsync(date, false, null, CancellationToken.None));

    [Fact]
    public async Task An_editor_reviews_approves_prepares_and_publishes_todays_edition()
    {
        var (client, editorId) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var pending = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            pending.Add((await factory.SeedArticleAsync(ArticleStatus.PendingReview, categoryId: await factory.NewCategoryIdAsync(i))).ArticleId);
        }

        foreach (var id in pending)
        {
            await Read<AdminArticleDetail>(await client.PostAsJsonAsync($"/api/v1/admin/articles/{id}/review", new ReviewArticleRequest(ReviewDecision.Approve, null), Json, Ct));
        }

        var today = (await factory.TodayAsync()).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var before = await Read<AdminEditionDetail>(await client.GetAsync($"/api/v1/admin/editions/{today}", Ct));
        Assert.Null(before.Edition);
        Assert.Equal(4, before.Available.Count);
        Assert.True(before.CanPrepare);

        var prepared = await Read<AdminPreparationDto>(await client.PostAsync($"/api/v1/admin/editions/{today}/prepare", null, Ct));
        Assert.Equal(EditionKind.Full, prepared.Result.Kind);
        Assert.Equal(EditionStatus.Ready, prepared.Detail.Edition!.Status);
        Assert.Equal(4, prepared.Detail.Pieces.Count);
        Assert.Equal(EditionSlot.Lead, prepared.Detail.Pieces[0].Slot);
        Assert.Empty(prepared.Detail.Available);
        Assert.True(prepared.Detail.Rationale!.Value.GetProperty("automatic").GetBoolean());
        Assert.True(prepared.Detail.CanPublish);

        var published = await Read<AdminPublishResult>(await client.PostAsJsonAsync($"/api/v1/admin/editions/{today}/publish", new PublishEditionRequest(false), Json, Ct));
        Assert.True(published.Published);
        Assert.Equal(EditionStatus.Published, published.Detail.Edition!.Status);
        Assert.All(published.Detail.Pieces, p => Assert.Equal(ArticleStatus.Published, p.Status));

        // Los lectores la ven como edición del día.
        var (reader, _) = await factory.ClientWithRoleAsync(SystemRoles.Reader);
        var edition = await reader.GetFromJsonAsync<JsonElement>("/api/v1/editions/current", Ct);
        Assert.Equal(today, edition.GetProperty("editionDate").GetString());

        await factory.WithDbAsync(async db =>
        {
            // La mesa empieza activando su segundo factor (ADR-035); después, el trabajo editorial.
            var actions = await db.AuditLogs.Where(a => a.ActorId == editorId).OrderBy(a => a.Id).Select(a => a.Action).ToListAsync();
            Assert.Equal(["account.mfa-enabled", .. Enumerable.Repeat("article.approve", 4), "edition.prepare", "edition.publish"], actions);
        });
    }

    [Fact]
    public async Task Eight_simultaneous_publications_publish_the_edition_exactly_once()
    {
        await ApprovedAsync(4);
        var today = await factory.TodayAsync();
        var prepared = await PrepareDirectAsync(today);
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var url = $"/api/v1/admin/editions/{today:yyyy-MM-dd}/publish";

        // La auditoría no se borra entre pruebas y otra de esta clase también publica hoy: solo cuentan las filas nuevas.
        var auditBefore = await factory.WithDbAsync(db => db.AuditLogs.MaxAsync(a => (long?)a.Id)) ?? 0;

        // Cuatro desde la mesa y cuatro como lo haría el job (directo al publicador), todos a la vez.
        var viaApi = Enumerable.Range(0, 4).Select(async _ => await Read<AdminPublishResult>(await client.PostAsJsonAsync(url, new PublishEditionRequest(false), Json, Ct))).ToList();
        var direct = Enumerable.Range(0, 4).Select(_ => PublishDirectAsync(prepared.EditionId!.Value)).ToList();
        var api = await Task.WhenAll(viaApi);
        var jobs = await Task.WhenAll(direct);

        Assert.Equal(1, api.Count(r => r.Published) + jobs.Count(o => o == PublishOutcome.Published));
        Assert.All(api.Where(r => !r.Published), r => Assert.True(r.AlreadyPublished));
        await factory.WithDbAsync(async db =>
        {
            Assert.Equal(1, await db.DailyEditions.CountAsync(e => e.Status == EditionStatus.Published));
            var publishReviews = await db.EditorialReviews.Where(r => r.Action == ReviewAction.Publish).GroupBy(r => r.ArticleId).Select(g => g.Count()).ToListAsync();
            Assert.Equal(4, publishReviews.Count);
            Assert.All(publishReviews, c => Assert.Equal(1, c));
            Assert.Equal(1, await db.AuditLogs.CountAsync(a => a.Id > auditBefore && a.Action == "edition.publish" && a.EntityId == today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)) +
                jobs.Count(o => o == PublishOutcome.Published));
        });
    }

    [Fact]
    public async Task Simultaneous_preparations_create_a_single_edition()
    {
        await ApprovedAsync(5);
        var tomorrow = (await factory.TodayAsync()).AddDays(1);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PrepareDirectAsync(tomorrow)));

        Assert.Single(results, r => r.Changed);
        Assert.Single(results.Select(r => r.EditionId).Distinct());
        await factory.WithDbAsync(async db =>
        {
            Assert.Equal(1, await db.DailyEditions.CountAsync(e => e.EditionDate == tomorrow));
            Assert.Equal(5, await db.DailyEditions.Where(e => e.EditionDate == tomorrow).SelectMany(e => e.Articles).CountAsync());
        });
    }

    [Fact]
    public async Task The_jobs_prepare_tomorrow_at_night_and_publish_it_at_midnight()
    {
        await ApprovedAsync(4);

        var prepare = await factory.RunAsync(JobKind.PrepareEdition, $"prepare-{Guid.NewGuid():N}");
        Assert.Equal(JobRunStatus.Succeeded, prepare!.Status);
        Assert.Equal(1, prepare.ItemsOut);

        // Medianoche: el reloj pasa al día siguiente.
        factory.Clock.Advance(TimeSpan.FromDays(1));
        var publish = await factory.RunAsync(JobKind.PublishEdition, $"publish-{Guid.NewGuid():N}");
        Assert.Equal(JobRunStatus.Succeeded, publish!.Status);
        var again = await factory.RunAsync(JobKind.PublishEdition, $"publish-{Guid.NewGuid():N}");
        Assert.Equal(JobRunStatus.Skipped, again!.Status);

        var today = await factory.TodayAsync();
        await factory.WithDbAsync(async db =>
        {
            var published = await db.DailyEditions.SingleAsync(e => e.Status == EditionStatus.Published);
            Assert.Equal(today, published.EditionDate);
            Assert.Equal(EditionKind.Full, published.Kind);
        });
    }

    [Fact]
    public async Task With_too_little_content_yesterdays_edition_stays_and_the_desk_is_warned()
    {
        // Ayer: edición completa publicada.
        await ApprovedAsync(4);
        var yesterday = await factory.TodayAsync();
        var first = await PrepareDirectAsync(yesterday);
        Assert.Equal(PublishOutcome.Published, await PublishDirectAsync(first.EditionId!.Value));

        // Hoy: solo dos aprobados, no llega ni a reducida.
        factory.Clock.Advance(TimeSpan.FromDays(1));
        await ApprovedAsync(2);
        var run = await factory.RunAsync(JobKind.PublishEdition, $"publish-{Guid.NewGuid():N}");

        Assert.Equal(JobRunStatus.Skipped, run!.Status);
        Assert.Contains("Fallback", run.ErrorSummary, StringComparison.Ordinal);
        await factory.WithDbAsync(async db =>
        {
            var current = await db.DailyEditions.SingleAsync(e => e.Status == EditionStatus.Published);
            Assert.Equal(yesterday, current.EditionDate);
            Assert.False(await db.DailyEditions.AnyAsync(e => e.EditionDate == yesterday.AddDays(1)));
            Assert.Equal(2, await db.Articles.CountAsync(a => a.Status == ArticleStatus.Approved));
        });

        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var overview = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/overview", Ct);
        Assert.Equal(yesterday.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), overview.GetProperty("current").GetProperty("editionDate").GetString());
        Assert.Contains(overview.GetProperty("alerts").EnumerateArray(), a => a.GetString()!.Contains("fallback", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Three_pieces_make_a_reduced_edition_that_needs_explicit_confirmation()
    {
        await ApprovedAsync(3);
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var today = $"{await factory.TodayAsync():yyyy-MM-dd}";

        var prepared = await Read<AdminPreparationDto>(await client.PostAsync($"/api/v1/admin/editions/{today}/prepare", null, Ct));
        Assert.Equal(EditionKind.Reduced, prepared.Result.Kind);
        Assert.Contains("reducida", prepared.Detail.EditorNote, StringComparison.Ordinal);

        var unconfirmed = await client.PostAsJsonAsync($"/api/v1/admin/editions/{today}/publish", new PublishEditionRequest(false), Json, Ct);
        Assert.Equal("reduced-confirmation-required", await ProblemCode(unconfirmed, HttpStatusCode.UnprocessableEntity));

        var confirmed = await Read<AdminPublishResult>(await client.PostAsJsonAsync($"/api/v1/admin/editions/{today}/publish", new PublishEditionRequest(true), Json, Ct));
        Assert.True(confirmed.Published);
    }

    [Fact]
    public async Task Stale_news_and_past_ephemerides_are_archived_when_preparing()
    {
        var today = await factory.TodayAsync();
        await ApprovedAsync(4);
        var stale = await factory.SeedArticleAsync(ArticleStatus.Approved, ArticleKind.News, headline: "Noticia de hace tres días");
        var pastEphemeris = await factory.SeedArticleAsync(ArticleStatus.Approved, anniversary: today.AddDays(-1));
        var todayEphemeris = await factory.SeedArticleAsync(ArticleStatus.Approved, anniversary: today, quality: 0.5m);

        // La noticia se aprobó hace 72 h, y la efeméride de ayer se escribió días antes de su aniversario.
        var threeDaysAgo = factory.Clock.GetUtcNow().AddHours(-72);
        await factory.WithDbAsync(db => db.EditorialReviews
            .Where(r => r.ArticleId == stale.ArticleId && r.ToStatus == ArticleStatus.Approved)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.CreatedAt, threeDaysAgo)));
        await factory.WithDbAsync(db => db.Articles
            .Where(a => a.Id == pastEphemeris.ArticleId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.CreatedAt, threeDaysAgo)));

        var result = await PrepareDirectAsync(today);

        Assert.Equal(2, result.Expired);
        await factory.WithDbAsync(async db =>
        {
            Assert.Equal(ArticleStatus.Archived, (await db.Articles.SingleAsync(a => a.Id == stale.ArticleId)).Status);
            Assert.Equal(ArticleStatus.Archived, (await db.Articles.SingleAsync(a => a.Id == pastEphemeris.ArticleId)).Status);
            var lead = await db.DailyEditions.Where(e => e.EditionDate == today).SelectMany(e => e.Articles).SingleAsync(a => a.Slot == EditionSlot.Lead);
            Assert.Equal(todayEphemeris.ArticleId, lead.ArticleId);
        });
    }

    [Fact]
    public async Task An_editor_composes_by_hand_with_exactly_one_lead()
    {
        var ids = await ApprovedAsync(4);
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var tomorrow = $"{(await factory.TodayAsync()).AddDays(1):yyyy-MM-dd}";
        var url = $"/api/v1/admin/editions/{tomorrow}/articles";

        var twoLeads = await client.PutAsJsonAsync(url, new ComposeEditionRequest(
            [new(ids[0], EditionSlot.Lead), new(ids[1], EditionSlot.Lead), new(ids[2], EditionSlot.Explainer)], null), Json, Ct);
        Assert.Equal("invalid-composition", await ProblemCode(twoLeads, HttpStatusCode.UnprocessableEntity));

        var composed = await Read<AdminEditionDetail>(await client.PutAsJsonAsync(url, new ComposeEditionRequest(
            [new(ids[3], EditionSlot.Lead), new(ids[0], EditionSlot.Explainer), new(ids[1], EditionSlot.Explainer)], "Elegidas a mano"), Json, Ct));

        Assert.Equal([ids[3], ids[0], ids[1]], composed.Pieces.Select(p => p.ArticleId));
        Assert.Equal(EditionKind.Reduced, composed.Edition!.Kind);
        Assert.Equal("Elegidas a mano", composed.EditorNote);
        Assert.False(composed.Rationale!.Value.GetProperty("automatic").GetBoolean());
        Assert.False(composed.CanPublish); // es la de mañana: se publica sola a medianoche.

        var publishTomorrow = await client.PostAsJsonAsync($"/api/v1/admin/editions/{tomorrow}/publish", new PublishEditionRequest(true), Json, Ct);
        Assert.Equal("edition-not-today", await ProblemCode(publishTomorrow, HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task Past_editions_cannot_be_prepared_and_published_ones_cannot_be_recomposed()
    {
        await ApprovedAsync(4);
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var today = await factory.TodayAsync();

        var past = await client.PostAsync($"/api/v1/admin/editions/{today.AddDays(-1):yyyy-MM-dd}/prepare", null, Ct);
        Assert.Equal("edition-in-past", await ProblemCode(past, HttpStatusCode.UnprocessableEntity));

        var prepared = await PrepareDirectAsync(today);
        await PublishDirectAsync(prepared.EditionId!.Value);
        var again = await client.PostAsync($"/api/v1/admin/editions/{today:yyyy-MM-dd}/prepare", null, Ct);
        Assert.Equal("edition-already-published", await ProblemCode(again, HttpStatusCode.UnprocessableEntity));
    }
}
