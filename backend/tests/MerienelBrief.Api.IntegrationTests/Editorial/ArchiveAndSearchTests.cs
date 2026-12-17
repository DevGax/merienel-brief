using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Application.Admin;
using MerienelBrief.Application.Editions;
using MerienelBrief.Application.Library;
using MerienelBrief.Application.Reading;
using MerienelBrief.Application.Settings;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Domain.Reading;
using MerienelBrief.Infrastructure.Identity;
using MerienelBrief.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests.Editorial;

/// <summary>
/// Archivo y búsqueda (M8): solo ediciones ya sustituidas, cuerpo según la política del archivo (ADR-005),
/// y búsqueda en español sin tildes sobre lo publicado.
/// </summary>
[Collection(PipelineCollection.Name)]
public sealed class ArchiveAndSearchTests(PipelineApiFactory factory) : IAsyncLifetime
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
        Assert.True(expected == response.StatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return problem.GetProperty("type").GetString()!.Split('/')[^1];
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Publica una edición con esos artículos aprobados (la anterior pasa al archivo).</summary>
    private async Task<Guid> PublishEditionAsync(DateOnly date, IReadOnlyList<Guid> articleIds)
    {
        var editionId = Guid.CreateVersion7();
        await factory.WithDbAsync(async db =>
        {
            var number = (await db.DailyEditions.MaxAsync(e => (int?)e.Number) ?? 0) + 1;
            var edition = DailyEdition.CreateDraft(editionId, date, number, EditionKind.Full, EditionPreparationService.Title(date), null);
            var articles = await db.Articles.Where(a => articleIds.Contains(a.Id)).ToListAsync();
            foreach (var (id, i) in articleIds.Select((id, i) => (id, i)))
            {
                edition.AddArticle(articles.Single(a => a.Id == id), i == 0 ? EditionSlot.Lead : EditionSlot.Explainer);
            }

            edition.MarkReady();
            db.DailyEditions.Add(edition);
            await db.SaveChangesAsync();
        });
        var outcome = await factory.InScopeAsync(sp => sp.GetRequiredService<EditionPublisher>().PublishAsync(editionId, null, "Prueba", CancellationToken.None));
        Assert.Equal(PublishOutcome.Published, outcome);
        return editionId;
    }

    private async Task<(List<Guid> Yesterday, List<Guid> Today, DateOnly Date)> TwoEditionsAsync(bool withQuestion = false)
    {
        var today = await factory.TodayAsync();
        var old = new List<Guid>();
        var current = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            old.Add((await factory.SeedArticleAsync(ArticleStatus.Approved, categoryId: await factory.NewCategoryIdAsync(i), withQuestion: withQuestion,
                headline: $"Pieza de ayer {i}")).ArticleId);
            current.Add((await factory.SeedArticleAsync(ArticleStatus.Approved, categoryId: await factory.NewCategoryIdAsync(i),
                headline: $"Pieza de hoy {i}")).ArticleId);
        }

        await PublishEditionAsync(today.AddDays(-1), old);
        await PublishEditionAsync(today, current);
        return (old, current, today);
    }

    private Task<string> SlugAsync(Guid articleId) => factory.WithDbAsync(db => db.Articles.Where(a => a.Id == articleId).Select(a => a.Slug).SingleAsync());

    private async Task SetArchivePolicyAsync(ArchiveReadingPolicy policy)
    {
        var (admin, _) = await factory.ClientWithRoleAsync(SystemRoles.Admin);
        var current = await Read<AdminSettingsDto>(await admin.GetAsync("/api/v1/admin/settings", Ct));
        var request = new UpdateSettingsRequest(current.Values with { Archive = new ArchiveSettings(policy) }, current.Version);
        await Read<AdminSettingsDto>(await admin.PutAsJsonAsync("/api/v1/admin/settings", request, Json, Ct));
    }

    private Task<int> ExhaustAsync(Guid userId) => factory.WithDbAsync(db => db.Database.ExecuteSqlAsync(
        $"UPDATE app.daily_usage SET consumed_seconds = 600, exhausted_at = now(), active_session_id = NULL WHERE user_id = {userId}"));

    [Fact]
    public async Task The_archive_lists_past_editions_only_and_never_serves_todays()
    {
        var (yesterday, current, today) = await TwoEditionsAsync();
        var (reader, _) = await factory.ClientWithRoleAsync(SystemRoles.Reader);

        var page = await Read<ArchiveEditionPageDto>(await reader.GetAsync("/api/v1/archive/editions", Ct));
        var only = Assert.Single(page.Items);
        Assert.Equal(today.AddDays(-1), only.EditionDate);
        Assert.Equal(2, only.Pieces);
        Assert.Equal("Pieza de ayer 0", only.LeadHeadline);
        Assert.Null(page.NextCursor);
        Assert.Equal(ArchiveReadingPolicy.SharedDailyBudget, page.ReadingPolicy);

        var edition = await Read<ArchiveEditionDto>(await reader.GetAsync($"/api/v1/archive/editions/{Iso(today.AddDays(-1))}", Ct));
        Assert.Equal(yesterday, edition.Articles.Select(a => a.Id));
        var raw = await reader.GetStringAsync($"/api/v1/archive/editions/{Iso(today.AddDays(-1))}", Ct);
        Assert.DoesNotContain("bodyMarkdown", raw, StringComparison.Ordinal);

        Assert.Equal("edition-not-in-archive", await ProblemCode(await reader.GetAsync($"/api/v1/archive/editions/{Iso(today)}", Ct), HttpStatusCode.NotFound));
        Assert.Equal("edition-not-in-archive", await ProblemCode(await reader.GetAsync("/api/v1/archive/editions/ayer", Ct), HttpStatusCode.NotFound));
        Assert.Equal("article-not-in-archive", await ProblemCode(
            await reader.GetAsync($"/api/v1/archive/articles/{await SlugAsync(current[0])}", Ct), HttpStatusCode.NotFound));
        Assert.Equal("invalid-cursor", await ProblemCode(await reader.GetAsync("/api/v1/archive/editions?cursor=ayer", Ct), HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task The_archive_pages_by_date()
    {
        var today = await factory.TodayAsync();
        for (var d = 3; d >= 0; d--)
        {
            var id = (await factory.SeedArticleAsync(ArticleStatus.Approved)).ArticleId;
            await PublishEditionAsync(today.AddDays(-d), [id]);
        }

        var (reader, _) = await factory.ClientWithRoleAsync(SystemRoles.Reader);
        var first = await Read<ArchiveEditionPageDto>(await reader.GetAsync("/api/v1/archive/editions?limit=2", Ct));
        Assert.Equal([today.AddDays(-1), today.AddDays(-2)], first.Items.Select(i => i.EditionDate));
        var second = await Read<ArchiveEditionPageDto>(await reader.GetAsync($"/api/v1/archive/editions?limit=2&cursor={first.NextCursor}", Ct));
        Assert.Equal([today.AddDays(-3)], second.Items.Select(i => i.EditionDate));
        Assert.Null(second.NextCursor);
    }

    [Fact]
    public async Task With_the_shared_budget_reading_the_archive_spends_the_same_ten_minutes()
    {
        var (yesterday, _, today) = await TwoEditionsAsync();
        var (reader, userId) = await factory.ClientWithRoleAsync(SystemRoles.Reader);
        var slug = await SlugAsync(yesterday[0]);

        var article = await Read<ArticleDto>(await reader.GetAsync($"/api/v1/archive/articles/{slug}", Ct));
        Assert.True(article.Metered);
        Assert.Equal(today.AddDays(-1), article.EditionDate);
        Assert.Equal(yesterday[1], article.Next!.Id);

        var opened = await Read<OpenedSessionDto>(await reader.PostAsJsonAsync("/api/v1/reading-sessions", new OpenSessionRequest(yesterday[0], "pestana"), Json, Ct));
        factory.Clock.Advance(TimeSpan.FromSeconds(15));
        var status = await Read<ReadingStatusDto>(await reader.PostAsJsonAsync(
            $"/api/v1/reading-sessions/{opened.SessionId}/heartbeats", new HeartbeatRequest(1, false, false), Json, Ct));
        Assert.Equal(15, status.ConsumedSeconds);

        await factory.WithDbAsync(async db =>
        {
            var session = await db.ReadingSessions.SingleAsync(s => s.Id == opened.SessionId);
            Assert.Equal(ReadingSessionKind.Archive, session.Kind);
        });
        var history = await Read<List<LibraryItemDto>>(await reader.GetAsync("/api/v1/me/history", Ct));
        var entry = Assert.Single(history);
        Assert.False(entry.InCurrentEdition);
        Assert.Equal(today.AddDays(-1), entry.EditionDate);

        await ExhaustAsync(userId);
        Assert.Equal("daily-limit-reached", await ProblemCode(await reader.GetAsync($"/api/v1/archive/articles/{slug}", Ct), HttpStatusCode.Forbidden));
        // Los listados siguen libres.
        await Read<ArchiveEditionPageDto>(await reader.GetAsync("/api/v1/archive/editions", Ct));
    }

    [Fact]
    public async Task With_unlimited_archive_reading_there_is_no_timer_and_questions_can_be_answered()
    {
        var (yesterday, _, _) = await TwoEditionsAsync(withQuestion: true);
        await SetArchivePolicyAsync(ArchiveReadingPolicy.Unlimited);
        var (reader, userId) = await factory.ClientWithRoleAsync(SystemRoles.Reader);
        var status = await Read<ReadingStatusDto>(await reader.GetAsync("/api/v1/reading/status", Ct));
        await factory.WithDbAsync(async db =>
        {
            if (!await db.DailyUsage.AnyAsync(u => u.UserId == userId && u.UsageDate == status.UsageDate))
            {
                db.DailyUsage.Add(DailyUsage.Start(userId, status.UsageDate));
                await db.SaveChangesAsync();
            }
        });
        await ExhaustAsync(userId);

        var article = await Read<ArticleDto>(await reader.GetAsync($"/api/v1/archive/articles/{await SlugAsync(yesterday[0])}", Ct));
        Assert.False(article.Metered);
        Assert.Equal("article-not-in-edition", await ProblemCode(
            await reader.PostAsJsonAsync("/api/v1/reading-sessions", new OpenSessionRequest(yesterday[0], null), Json, Ct), HttpStatusCode.NotFound));

        var question = Assert.Single(article.Questions);
        var answer = await Read<AnswerResultDto>(await reader.PostAsJsonAsync(
            $"/api/v1/articles/{yesterday[0]}/questions/{question.Id}/answer", new AnswerRequest(1), Json, Ct));
        Assert.True(answer.IsCorrect);
    }

    [Fact]
    public async Task Search_finds_published_pieces_by_stem_and_without_accents()
    {
        var today = await factory.TodayAsync();
        var history = await factory.NewCategoryIdAsync(0);
        var science = await factory.NewCategoryIdAsync(1);
        var aqueduct = (await factory.SeedArticleAsync(ArticleStatus.Approved, categoryId: history, headline: "Los acueductos romanos de Hispania",
            summary: "Cómo llevaban el agua a las ciudades.")).ArticleId;
        var energy = (await factory.SeedArticleAsync(ArticleStatus.Approved, categoryId: science, headline: "La energía que llega del Sol",
            summary: "Fusión nuclear explicada sin fórmulas.", body: "El Sol convierte hidrógeno en helio. Un acueducto no tiene nada que ver.")).ArticleId;
        var unpublished = (await factory.SeedArticleAsync(ArticleStatus.Approved, categoryId: history, headline: "Acueducto inédito")).ArticleId;
        await PublishEditionAsync(today.AddDays(-1), [aqueduct]);
        await PublishEditionAsync(today, [energy]);

        var (reader, _) = await factory.ClientWithRoleAsync(SystemRoles.Reader);
        var byStem = await Read<SearchResponseDto>(await reader.GetAsync("/api/v1/search?q=acueducto", Ct));
        // El titular pesa más que el cuerpo; lo no publicado no aparece.
        Assert.Equal([aqueduct, energy], byStem.Results.Select(r => r.ArticleId));
        Assert.DoesNotContain(unpublished, byStem.Results.Select(r => r.ArticleId));
        Assert.False(byStem.Results[0].InCurrentEdition);
        Assert.Equal(today.AddDays(-1), byStem.Results[0].EditionDate);
        Assert.True(byStem.Results[1].InCurrentEdition);

        var noAccent = await Read<SearchResponseDto>(await reader.GetAsync("/api/v1/search?q=energia%20fusion", Ct));
        Assert.Equal([energy], noAccent.Results.Select(r => r.ArticleId));

        var slug = await factory.WithDbAsync(db => db.Categories.Where(c => c.Id == history).Select(c => c.Slug).SingleAsync());
        var filtered = await Read<SearchResponseDto>(await reader.GetAsync($"/api/v1/search?q=acueducto&category={slug}", Ct));
        Assert.Equal([aqueduct], filtered.Results.Select(r => r.ArticleId));

        var raw = await reader.GetStringAsync("/api/v1/search?q=sol", Ct);
        Assert.DoesNotContain("bodyMarkdown", raw, StringComparison.Ordinal);
        Assert.Empty((await Read<SearchResponseDto>(await reader.GetAsync("/api/v1/search?q=de%20la", Ct))).Results);
        Assert.Equal("invalid-query", await ProblemCode(await reader.GetAsync("/api/v1/search?q=a", Ct), HttpStatusCode.UnprocessableEntity));
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateHttpsClient().GetAsync("/api/v1/search?q=sol", Ct)).StatusCode);
    }

    /// <summary>
    /// Lo que recorre la E2E del stack completo (flujo 13) con la semilla de desarrollo y el proveedor
    /// guionizado: triaje → generación → evaluación con aprobación automática → publicación de hoy, y la
    /// edición anterior pasa al archivo.
    /// </summary>
    [Fact]
    public async Task The_dev_seed_flows_through_generation_into_todays_edition()
    {
        var today = await factory.TodayAsync();
        var previous = (await factory.SeedArticleAsync(ArticleStatus.Approved)).ArticleId;
        await PublishEditionAsync(today.AddDays(-1), [previous]);
        await factory.InScopeAsync(async sp =>
        {
            var seeder = sp.GetRequiredService<DevPipelineSeeder>();
            await seeder.SeedTopicsAsync(today, CancellationToken.None);
            await seeder.SeedTopicsAsync(today, CancellationToken.None);
            return 0;
        });

        var (admin, _) = await factory.ClientWithRoleAsync(SystemRoles.Admin);
        var settings = await Read<AdminSettingsDto>(await admin.GetAsync("/api/v1/admin/settings", Ct));
        var values = settings.Values with
        {
            Quality = settings.Values.Quality with { AutoApprove = true },
            Generation = settings.Values.Generation with { EphemeridesPerRun = 4 },
        };
        await Read<AdminSettingsDto>(await admin.PutAsJsonAsync("/api/v1/admin/settings", new UpdateSettingsRequest(values, settings.Version), Json, Ct));

        foreach (var kind in new[] { JobKind.Triage, JobKind.Generate, JobKind.Evaluate, JobKind.PublishEdition })
        {
            var run = await factory.RunAsync(kind, $"{kind}-{Guid.NewGuid():N}");
            Assert.True(run is { Status: JobRunStatus.Succeeded }, $"{kind}: {run?.Status} {run?.ErrorSummary}");
        }

        var (reader, _) = await factory.ClientWithRoleAsync(SystemRoles.Reader);
        var edition = await reader.GetFromJsonAsync<JsonElement>("/api/v1/editions/current", Ct);
        Assert.Equal(Iso(today), edition.GetProperty("editionDate").GetString());
        Assert.Equal("full", edition.GetProperty("kind").GetString());
        Assert.Equal(4, edition.GetProperty("articles").GetArrayLength());

        var archive = await Read<ArchiveEditionPageDto>(await reader.GetAsync("/api/v1/archive/editions", Ct));
        Assert.Equal([today.AddDays(-1)], archive.Items.Select(i => i.EditionDate));
        Assert.Equal(1, await factory.WithDbAsync(db => db.ContentSources.CountAsync(s => s.Name == DevPipelineSeeder.SourceName)));
    }
}
