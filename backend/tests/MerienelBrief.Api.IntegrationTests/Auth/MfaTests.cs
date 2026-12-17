using System.Net;
using System.Net.Http.Json;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests.Auth;

/// <summary>
/// Verificación en dos pasos (M10, hallazgo A1 de SECURITY_REVIEW.md, ADR-035): obligatoria para la mesa,
/// opcional para lectores, con códigos de recuperación, antirrepetición y restablecimiento por un Admin.
/// </summary>
[Collection(PipelineCollection.Name)]
public sealed class MfaTests(PipelineApiFactory factory)
{
    [Fact]
    public async Task The_desk_requires_a_second_factor_and_a_reader_can_opt_in()
    {
        var (reader, _) = await factory.ClientWithRoleAsync(SystemRoles.Reader);
        using var _r = reader;
        var status = await reader.GetFromJsonAsync<MfaStatus>("/api/v1/auth/mfa", Ct);
        Assert.Equal(new MfaStatus(false, false, 0), status);

        // Un lector sin rol de la mesa recibe el 403 de siempre, no «mfa-required».
        var denied = await reader.GetAsync("/api/v1/admin/articles", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.DoesNotContain("mfa-required", await denied.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        var (_, codes, session) = await reader.EnrollMfaAsync();
        Assert.Equal(MfaService.RecoveryCodeCount, codes.Count);
        Assert.True(session.User.MfaEnabled);
        Assert.Equal(new MfaStatus(true, false, MfaService.RecoveryCodeCount), await reader.GetFromJsonAsync<MfaStatus>("/api/v1/auth/mfa", Ct));
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/admin/articles", Ct)).StatusCode);

        var (editor, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        using var _e = editor;
        Assert.True((await editor.GetFromJsonAsync<MfaStatus>("/api/v1/auth/mfa", Ct))!.Required);
        Assert.Equal(HttpStatusCode.OK, (await editor.GetAsync("/api/v1/admin/articles", Ct)).StatusCode);
    }

    [Fact]
    public async Task Login_takes_a_code_after_the_password_rejects_replays_and_spends_recovery_codes_once()
    {
        var client = factory.CreateHttpsClient();
        using var _c = client;
        var email = NewEmail("dospasos");
        await client.RegisterAndVerifyAsync(factory, email);
        var first = await client.LoginAsync(email);
        client.DefaultRequestHeaders.Authorization = new("Bearer", first.AccessToken);
        var (key, codes, _) = await client.EnrollMfaAsync();
        client.DefaultRequestHeaders.Authorization = null;

        // La contraseña sola ya no da sesión ni cookie: da un reto.
        var passwordStep = await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email, StrongPassword));
        Assert.Null(passwordStep.SetCookieHeader("mb_refresh"));
        var challenge = (await passwordStep.Content.ReadFromJsonAsync<MfaChallengeResponse>(Ct))!;
        Assert.True(challenge.MfaRequired);

        var wrong = await client.PostJsonAsync("/api/v1/auth/login/mfa", new MfaLoginRequest(challenge.Challenge, "000000"));
        Assert.Equal("invalid-mfa-code", await ProblemCodeAsync(wrong, HttpStatusCode.Unauthorized));
        var tampered = await client.PostJsonAsync("/api/v1/auth/login/mfa", new MfaLoginRequest(challenge.Challenge[..^4] + "AAAA", MfaHelpers.Totp(key, 1)));
        Assert.Equal(HttpStatusCode.Unauthorized, tampered.StatusCode);

        var code = MfaHelpers.Totp(key, 1);
        var ok = await client.PostJsonAsync("/api/v1/auth/login/mfa", new MfaLoginRequest(challenge.Challenge, code));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.NotNull(ok.SetCookieHeader("mb_refresh"));
        Assert.True((await ok.Content.ReadFromJsonAsync<SessionResponse>(Ct))!.Mfa);

        // El mismo código no vale dos veces, aunque siga dentro de su ventana.
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginWithMfaAsync(email, code)).StatusCode);

