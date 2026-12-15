using System.Net;
using System.Net.Http.Json;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Api.IntegrationTests.Reading;

/// <summary>
/// Pruebas críticas del temporizador (docs/TESTING.md §2, 1–8) a través de la API real, contra
/// PostgreSQL real y con el reloj del servidor controlado. Cada prueba usa un usuario nuevo.
/// </summary>
[Collection(ReadingCollection.Name)]
public sealed class ReadingTimerTests(ReadingApiFactory factory)
{
    private static readonly TimeSpan Beat = TimeSpan.FromSeconds(15);

    private TestClock Clock => factory.Clock;

    private async Task<(HttpClient Client, EditionView Edition)> ReaderAsync(DateTimeOffset at)
    {
        Clock.Set(at);
        var (client, _, _) = await factory.SignedInClientAsync();
        return (client, await client.EditionAsync());
    }

    private async Task<StatusView> ReadForAsync(HttpClient client, Guid sessionId, int beats, long firstSequence = 1)
    {
        StatusView status = null!;
        for (var i = 0; i < beats; i++)
        {
            Clock.Advance(Beat);
            status = await client.BeatAsync(sessionId, firstSequence + i);
        }

        return status;
    }

    [Fact]
    public async Task Critical_1_heartbeats_every_15_s_for_60_s_consume_about_60_s()
    {
        var (client, edition) = await ReaderAsync(DateTimeOffset.UtcNow);
        var opened = await client.OpenAsync(edition.Articles[0].Id);

        var last = await ReadForAsync(client, opened.SessionId, beats: 4);

        Assert.Equal(0, opened.Status.ConsumedSeconds);
        Assert.Equal("active", opened.Status.State);
        Assert.InRange(last.ConsumedSeconds, 58, 62);
        Assert.Equal(600 - last.ConsumedSeconds, last.RemainingSeconds);
        Assert.Equal(last.ConsumedSeconds, (await client.StatusAsync()).ConsumedSeconds);
    }

    [Fact]
    public async Task Critical_2_a_five_minute_gap_is_not_charged()
    {
        var (client, edition) = await ReaderAsync(DateTimeOffset.UtcNow);
        var opened = await client.OpenAsync(edition.Articles[0].Id);
        await ReadForAsync(client, opened.SessionId, beats: 2);

        Clock.Advance(TimeSpan.FromMinutes(5));
        var afterGap = await client.BeatAsync(opened.SessionId, 3);
        var resumed = await ReadForAsync(client, opened.SessionId, beats: 1, firstSequence: 4);

        Assert.Equal(30, afterGap.ConsumedSeconds);
        Assert.Equal(45, resumed.ConsumedSeconds);
    }

    [Fact]
    public async Task Critical_3_two_sessions_beating_at_once_are_charged_real_time_once()
    {
        var (client, edition) = await ReaderAsync(DateTimeOffset.UtcNow);
        var a = await client.OpenAsync(edition.Articles[0].Id);
        Clock.Advance(TimeSpan.FromSeconds(5));
        var b = await client.OpenAsync(edition.Articles[1].Id);
        Assert.Equal("activeElsewhere", b.Status.State);

        // Segundo dispositivo latiendo a la vez, desfasado: no suma.
        for (var i = 1; i <= 4; i++)
        {
            Clock.Advance(TimeSpan.FromSeconds(5));
            Assert.Equal("activeElsewhere", (await client.BeatAsync(b.SessionId, i)).State);
            Clock.Advance(TimeSpan.FromSeconds(10));
            Assert.Equal("active", (await client.BeatAsync(a.SessionId, i)).State);
        }

        // A abrió en t=0 y su último latido fue en t=65: 65 s reales, cobrados una sola vez.
        var status = await client.StatusAsync();
        Assert.Equal(65, status.ConsumedSeconds);

        // «Leer aquí»: B toma el relevo y el tiempo sigue siendo uno solo.
        Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal("active", (await client.BeatAsync(b.SessionId, 5, takeOver: true)).State);
        Clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal("activeElsewhere", (await client.BeatAsync(a.SessionId, 5)).State);
        Assert.Equal(70, (await client.StatusAsync()).ConsumedSeconds);
    }

