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
public sealed class RegistrationAndLoginTests(PostgresApiFactory factory)
{
    [Fact]
    public async Task Register_verify_login_and_read_profile()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();

        await client.RegisterAsync(email);

        // Antes de verificar el correo no se puede entrar.
        var early = await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email, StrongPassword));
        Assert.Equal(HttpStatusCode.Forbidden, early.StatusCode);
        Assert.EndsWith("/email-not-verified", (await early.Content.ReadFromJsonAsync<ProblemDetails>(Ct))!.Type, StringComparison.Ordinal);

        var mail = await factory.Mail.WaitForAsync(m => m.To == email);
        Assert.Contains(PostgresApiFactory.PublicBaseUrl + "/verificar-email?u=", mail.TextBody, StringComparison.Ordinal);
        var (userId, token) = LinkParameters(mail.TextBody);
        var verified = await client.PostJsonAsync("/api/v1/auth/verify-email", new VerifyEmailRequest(userId, token));
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);

        var login = await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email.ToUpperInvariant(), StrongPassword));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        AssertNotStored(login);
        var session = (await login.Content.ReadFromJsonAsync<SessionResponse>(Ct))!;
        Assert.Equal(["Reader"], session.User.Roles);
        Assert.InRange(session.AccessTokenExpiresAt, DateTimeOffset.UtcNow.AddMinutes(9), DateTimeOffset.UtcNow.AddMinutes(11));

        // La cookie del refresh token cumple docs/SECURITY.md §1.
        var cookie = login.SetCookieHeader("mb_refresh");
        Assert.NotNull(cookie);
        var attributes = cookie.ToLowerInvariant();
        Assert.Contains("httponly", attributes, StringComparison.Ordinal);
        Assert.Contains("secure", attributes, StringComparison.Ordinal);
        Assert.Contains("samesite=strict", attributes, StringComparison.Ordinal);
        Assert.Contains("path=/api/v1/auth", attributes, StringComparison.Ordinal);

        // El token no lleva datos personales: solo id y roles.
        var payload = DecodeJwtPayload(session.AccessToken);
        Assert.DoesNotContain(email, payload, StringComparison.OrdinalIgnoreCase);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        var me = await client.GetFromJsonAsync<Infrastructure.ProfileView>("/api/v1/me", Ct);
        Assert.Equal(email, me!.Email);
        Assert.Equal("Europe/Madrid", me.TimeZone);
    }

    [Fact]
    public async Task Verification_link_cannot_be_forged()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();
        await client.RegisterAsync(email);
        var (userId, _) = LinkParameters((await factory.Mail.WaitForAsync(m => m.To == email)).TextBody);

        var forged = await client.PostJsonAsync("/api/v1/auth/verify-email", new VerifyEmailRequest(userId, "Zm9yZ2Vk"));

        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        Assert.EndsWith("/invalid-or-expired-link", (await forged.Content.ReadFromJsonAsync<ProblemDetails>(Ct))!.Type, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Registering_an_existing_email_answers_the_same_and_notifies_the_owner()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();
        await client.RegisterAndVerifyAsync(factory, email);

        var again = await client.PostJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "otra frase distinta 99", null, "Europe/Madrid"));
        var fresh = await client.PostJsonAsync("/api/v1/auth/register", new RegisterRequest(NewEmail(), "otra frase distinta 99", null, "Europe/Madrid"));

        Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        Assert.Equal(await fresh.Content.ReadAsStringAsync(Ct), await again.Content.ReadAsStringAsync(Ct));
        await factory.Mail.WaitForAsync(m => m.To == email && m.Subject.Contains("Ya tienes una cuenta", StringComparison.Ordinal));

        // La contraseña original sigue siendo la válida.
        await client.LoginAsync(email);
        var normalized = email.ToUpperInvariant();
        await factory.WithDbAsync(async db =>
            Assert.Equal(1, await db.Users.CountAsync(u => u.NormalizedEmail == normalized, Ct)));
    }

    [Theory]
    [InlineData("corta", "al menos 12")]
    [InlineData("password1234", "demasiado común")]
    [InlineData("aaaaaaaaaaaaaaa", "demasiado común")]
    [InlineData("mi clave de merienel", "nombre del servicio")]
    public async Task Weak_passwords_are_rejected_with_a_field_error(string password, string expected)
    {
        using var client = factory.CreateHttpsClient();

        var response = await client.PostJsonAsync("/api/v1/auth/register", new RegisterRequest(NewEmail(), password, null, "Europe/Madrid"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct);
        Assert.Contains(problem!.Errors["password"], m => m.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Password_policy_errors_are_identical_for_existing_and_new_emails()
    {
        using var client = factory.CreateHttpsClient();
        var existing = NewEmail();
        await client.RegisterAndVerifyAsync(factory, existing);

        var forExisting = await client.PostJsonAsync("/api/v1/auth/register", new RegisterRequest(existing, "corta", null, "Europe/Madrid"));
        var forNew = await client.PostJsonAsync("/api/v1/auth/register", new RegisterRequest(NewEmail(), "corta", null, "Europe/Madrid"));

        Assert.Equal(forNew.StatusCode, forExisting.StatusCode);
        Assert.Equal(
            (await forNew.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct))!.Errors,
            (await forExisting.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct))!.Errors);
    }

    [Theory]
    [InlineData("no-es-un-correo", "Europe/Madrid", "email")]
    [InlineData("valido@example.com", "", "timeZone")]
    public async Task Invalid_input_returns_validation_problem(string email, string timeZone, string field)
    {
        using var client = factory.CreateHttpsClient();

        var response = await client.PostJsonAsync("/api/v1/auth/register", new RegisterRequest(email, StrongPassword, null, timeZone));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True((await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct))!.Errors.ContainsKey(field));
    }

    [Fact]
    public async Task Unknown_time_zone_is_rejected()
    {
        using var client = factory.CreateHttpsClient();

        var response = await client.PostJsonAsync("/api/v1/auth/register", new RegisterRequest(NewEmail(), StrongPassword, null, "Marte/Olympus"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_get_the_same_answer()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();
        await client.RegisterAndVerifyAsync(factory, email);

        var wrong = await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email, "no es mi contraseña"));
        var unknown = await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(NewEmail(), "no es mi contraseña"));

        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        var a = (await wrong.Content.ReadFromJsonAsync<ProblemDetails>(Ct))!;
        var b = (await unknown.Content.ReadFromJsonAsync<ProblemDetails>(Ct))!;
        Assert.Equal((a.Type, a.Title, a.Detail), (b.Type, b.Title, b.Detail));
        Assert.Null(wrong.SetCookieHeader("mb_refresh"));
    }

    [Fact]
    public async Task Account_is_locked_after_five_failed_attempts()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();
        await client.RegisterAndVerifyAsync(factory, email);

        for (var i = 0; i < 5; i++)
        {
            await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email, "intento fallido " + i));
        }

        var correct = await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email, StrongPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, correct.StatusCode);
    }

    [Fact]
    public async Task Resend_verification_answers_the_same_for_any_email()
    {
        using var client = factory.CreateHttpsClient();
        var pending = NewEmail();
        await client.RegisterAsync(pending);
        await factory.Mail.WaitForAsync(m => m.To == pending);

        var forPending = await client.PostJsonAsync("/api/v1/auth/resend-verification", new EmailRequest(pending));
        var forUnknown = await client.PostJsonAsync("/api/v1/auth/resend-verification", new EmailRequest(NewEmail()));

        Assert.Equal(HttpStatusCode.Accepted, forPending.StatusCode);
        Assert.Equal(await forUnknown.Content.ReadAsStringAsync(Ct), await forPending.Content.ReadAsStringAsync(Ct));
        await WaitUntilAsync(() => factory.Mail.CountTo(pending) == 2);
    }

    internal static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(25);
        }

        Assert.True(condition());
    }

    private static string DecodeJwtPayload(string jwt)
    {
        var part = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        part = part.PadRight(part.Length + ((4 - (part.Length % 4)) % 4), '=');
        return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(part));
    }
}
