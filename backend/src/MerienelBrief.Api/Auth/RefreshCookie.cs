using MerienelBrief.Infrastructure.Identity;

namespace MerienelBrief.Api.Auth;

/// <summary>
/// Cookie del refresh token: HttpOnly, Secure, SameSite=Strict y limitada a /api/v1/auth (docs/SECURITY.md §1).
/// El navegador la trata como segura también en http://localhost.
/// </summary>
internal static class RefreshCookie
{
    public const string Name = "mb_refresh";
    public const string Path = "/api/v1/auth";

    public static string? Read(HttpRequest request) =>
        request.Cookies.TryGetValue(Name, out var value) && !string.IsNullOrEmpty(value) ? value : null;

    public static void Write(HttpResponse response, IssuedRefreshToken token) =>
        response.Cookies.Append(Name, token.Value, Options(token.ExpiresAt));

    public static void Clear(HttpResponse response) =>
        response.Cookies.Delete(Name, Options(null));

    private static CookieOptions Options(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expires,
        IsEssential = true,
    };
}
