using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Api.IntegrationTests.Infrastructure;

namespace MerienelBrief.Api.IntegrationTests.Reading;

[Collection(ReadingCollection.Name)]
public sealed class EditionAndLibraryTests(ReadingApiFactory factory)
{
    private static CancellationToken Ct => AuthHelpers.Ct;

    private async Task<(HttpClient Client, EditionView Edition)> ReaderAsync()
    {
        factory.Clock.Set(DateTimeOffset.UtcNow);
        var (client, _, _) = await factory.SignedInClientAsync();
        return (client, await client.EditionAsync());
    }

    [Fact]
    public async Task Everyone_sees_the_same_edition_and_the_cover_carries_no_bodies()
    {
        var (first, edition) = await ReaderAsync();
        var (second, other) = await ReaderAsync();

        Assert.Equal(edition.Id, other.Id);
        Assert.Equal(edition.Articles.Select(a => a.Id), other.Articles.Select(a => a.Id));
        Assert.Equal(6, edition.Articles.Count);
        Assert.Equal("lead", edition.Articles[0].Slot);

        var raw = await first.GetStringAsync("/api/v1/editions/current", Ct);
        Assert.DoesNotContain("bodyMarkdown", raw, StringComparison.Ordinal);
        AuthHelpers.AssertNotStored(await second.GetAsync("/api/v1/editions/current", Ct));
    }

