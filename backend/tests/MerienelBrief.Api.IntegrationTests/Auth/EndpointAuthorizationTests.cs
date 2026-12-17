using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests.Auth;

/// <summary>
/// Recorre todos los endpoints registrados: deny-by-default significa que cualquier endpoint nuevo
/// exige autenticación salvo que figure en la lista explícita de públicos (docs/SECURITY.md §2).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed partial class EndpointAuthorizationTests(PostgresApiFactory factory)
{
    private static readonly HashSet<string> PublicEndpoints =
    [
        "* /health/live",
        "* /health/ready",
        "GET /api/v1/categories",
        "POST /api/v1/auth/register",
        "POST /api/v1/auth/verify-email",
        "POST /api/v1/auth/resend-verification",
        "POST /api/v1/auth/login",
        "POST /api/v1/auth/login/mfa",
        "POST /api/v1/auth/refresh",
        "POST /api/v1/auth/logout",
        "POST /api/v1/auth/forgot-password",
        "POST /api/v1/auth/reset-password",

        // Ruta comodín: responde 404 ProblemDetails a cualquier ruta inexistente.
        "* /{*path:nonfile}",
    ];

    [Fact]
    public void Only_the_expected_endpoints_are_anonymous()
    {
        var anonymous = Endpoints().Where(e => e.Anonymous).Select(e => e.Key).ToHashSet();

        Assert.Equal(PublicEndpoints.Order(StringComparer.Ordinal), anonymous.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Every_protected_endpoint_rejects_requests_without_a_token()
    {
        using var client = factory.CreateHttpsClient();
        var protectedEndpoints = Endpoints().Where(e => !e.Anonymous).ToList();
        Assert.NotEmpty(protectedEndpoints);

        foreach (var endpoint in protectedEndpoints)
        {
            using var request = new HttpRequestMessage(new HttpMethod(endpoint.Method == "*" ? "GET" : endpoint.Method), endpoint.SamplePath);
            request.Headers.Add("X-CSRF", "1");
            var response = await client.SendAsync(request, Ct);
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{endpoint.Key} respondió {(int)response.StatusCode}");
        }
    }

    /// <summary>
    /// Token bien formado, con emisor, audiencia y rol Admin correctos, pero firmado con otra clave.
    /// Se genera en la prueba (no como literal) para que el escaneo de secretos no lo confunda con uno real.
    /// </summary>
    [Fact]
    public async Task A_token_signed_with_another_key_is_rejected()
    {
        var forged = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "merienel-brief",
            Audience = "merienel-brief",
            Expires = DateTime.UtcNow.AddMinutes(10),
            Claims = new Dictionary<string, object> { ["sub"] = Guid.NewGuid().ToString(), ["role"] = "Admin" },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)), SecurityAlgorithms.HmacSha256),
        });
        using var client = factory.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new("Bearer", forged);

        var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private IEnumerable<(string Key, string Method, string SamplePath, bool Anonymous)> Endpoints()
    {
        var sources = factory.Services.GetRequiredService<IEnumerable<EndpointDataSource>>();
        foreach (var endpoint in sources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>())
        {
            var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods is { Count: > 0 } declared ? declared : ["*"];
            var template = "/" + endpoint.RoutePattern.RawText!.TrimStart('/');
            var anonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            foreach (var method in methods)
            {
                yield return ($"{method} {template}", method, RouteParameter().Replace(template, Guid.NewGuid().ToString()), anonymous);
            }
        }
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();
}