        // Un código de recuperación entra una sola vez (con guion, sin él o en minúsculas).
        Assert.Equal(HttpStatusCode.OK, (await client.LoginWithMfaAsync(email, codes[0].ToLowerInvariant())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginWithMfaAsync(email, codes[0])).StatusCode);
        var session = await (await client.LoginWithMfaAsync(email, codes[1])).Content.ReadFromJsonAsync<SessionResponse>(Ct);
        client.DefaultRequestHeaders.Authorization = new("Bearer", session!.AccessToken);
        Assert.Equal(MfaService.RecoveryCodeCount - 2, (await client.GetFromJsonAsync<MfaStatus>("/api/v1/auth/mfa", Ct))!.RecoveryCodesLeft);
    }

    [Fact]
    public async Task Wrong_codes_count_towards_the_lockout_and_a_password_change_voids_pending_challenges()
    {
        var client = factory.CreateHttpsClient();
        using var _c = client;
        var email = NewEmail("bloqueo");
        var userId = await client.RegisterAndVerifyAsync(factory, email);
        client.DefaultRequestHeaders.Authorization = new("Bearer", (await client.LoginAsync(email)).AccessToken);
        var (key, _, _) = await client.EnrollMfaAsync();

        // Un reto pendiente caduca si cambia el sello de seguridad (p. ej., cambio de contraseña).
        var pending = await client.PasswordStepAsync(email);
        await factory.InScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<AppUser>>();
            return await users.UpdateSecurityStampAsync((await users.FindByIdAsync(userId.ToString()))!);
        });
        var stale = await client.PostJsonAsync("/api/v1/auth/login/mfa", new MfaLoginRequest(pending.Challenge, MfaHelpers.Totp(key, 1)));
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);

        // Cinco códigos erróneos bloquean la cuenta: después, ni el código correcto entra.
        var challenge = await client.PasswordStepAsync(email);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostJsonAsync("/api/v1/auth/login/mfa", new MfaLoginRequest(challenge.Challenge, $"99999{i}"))).StatusCode);
        }

        var locked = await client.PostJsonAsync("/api/v1/auth/login/mfa", new MfaLoginRequest(challenge.Challenge, MfaHelpers.Totp(key, -1)));
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
    }

    [Fact]
    public async Task Disabling_needs_password_and_code_and_takes_the_desk_away()
    {
        var (editor, editorId) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        using var _e = editor;
        var status = await editor.GetFromJsonAsync<MfaStatus>("/api/v1/auth/mfa", Ct);
        Assert.True(status!.Enabled);
        var key = await SharedKeyAsync(editorId);

        Assert.Equal(HttpStatusCode.BadRequest, (await editor.PostJsonAsync("/api/v1/auth/mfa/disable", new MfaDisableRequest("no es la contraseña 1", MfaHelpers.Totp(key, 1)), csrf: true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await editor.PostJsonAsync("/api/v1/auth/mfa/disable", new MfaDisableRequest(StrongPassword, "123456"), csrf: true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await editor.PostJsonAsync("/api/v1/auth/mfa/disable", new MfaDisableRequest(StrongPassword, MfaHelpers.Totp(key, 1)), csrf: false)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await editor.PostJsonAsync("/api/v1/auth/mfa/disable", new MfaDisableRequest(StrongPassword, MfaHelpers.Totp(key, 1)), csrf: true)).StatusCode);

        // El token en curso caduca solo, pero el siguiente ya no lleva el segundo factor.
        var refreshed = await (await editor.PostEmptyAsync("/api/v1/auth/refresh")).Content.ReadFromJsonAsync<SessionResponse>(Ct);
        Assert.False(refreshed!.Mfa);
        editor.DefaultRequestHeaders.Authorization = new("Bearer", refreshed.AccessToken);
        Assert.Equal("mfa-required", await ProblemCodeAsync(await editor.GetAsync("/api/v1/admin/articles", Ct), HttpStatusCode.Forbidden));
        await factory.WithDbAsync(async db =>
        {
            var actions = await db.AuditLogs.AsNoTracking().Where(a => a.EntityId == editorId.ToString()).Select(a => a.Action).ToListAsync(Ct);
            Assert.Contains("account.mfa-enabled", actions);
            Assert.Contains("account.mfa-disabled", actions);
            Assert.Equal(0, await db.UserTokens.CountAsync(t => t.UserId == editorId, Ct));
        });
    }

    [Fact]
    public async Task Recovery_codes_can_be_regenerated_and_the_old_ones_stop_working()
    {
        var client = factory.CreateHttpsClient();
        using var _c = client;
        var email = NewEmail("recuperacion");
        await client.RegisterAndVerifyAsync(factory, email);
        client.DefaultRequestHeaders.Authorization = new("Bearer", (await client.LoginAsync(email)).AccessToken);
        var (key, old, _) = await client.EnrollMfaAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostJsonAsync("/api/v1/auth/mfa/recovery-codes", new MfaCodeRequest(old[0]), csrf: true)).StatusCode);
        var response = await client.PostJsonAsync("/api/v1/auth/mfa/recovery-codes", new MfaCodeRequest(MfaHelpers.Totp(key, 1)), csrf: true);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var fresh = (await response.Content.ReadFromJsonAsync<RecoveryCodesResponse>(Ct))!.RecoveryCodes;
        Assert.Equal(MfaService.RecoveryCodeCount, fresh.Count);
        Assert.Empty(fresh.Intersect(old));

        using var other = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.LoginWithMfaAsync(email, old[2])).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await other.LoginWithMfaAsync(email, fresh[0])).StatusCode);
    }

    [Fact]
    public async Task An_admin_resets_someone_elses_second_factor_but_not_their_own()
    {
        var (admin, adminId) = await factory.ClientWithRoleAsync(SystemRoles.Admin);
        var (editor, editorId) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        using var _a = admin;
        using var _e = editor;

        var self = await admin.PostAsync($"/api/v1/admin/users/{adminId}/mfa/reset", null, Ct);
        Assert.Equal("cannot-modify-self", await ProblemCodeAsync(self, HttpStatusCode.UnprocessableEntity));

        var reset = await admin.PostAsync($"/api/v1/admin/users/{editorId}/mfa/reset", null, Ct);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.False((await reset.Content.ReadFromJsonAsync<AdminUserDto>(Ct))!.MfaEnabled);

        // Todas sus sesiones se cierran; al volver a entrar, solo con contraseña y sin acceso a la mesa.
        Assert.Equal(HttpStatusCode.Unauthorized, (await editor.PostEmptyAsync("/api/v1/auth/refresh")).StatusCode);
        var email = await factory.WithDbAsync(db => db.Users.Where(u => u.Id == editorId).Select(u => u.Email!).SingleAsync(Ct));
        var session = await editor.LoginAsync(email);
        Assert.False(session.Mfa);
        Assert.False(session.User.MfaEnabled);
        await factory.WithDbAsync(async db =>
            Assert.Equal(adminId, (await db.AuditLogs.AsNoTracking().SingleAsync(a => a.Action == "user.mfa-reset" && a.EntityId == editorId.ToString(), Ct)).ActorId));
    }

    [Fact]
    public async Task The_shared_key_and_recovery_codes_are_encrypted_at_rest()
    {
        var (editor, editorId) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        using var _e = editor;
        var key = await SharedKeyAsync(editorId);
        var stored = await factory.WithDbAsync(db => db.UserTokens.AsNoTracking().Where(t => t.UserId == editorId).ToListAsync(Ct));

        Assert.Equal(3, stored.Count); // secreto, códigos de recuperación y antirrepetición
        Assert.All(stored, t =>
        {
            Assert.StartsWith("dp1:", t.Value, StringComparison.Ordinal);
            Assert.DoesNotContain(key.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant(), t.Value!, StringComparison.OrdinalIgnoreCase);
        });
    }

    private Task<string> SharedKeyAsync(Guid userId) =>
        factory.InScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<AppUser>>();
            return (await users.GetAuthenticatorKeyAsync((await users.FindByIdAsync(userId.ToString()))!))!;
        });

    private static async Task<string> ProblemCodeAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.True(expected == response.StatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct);
        return problem.GetProperty("type").GetString()!.Split('/')[^1];
    }
}