    [Fact]
    public async Task Reading_endpoints_require_a_session()
    {
        var anonymous = factory.CreateHttpsClient();

        foreach (var path in new[] { "/api/v1/editions/current", "/api/v1/reading/status", "/api/v1/reading/closing-summary", "/api/v1/me/history", "/api/v1/me/saved" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path, Ct)).StatusCode);
        }
    }

    [Fact]
    public async Task The_article_body_has_sources_and_hides_the_correct_answers()
    {
        var (client, edition) = await ReaderAsync();
        var lead = edition.Articles[0];

        var response = await client.GetAsync($"/api/v1/editions/current/articles/{lead.Slug}", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AuthHelpers.AssertNotStored(response);
        var raw = await response.Content.ReadAsStringAsync(Ct);
        var article = JsonSerializer.Deserialize<ArticleView>(raw, JsonSerializerOptions.Web)!;

        Assert.NotEmpty(article.BodyMarkdown);
        Assert.NotEmpty(article.Sources);
        Assert.All(article.Sources, s => Assert.StartsWith("https://", s.Url, StringComparison.Ordinal));
        Assert.NotEmpty(article.Questions);
        Assert.All(article.Questions, q => Assert.Null(q.Answer));
        Assert.DoesNotContain("correctOption", raw, StringComparison.Ordinal);
        Assert.NotNull(article.Next);
        Assert.NotEqual(lead.Id, article.Next!.Id);
    }

    [Fact]
    public async Task An_unknown_article_or_session_is_404()
    {
        var (client, _) = await ReaderAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/editions/current/articles/no-existe", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostJsonAsync("/api/v1/reading-sessions", new OpenSessionRequest(Guid.CreateVersion7(), null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostBeatAsync(Guid.CreateVersion7(), 1)).StatusCode);
    }

    [Fact]
    public async Task A_session_of_another_user_cannot_be_used()
    {
        var (owner, edition) = await ReaderAsync();
        var (intruder, _) = await ReaderAsync();
        var opened = await owner.OpenAsync(edition.Articles[0].Id);

        Assert.Equal(HttpStatusCode.NotFound, (await intruder.PostBeatAsync(opened.SessionId, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await intruder.PostEmptyAsync($"/api/v1/reading-sessions/{opened.SessionId}/pause", csrf: false)).StatusCode);
    }

    [Fact]
    public async Task Invalid_heartbeats_are_rejected_with_problem_details()
    {
        var (client, edition) = await ReaderAsync();
        var opened = await client.OpenAsync(edition.Articles[0].Id);

        var response = await client.PostBeatAsync(opened.SessionId, 0);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Moving_to_another_article_in_the_same_tab_keeps_reading()
    {
        var (client, edition) = await ReaderAsync();
        var first = await client.OpenAsync(edition.Articles[0].Id, tab: "pestana-1");
        factory.Clock.Advance(TimeSpan.FromSeconds(15));
        await client.BeatAsync(first.SessionId, 1);

        factory.Clock.Advance(TimeSpan.FromSeconds(3));
        var second = await client.OpenAsync(edition.Articles[1].Id, tab: "pestana-1");
        var other = await client.OpenAsync(edition.Articles[2].Id, tab: "pestana-2");

        Assert.Equal(("active", 18), (second.Status.State, second.Status.ConsumedSeconds));
        Assert.Equal("activeElsewhere", other.Status.State);
    }

    [Fact]
    public async Task Pausing_stops_the_clock_until_reading_resumes()
    {
        var (client, edition) = await ReaderAsync();
        var opened = await client.OpenAsync(edition.Articles[0].Id);
        factory.Clock.Advance(TimeSpan.FromSeconds(15));
        await client.BeatAsync(opened.SessionId, 1);

        factory.Clock.Advance(TimeSpan.FromSeconds(5));
        var paused = await client.PauseAsync(opened.SessionId);
        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        var resumed = await client.BeatAsync(opened.SessionId, 2);
        factory.Clock.Advance(TimeSpan.FromSeconds(15));
        var after = await client.BeatAsync(opened.SessionId, 3);

        Assert.Equal(20, paused.ConsumedSeconds);
        Assert.Equal("available", paused.State);
        Assert.Equal(20, resumed.ConsumedSeconds);
        Assert.Equal(35, after.ConsumedSeconds);
    }

    [Fact]
    public async Task Reading_marks_the_card_and_fills_the_history()
    {
        var (client, edition) = await ReaderAsync();
        var card = edition.Articles[2];
        var opened = await client.OpenAsync(card.Id);
        factory.Clock.Advance(TimeSpan.FromSeconds(15));
        await client.BeatAsync(opened.SessionId, 1, reachedEnd: true);

        var after = await client.EditionAsync();
        var history = await client.GetOkAsync<List<LibraryItemView>>("/api/v1/me/history");

        Assert.True(after.Articles.Single(a => a.Id == card.Id).Read);
        Assert.False(after.Articles.Single(a => a.Id == edition.Articles[3].Id).Read);
        var entry = Assert.Single(history);
        Assert.Equal((card.Id, 15, true, true), (entry.ArticleId, entry.ReadSeconds, entry.Completed, entry.InCurrentEdition));
    }

    [Fact]
    public async Task Saving_is_idempotent_and_reversible()
    {
        var (client, edition) = await ReaderAsync();
        var id = edition.Articles[1].Id;

        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync($"/api/v1/me/saved/{id}", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync($"/api/v1/me/saved/{id}", null, Ct)).StatusCode);
        var saved = await client.GetOkAsync<List<LibraryItemView>>("/api/v1/me/saved");
        Assert.Equal(id, Assert.Single(saved).ArticleId);
        Assert.True((await client.EditionAsync()).Articles.Single(a => a.Id == id).Saved);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/me/saved/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/me/saved/{id}", Ct)).StatusCode);
        Assert.Empty(await client.GetOkAsync<List<LibraryItemView>>("/api/v1/me/saved"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsync($"/api/v1/me/saved/{Guid.CreateVersion7()}", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Only_the_first_answer_counts_and_it_appears_in_the_closing()
    {
        var (client, edition) = await ReaderAsync();
        var lead = edition.Articles[0];
        var article = await client.GetOkAsync<ArticleView>($"/api/v1/editions/current/articles/{lead.Slug}");
        var question = article.Questions[0];
        var path = $"/api/v1/articles/{lead.Id}/questions/{question.Id}/answer";

        // Sin abrir el artículo no se responde.
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostJsonAsync(path, new AnswerRequest(0))).StatusCode);

        var opened = await client.OpenAsync(lead.Id);
        factory.Clock.Advance(TimeSpan.FromSeconds(15));
        await client.BeatAsync(opened.SessionId, 1);

        var first = await (await client.PostJsonAsync(path, new AnswerRequest(0))).Content.ReadFromJsonAsync<AnswerView>(Ct);
        var second = await (await client.PostJsonAsync(path, new AnswerRequest(1))).Content.ReadFromJsonAsync<AnswerView>(Ct);

        Assert.Equal((0, false, 1), (first!.SelectedOption, first.IsCorrect, first.CorrectOption));
        Assert.Equal(first, second);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostJsonAsync($"/api/v1/articles/{lead.Id}/questions/{article.Questions[1].Id}/answer", new AnswerRequest(4))).StatusCode);

        var reread = await client.GetOkAsync<ArticleView>($"/api/v1/editions/current/articles/{lead.Slug}");
        Assert.Equal(0, reread.Questions[0].Answer!.SelectedOption);
        var closing = await client.GetOkAsync<ClosingView>("/api/v1/reading/closing-summary");
        var answer = Assert.Single(closing.Answers);
        Assert.False(answer.IsCorrect);
        Assert.Equal(question.Options[1], answer.CorrectOption);
    }

    [Fact]
    public async Task The_personal_data_export_includes_reading_data()
    {
        var (client, edition) = await ReaderAsync();
        var opened = await client.OpenAsync(edition.Articles[0].Id);
        factory.Clock.Advance(TimeSpan.FromSeconds(15));
        await client.BeatAsync(opened.SessionId, 1);

        using var export = JsonDocument.Parse(await client.GetStringAsync("/api/v1/me/export", Ct));
        var reading = export.RootElement.GetProperty("reading");

        Assert.Equal(1, reading.GetProperty("history").GetArrayLength());
        Assert.Equal(15, reading.GetProperty("dailyUsage")[0].GetProperty("consumedSeconds").GetInt32());
    }

    [Fact]
    public async Task Access_tokens_expire_by_the_application_clock()
    {
        var (client, _) = await ReaderAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/reading/status", Ct)).StatusCode);

        factory.Clock.Advance(TimeSpan.FromMinutes(ReadingApiFactory.AccessTokenMinutes + 1));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/reading/status", Ct)).StatusCode);
    }
}
