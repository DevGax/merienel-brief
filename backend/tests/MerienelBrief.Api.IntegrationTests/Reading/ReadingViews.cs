using System.Net;
using System.Net.Http.Json;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Api.IntegrationTests.Infrastructure;

namespace MerienelBrief.Api.IntegrationTests.Reading;

public sealed record CategoryRefView(Guid Id, string Slug, string Name, string AccentToken);

public sealed record CardView(
    Guid Id, string Slug, string Kind, string Slot, int Position, string Headline, string Summary, int ReadingTimeSeconds, CategoryRefView Category, bool Read, bool Saved);

public sealed record EditionView(Guid Id, DateOnly EditionDate, int Number, string Title, IReadOnlyList<CardView> Articles);

public sealed record StatusView(int RemainingSeconds, int ConsumedSeconds, string State, DateOnly UsageDate, DateTimeOffset ResetsAt, DateTimeOffset ServerTime);

public sealed record OpenedView(Guid SessionId, int HeartbeatIntervalSeconds, int InactivityThresholdSeconds, StatusView Status);

public sealed record AnswerView(int SelectedOption, bool IsCorrect, int CorrectOption, string Explanation);

public sealed record QuestionView(Guid Id, string Prompt, IReadOnlyList<string> Options, AnswerView? Answer);

public sealed record SourceView(int Position, string Role, string Publisher, string Title, string Url);

public sealed record ArticleView(
    Guid Id, string Slug, string Headline, string BodyMarkdown, IReadOnlyList<string> KeyFacts, IReadOnlyList<SourceView> Sources,
    IReadOnlyList<QuestionView> Questions, bool Saved, CardView? Next);

public sealed record ClosingArticleView(Guid Id, string Headline, int ReadSeconds, bool Completed);

public sealed record LearnedView(string Fact, string ArticleHeadline);

public sealed record ClosingAnswerView(string Prompt, string SelectedOption, string CorrectOption, bool IsCorrect);

public sealed record ClosingView(StatusView Status, IReadOnlyList<ClosingArticleView> Articles, IReadOnlyList<LearnedView> Learned, IReadOnlyList<ClosingAnswerView> Answers);

public sealed record LibraryItemView(Guid ArticleId, string Slug, string Headline, int? ReadSeconds, bool? Completed, bool InCurrentEdition);

public static class ReadingApi
{
    private static CancellationToken Ct => AuthHelpers.Ct;

    public static async Task<T> GetOkAsync<T>(this HttpClient client, string path)
    {
        var response = await client.GetAsync(path, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET {path} → {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    public static Task<EditionView> EditionAsync(this HttpClient client) => client.GetOkAsync<EditionView>("/api/v1/editions/current");

    public static Task<StatusView> StatusAsync(this HttpClient client) => client.GetOkAsync<StatusView>("/api/v1/reading/status");

    public static async Task<OpenedView> OpenAsync(this HttpClient client, Guid articleId, string? tab = null)
    {
        var response = await client.PostJsonAsync("/api/v1/reading-sessions", new OpenSessionRequest(articleId, tab ?? Guid.NewGuid().ToString("N")));
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"Abrir sesión → {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<OpenedView>(Ct))!;
    }

    public static Task<HttpResponseMessage> PostBeatAsync(this HttpClient client, Guid sessionId, long sequence, bool takeOver = false, bool reachedEnd = false) =>
        client.PostJsonAsync($"/api/v1/reading-sessions/{sessionId}/heartbeats", new HeartbeatRequest(sequence, takeOver, reachedEnd));

    public static async Task<StatusView> BeatAsync(this HttpClient client, Guid sessionId, long sequence, bool takeOver = false, bool reachedEnd = false)
    {
        var response = await client.PostBeatAsync(sessionId, sequence, takeOver, reachedEnd);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Latido → {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<StatusView>(Ct))!;
    }

    public static async Task<StatusView> PauseAsync(this HttpClient client, Guid sessionId)
    {
        var response = await client.PostEmptyAsync($"/api/v1/reading-sessions/{sessionId}/pause", csrf: false);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StatusView>(Ct))!;
    }
}
