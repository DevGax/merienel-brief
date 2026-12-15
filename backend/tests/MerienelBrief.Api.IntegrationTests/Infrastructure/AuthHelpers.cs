using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using MerienelBrief.Api.Contracts;

namespace MerienelBrief.Api.IntegrationTests.Infrastructure;

public static partial class AuthHelpers
{
    public const string StrongPassword = "una frase larga y propia 7";

    public static string NewEmail(string prefix = "lector") => $"{prefix}.{Guid.NewGuid():N}@example.com";

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient client, string path, T body, bool csrf = false)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        if (csrf)
        {
            request.Headers.Add("X-CSRF", "1");
        }

        return client.SendAsync(request, Ct);
    }

    public static Task<HttpResponseMessage> PostEmptyAsync(this HttpClient client, string path, bool csrf = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (csrf)
        {
            request.Headers.Add("X-CSRF", "1");
        }

        return client.SendAsync(request, Ct);
    }

    public static async Task RegisterAsync(this HttpClient client, string email, string password = StrongPassword, string timeZone = "Europe/Madrid")
    {
        var response = await client.PostJsonAsync("/api/v1/auth/register", new RegisterRequest(email, password, "Lectora", timeZone));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    /// <summary>Extrae (u, t) del enlace de un correo.</summary>
    public static (Guid UserId, string Token) LinkParameters(string body)
    {
        var match = LinkRegex().Match(body);
        Assert.True(match.Success, "El correo no contiene un enlace con u= y t=");
        return (Guid.Parse(match.Groups["u"].Value), match.Groups["t"].Value);
    }

    public static async Task<Guid> RegisterAndVerifyAsync(this HttpClient client, PostgresApiFactory factory, string email, string password = StrongPassword)
    {
        ArgumentNullException.ThrowIfNull(factory);
        bool IsVerification(MerienelBrief.Infrastructure.Email.EmailMessage m) => m.To == email && m.Subject.Contains("Confirma", StringComparison.Ordinal);
        var previous = factory.Mail.Sent.Count(IsVerification);
        await client.RegisterAsync(email, password);
        var mail = await factory.Mail.WaitForAsync(IsVerification, previous);
        var (userId, token) = LinkParameters(mail.TextBody);
        var verified = await client.PostJsonAsync("/api/v1/auth/verify-email", new VerifyEmailRequest(userId, token));
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
        return userId;
    }

    public static async Task<SessionResponse> LoginAsync(this HttpClient client, string email, string password = StrongPassword)
    {
        var response = await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<SessionResponse>(Ct);
        Assert.NotNull(session);
        return session;
    }

    public static async Task<(HttpClient Client, SessionResponse Session, string Email)> SignedInClientAsync(this PostgresApiFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var client = factory.CreateHttpsClient();
        var email = NewEmail();
        await client.RegisterAndVerifyAsync(factory, email);
        var session = await client.LoginAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return (client, session, email);
    }

    /// <summary>Cache-Control: private, no-store (el orden lo normaliza HttpClient).</summary>
    public static void AssertNotStored(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        Assert.True(response.Headers.CacheControl is { NoStore: true, Private: true }, $"Cache-Control: {response.Headers.CacheControl}");
    }

    public static string RefreshCookieValue(this HttpResponseMessage response) =>
        response.SetCookieHeader("mb_refresh")!.Split(';')[0]["mb_refresh=".Length..];

    public static Task<HttpResponseMessage> RefreshWithCookieAsync(this HttpClient client, string refreshToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        request.Headers.Add("X-CSRF", "1");
        request.Headers.Add("Cookie", $"mb_refresh={refreshToken}");
        return client.SendAsync(request, Ct);
    }

    public static string? SetCookieHeader(this HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith(name + "=", StringComparison.Ordinal))
            : null;

    [GeneratedRegex(@"[?&]u=(?<u>[0-9a-fA-F-]{36})&t=(?<t>[A-Za-z0-9_-]+)")]
    private static partial Regex LinkRegex();
}
