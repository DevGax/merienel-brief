using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests.Auth;

[Collection(ApiCollection.Name)]
public sealed class SessionTests(PostgresApiFactory factory)
{
    [Fact]
    public async Task Refresh_requires_the_csrf_header()
    {
        var (client, _, _) = await factory.SignedInClientAsync();
        using var _c = client;

        var response = await client.PostEmptyAsync("/api/v1/auth/refresh", csrf: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.EndsWith("/csrf-header-missing", (await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct))!.Type, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refresh_without_a_session_cookie_returns_no_content()
    {
        using var client = factory.CreateHttpsClient();

        var response = await client.PostEmptyAsync("/api/v1/auth/refresh");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_issues_a_new_access_token()
    {
        var (client, first, _) = await factory.SignedInClientAsync();
        using var _c = client;

        var response = await client.PostEmptyAsync("/api/v1/auth/refresh");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var second = (await response.Content.ReadFromJsonAsync<SessionResponse>(Ct))!;
        Assert.NotEqual(first.AccessToken, second.AccessToken);
        Assert.NotNull(response.SetCookieHeader("mb_refresh"));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/api/v1/me", UriKind.Relative), Ct)).StatusCode);
    }

    [Fact]
    public async Task Reusing_a_rotated_token_revokes_the_whole_session()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();
        await client.RegisterAndVerifyAsync(factory, email);
        var login = await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email, StrongPassword));
        var stolen = login.RefreshCookieValue();

        // El usuario legítimo rota el token…
        Assert.Equal(HttpStatusCode.OK, (await client.PostEmptyAsync("/api/v1/auth/refresh")).StatusCode);

        // …y pasado el margen de carrera entre pestañas, alguien presenta el token antiguo.
        await factory.WithDbAsync(db => db.RefreshTokens
            .Where(t => t.RevokedAt != null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, t => t.RevokedAt!.Value.AddMinutes(-5)), Ct));
        using var attacker = factory.CreateHttpsClient();
        var reuse = await attacker.RefreshWithCookieAsync(stolen);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        // La sesión del usuario legítimo también queda revocada.
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostEmptyAsync("/api/v1/auth/refresh")).StatusCode);
    }

    [Fact]
    public async Task A_token_rotated_seconds_ago_is_treated_as_a_tab_race_not_as_theft()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();
        await client.RegisterAndVerifyAsync(factory, email);
        var login = await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email, StrongPassword));
        var old = login.RefreshCookieValue();
        Assert.Equal(HttpStatusCode.OK, (await client.PostEmptyAsync("/api/v1/auth/refresh")).StatusCode);

        using var otherTab = factory.CreateHttpsClient();
        var race = await otherTab.RefreshWithCookieAsync(old);

        Assert.Equal(HttpStatusCode.Unauthorized, race.StatusCode);
        Assert.Null(race.SetCookieHeader("mb_refresh"));
        Assert.Equal(HttpStatusCode.OK, (await client.PostEmptyAsync("/api/v1/auth/refresh")).StatusCode);
    }

    [Fact]
    public async Task Concurrent_refreshes_with_the_same_token_produce_a_single_new_session_token()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();
        await client.RegisterAndVerifyAsync(factory, email);
        var login = await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email, StrongPassword));
        var token = login.RefreshCookieValue();

        var clients = Enumerable.Range(0, 8).Select(_ => factory.CreateHttpsClient()).ToList();
        var responses = await Task.WhenAll(clients.Select(c => c.RefreshWithCookieAsync(token)));
        clients.ForEach(c => c.Dispose());

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
    }

    [Fact]
    public async Task Expired_refresh_token_is_rejected()
    {
        var (client, session, _) = await factory.SignedInClientAsync();
        using var _c = client;
        await factory.WithDbAsync(db => db.RefreshTokens
            .Where(t => t.UserId == session.User.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)), Ct));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostEmptyAsync("/api/v1/auth/refresh")).StatusCode);
    }

    [Fact]
    public async Task Rotation_keeps_the_absolute_session_lifetime_from_login()
    {
        var (client, session, _) = await factory.SignedInClientAsync();
        using var _c = client;
        // La sesión se abrió hace 29 días: rotar no la alarga otros 30.
        var loginExpiry = DateTimeOffset.UtcNow.AddDays(1);
        await factory.WithDbAsync(db => db.RefreshTokens
            .Where(t => t.UserId == session.User.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, loginExpiry), Ct));

        var refresh = await client.PostEmptyAsync("/api/v1/auth/refresh");

        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        await factory.WithDbAsync(async db =>
        {
            var active = await db.RefreshTokens.SingleAsync(t => t.UserId == session.User.Id && t.RevokedAt == null, Ct);
            Assert.Equal(loginExpiry, active.ExpiresAt, TimeSpan.FromMilliseconds(1));
        });
    }

    [Fact]
    public async Task Logout_revokes_the_session_and_clears_the_cookie()
    {
        var (client, session, _) = await factory.SignedInClientAsync();
        using var _c = client;

        var logout = await client.PostEmptyAsync("/api/v1/auth/logout");

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Contains("expires=", logout.SetCookieHeader("mb_refresh")!, StringComparison.OrdinalIgnoreCase);
        await factory.WithDbAsync(async db =>
            Assert.False(await db.RefreshTokens.AnyAsync(t => t.UserId == session.User.Id && t.RevokedAt == null, Ct)));
    }

    [Fact]
    public async Task Forgot_and_reset_password_revokes_all_sessions()
    {
        var (client, session, email) = await factory.SignedInClientAsync();
        using var _c = client;

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostJsonAsync("/api/v1/auth/forgot-password", new EmailRequest(email))).StatusCode);
        var mail = await factory.Mail.WaitForAsync(m => m.To == email && m.Subject.Contains("Restablece", StringComparison.Ordinal));
        Assert.Contains(PostgresApiFactory.PublicBaseUrl + "/restablecer-contrasena?u=", mail.TextBody, StringComparison.Ordinal);
        var (userId, token) = LinkParameters(mail.TextBody);

        var weak = await client.PostJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest(userId, token, "corta"));
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);

        const string newPassword = "otra frase nueva y larga 42";
        var reset = await client.PostJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest(userId, token, newPassword));
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        await factory.WithDbAsync(async db =>
            Assert.False(await db.RefreshTokens.AnyAsync(t => t.UserId == session.User.Id && t.RevokedAt == null, Ct)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email, StrongPassword))).StatusCode);
        await client.LoginAsync(email, newPassword);

        // El enlace no sirve dos veces.
        var again = await client.PostJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest(userId, token, "y otra frase más 77 x"));
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        await factory.Mail.WaitForAsync(m => m.To == email && m.Subject.Contains("ha cambiado", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Forgot_password_for_an_unknown_email_sends_nothing()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();

        var response = await client.PostJsonAsync("/api/v1/auth/forgot-password", new EmailRequest(email));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        await Task.Delay(300, Ct);
        Assert.Equal(0, factory.Mail.CountTo(email));
    }

    [Fact]
    public async Task Changing_the_password_keeps_this_session_and_closes_the_others()
    {
        var (client, session, email) = await factory.SignedInClientAsync();
        using var _c = client;
        using var otherDevice = factory.CreateHttpsClient();
        await otherDevice.LoginAsync(email);

        var wrong = await client.PostJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest("no es la actual", "nueva frase segura 2026"), csrf: true);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.True((await wrong.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct))!.Errors.ContainsKey("currentPassword"));

        var changed = await client.PostJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(StrongPassword, "nueva frase segura 2026"), csrf: true);
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.PostEmptyAsync("/api/v1/auth/refresh")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherDevice.PostEmptyAsync("/api/v1/auth/refresh")).StatusCode);
        Assert.NotEqual(Guid.Empty, session.User.Id);
    }

}