    [Fact]
    public async Task Critical_4_a_repeated_sequence_earns_no_credit()
    {
        var (client, edition) = await ReaderAsync(DateTimeOffset.UtcNow);
        var opened = await client.OpenAsync(edition.Articles[0].Id);

        Clock.Advance(Beat);
        var first = await client.BeatAsync(opened.SessionId, 1);
        Clock.Advance(TimeSpan.FromSeconds(10));
        var repeated = await client.BeatAsync(opened.SessionId, 1);
        var older = await client.BeatAsync(opened.SessionId, 0 + 1);

        Assert.Equal(15, first.ConsumedSeconds);
        Assert.Equal(15, repeated.ConsumedSeconds);
        Assert.Equal(15, older.ConsumedSeconds);

        // El reintento no movió el ancla: el siguiente latido legítimo cobra el tramo completo.
        Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(30, (await client.BeatAsync(opened.SessionId, 2)).ConsumedSeconds);
    }

    [Fact]
    public async Task Critical_5_fifty_concurrent_heartbeats_keep_the_invariants()
    {
        var (client, edition) = await ReaderAsync(DateTimeOffset.UtcNow);
        var sessions = new List<Guid>();
        foreach (var card in edition.Articles.Take(5))
        {
            sessions.Add((await client.OpenAsync(card.Id)).SessionId);
        }

        Clock.Advance(TimeSpan.FromSeconds(12));
        var responses = await Task.WhenAll(Enumerable.Range(0, 50).Select(i =>
            client.PostBeatAsync(sessions[i % sessions.Count], sequence: (i / sessions.Count) + 1, takeOver: i % 7 == 0)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var status = await client.StatusAsync();
        // Solo han pasado 12 s de reloj del servidor desde la apertura: nunca puede cobrarse más.
        Assert.InRange(status.ConsumedSeconds, 0, 12);
        Assert.Equal(12, status.ConsumedSeconds);

        await factory.WithDbAsync(async db =>
        {
            var credited = await db.ReadingSessions.Where(s => sessions.Contains(s.Id)).SumAsync(s => s.CreditedSeconds, AuthHelpers.Ct);
            var history = await db.ReadingHistory.Where(h => edition.Articles.Select(a => a.Id).Contains(h.ArticleId) && h.UserId == db.ReadingSessions.Where(s => s.Id == sessions[0]).Select(s => s.UserId).Single())
                .SumAsync(h => h.TotalSeconds, AuthHelpers.Ct);
            Assert.Equal(status.ConsumedSeconds, credited);
            Assert.Equal(status.ConsumedSeconds, history);
        });
    }

    [Fact]
    public async Task Critical_6_exhaustion_at_exactly_600_s_blocks_bodies_and_opens_the_closing()
    {
        var (client, edition) = await ReaderAsync(DateTimeOffset.UtcNow);
        var lead = edition.Articles[0];
        var opened = await client.OpenAsync(lead.Id);

        var status = await ReadForAsync(client, opened.SessionId, beats: 39);
        Assert.Equal(585, status.ConsumedSeconds);
        Assert.Equal("active", status.State);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/editions/current/articles/{lead.Slug}", AuthHelpers.Ct)).StatusCode);

        status = await ReadForAsync(client, opened.SessionId, beats: 1, firstSequence: 40);
        Assert.Equal(600, status.ConsumedSeconds);
        Assert.Equal(0, status.RemainingSeconds);
        Assert.Equal("exhausted", status.State);

        // Más latidos no cobran nada.
        status = await ReadForAsync(client, opened.SessionId, beats: 2, firstSequence: 41);
        Assert.Equal(600, status.ConsumedSeconds);

        var body = await client.GetAsync($"/api/v1/editions/current/articles/{lead.Slug}", AuthHelpers.Ct);
        Assert.Equal(HttpStatusCode.Forbidden, body.StatusCode);
        Assert.Equal("application/problem+json", body.Content.Headers.ContentType?.MediaType);
        var problem = await body.Content.ReadFromJsonAsync<ProblemDetails>(AuthHelpers.Ct);
        Assert.EndsWith("/daily-limit-reached", problem!.Type, StringComparison.Ordinal);

        var reopen = await client.PostJsonAsync("/api/v1/reading-sessions", new OpenSessionRequest(edition.Articles[1].Id, null));
        Assert.Equal(HttpStatusCode.Forbidden, reopen.StatusCode);

        // La portada y el cierre siguen disponibles.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/editions/current", AuthHelpers.Ct)).StatusCode);
        var closing = await client.GetOkAsync<ClosingView>("/api/v1/reading/closing-summary");
        Assert.Equal("exhausted", closing.Status.State);
        var read = Assert.Single(closing.Articles);
        Assert.Equal(lead.Id, read.Id);
        Assert.Equal(600, read.ReadSeconds);
        Assert.NotEmpty(closing.Learned);
        Assert.All(closing.Learned, l => Assert.Equal(lead.Headline, l.ArticleHeadline));
    }

    [Fact]
    public async Task Critical_7_the_day_changes_at_local_midnight_also_on_a_dst_day()
    {
        // Sábado 27/03/2027, 23:58 en Madrid (UTC+1). Esa noche se adelanta la hora.
        var (client, edition) = await ReaderAsync(new DateTimeOffset(2027, 3, 27, 22, 58, 0, TimeSpan.Zero));
        var opened = await client.OpenAsync(edition.Articles[0].Id);
        var before = await ReadForAsync(client, opened.SessionId, beats: 3);
        Assert.Equal(new DateOnly(2027, 3, 27), before.UsageDate);
        Assert.Equal(45, before.ConsumedSeconds);
        Assert.Equal(new DateTimeOffset(2027, 3, 27, 23, 0, 0, TimeSpan.Zero), before.ResetsAt);

        Clock.Set(new DateTimeOffset(2027, 3, 27, 23, 0, 5, TimeSpan.Zero));
        var after = await client.StatusAsync();
        Assert.Equal(new DateOnly(2027, 3, 28), after.UsageDate);
        Assert.Equal(0, after.ConsumedSeconds);
        Assert.Equal(600, after.RemainingSeconds);
        // El domingo 28 dura 23 h: la siguiente medianoche ya es UTC+2.
        Assert.Equal(new DateTimeOffset(2027, 3, 28, 22, 0, 0, TimeSpan.Zero), after.ResetsAt);

        // Seguir leyendo tras la medianoche cuenta para el día nuevo (el primer latido solo ancla).
        var anchored = await client.BeatAsync(opened.SessionId, 4);
        Clock.Advance(Beat);
        var credited = await client.BeatAsync(opened.SessionId, 5);
        Assert.Equal(0, anchored.ConsumedSeconds);
        Assert.Equal(15, credited.ConsumedSeconds);
        Assert.Equal(new DateOnly(2027, 3, 28), credited.UsageDate);
    }

    [Fact]
    public async Task Critical_7b_an_exhausted_day_resets_at_midnight()
    {
        var (client, edition) = await ReaderAsync(new DateTimeOffset(2026, 12, 15, 20, 0, 0, TimeSpan.Zero));
        var opened = await client.OpenAsync(edition.Articles[0].Id);
        Assert.Equal("exhausted", (await ReadForAsync(client, opened.SessionId, beats: 40)).State);

        Clock.Set(new DateTimeOffset(2026, 12, 15, 23, 0, 0, TimeSpan.Zero));

        var status = await client.StatusAsync();
        Assert.Equal("available", status.State);
        Assert.Equal(600, status.RemainingSeconds);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/editions/current/articles/{edition.Articles[0].Slug}", AuthHelpers.Ct)).StatusCode);
    }

    [Fact]
    public async Task Critical_8_changing_the_time_zone_does_not_allow_an_immediate_reset()
    {
        // 23:30 en Madrid; en Kiritimati (UTC+14) ya es el día siguiente.
        var (client, edition) = await ReaderAsync(new DateTimeOffset(2026, 12, 15, 22, 0, 0, TimeSpan.Zero));
        var opened = await client.OpenAsync(edition.Articles[0].Id);
        Assert.Equal("exhausted", (await ReadForAsync(client, opened.SessionId, beats: 40)).State);
        Clock.Set(new DateTimeOffset(2026, 12, 15, 22, 30, 0, TimeSpan.Zero));

        var patch = await client.PatchAsJsonAsync("/api/v1/me", new UpdateProfileRequest(null, "Pacific/Kiritimati"), AuthHelpers.Ct);
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);

        var status = await client.StatusAsync();
        Assert.Equal("exhausted", status.State);
        Assert.Equal(new DateOnly(2026, 12, 15), status.UsageDate);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 23, 0, 0, TimeSpan.Zero), status.ResetsAt);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/editions/current/articles/{edition.Articles[0].Slug}", AuthHelpers.Ct)).StatusCode);

        // Y no se puede volver a cambiar enseguida para encadenar días.
        var again = await client.PatchAsJsonAsync("/api/v1/me", new UpdateProfileRequest(null, "America/Los_Angeles"), AuthHelpers.Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
    }
}
