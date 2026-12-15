using System.Net;
using System.Net.Http.Json;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Domain.Accounts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests.Auth;

[Collection(ApiCollection.Name)]
public sealed class ProfileTests(PostgresApiFactory factory)
{
    [Fact]
    public async Task Time_zone_change_is_scheduled_for_the_next_local_midnight_and_limited_to_once_a_week()
    {
        var (client, _, _) = await factory.SignedInClientAsync();
        using var _c = client;

        var first = await client.PatchAsJsonAsync("/api/v1/me", new UpdateProfileRequest("Nuevo nombre", "America/Mexico_City"), Ct);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var profile = (await first.Content.ReadFromJsonAsync<ProfileView>(Ct))!;
        Assert.Equal("Nuevo nombre", profile.DisplayName);
        Assert.Equal("Europe/Madrid", profile.TimeZone);
        Assert.Equal("America/Mexico_City", profile.PendingTimeZone);
        var madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
        var local = TimeZoneInfo.ConvertTime(profile.PendingTimeZoneEffectiveAt!.Value, madrid);
        Assert.Equal(TimeSpan.Zero, local.TimeOfDay);
        Assert.True(profile.PendingTimeZoneEffectiveAt > DateTimeOffset.UtcNow);

        // Volver a la zona actual cancela el cambio pendiente; otra zona distinta, no se permite aún.
        var cancel = await client.PatchAsJsonAsync("/api/v1/me", new UpdateProfileRequest(null, "Europe/Madrid"), Ct);
        Assert.Null((await cancel.Content.ReadFromJsonAsync<ProfileView>(Ct))!.PendingTimeZone);
        var tooSoon = await client.PatchAsJsonAsync("/api/v1/me", new UpdateProfileRequest(null, "Asia/Tokyo"), Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooSoon.StatusCode);
        Assert.EndsWith("/time-zone-change-too-soon", (await tooSoon.Content.ReadFromJsonAsync<ProblemDetails>(Ct))!.Type, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preferences_round_trip_and_reject_unknown_categories()
    {
        var (client, _, _) = await factory.SignedInClientAsync();
        using var _c = client;
        Guid[] categories = [];
        await factory.WithDbAsync(async db => categories = await db.Categories.OrderBy(c => c.SortOrder).Select(c => c.Id).Take(2).ToArrayAsync(Ct));

        var defaults = await client.GetFromJsonAsync<PreferencesView>("/api/v1/me/preferences", Ct);
        Assert.Equal(new PreferencesView("system", 100, false, []), defaults! with { PreferredCategoryIds = [] });

        var saved = await client.PutAsJsonAsync("/api/v1/me/preferences", new PreferencesRequest(ThemePreference.Dark, 125, true, categories), Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var read = (await client.GetFromJsonAsync<PreferencesView>("/api/v1/me/preferences", Ct))!;
        Assert.Equal(("dark", 125, true), (read.Theme, read.FontScalePercent, read.ReducedMotion));
        Assert.Equal(categories.ToHashSet(), read.PreferredCategoryIds.ToHashSet());

        var unknown = await client.PutAsJsonAsync("/api/v1/me/preferences", new PreferencesRequest(ThemePreference.Light, 100, false, [Guid.NewGuid()]), Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknown.StatusCode);

        var outOfRange = await client.PutAsJsonAsync("/api/v1/me/preferences", new PreferencesRequest(ThemePreference.Light, 300, false, []), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, outOfRange.StatusCode);
    }

    [Fact]
    public async Task Export_contains_the_users_data_and_is_not_cached()
    {
        var (client, session, email) = await factory.SignedInClientAsync();
        using var _c = client;

        var response = await client.GetAsync(new Uri("/api/v1/me/export", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNotStored(response);
        Assert.StartsWith("merienel-brief-datos-", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'), StringComparison.Ordinal);
        var json = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains(email, json, StringComparison.Ordinal);
        Assert.Contains(session.User.Id.ToString(), json, StringComparison.Ordinal);
        Assert.DoesNotContain("tokenHash", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("passwordHash", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Deleting_the_account_requires_the_password_and_removes_everything()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();
        await client.RegisterAndVerifyAsync(factory, email);
        var login = await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email, StrongPassword));
        var session = (await login.Content.ReadFromJsonAsync<SessionResponse>(Ct))!;
        var refreshToken = login.RefreshCookieValue();
        client.DefaultRequestHeaders.Authorization = new("Bearer", session.AccessToken);

        var wrong = await DeleteAsync(client, "no es mi contraseña");
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        var deleted = await DeleteAsync(client, StrongPassword);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        await factory.WithDbAsync(async db =>
        {
            Assert.False(await db.Users.AnyAsync(u => u.Id == session.User.Id, Ct));
            Assert.False(await db.RefreshTokens.AnyAsync(t => t.UserId == session.User.Id, Ct));
            Assert.False(await db.UserPreferences.AnyAsync(p => p.UserId == session.User.Id, Ct));
        });
        // El refresh token de la cuenta borrada ya no abre sesión.
        using var replay = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.RefreshWithCookieAsync(refreshToken)).StatusCode);
        // El correo queda libre para registrarse de nuevo.
        await client.RegisterAndVerifyAsync(factory, email);
    }

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient client, string password) =>
        client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/me") { Content = JsonContent.Create(new DeleteAccountRequest(password)) }, Ct);
}
