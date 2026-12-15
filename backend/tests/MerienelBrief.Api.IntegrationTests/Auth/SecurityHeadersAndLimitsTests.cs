using System.Net;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests.Auth;

[Collection(ApiCollection.Name)]
public sealed class SecurityHeadersAndLimitsTests(PostgresApiFactory factory)
{
    [Fact]
    public async Task Auth_endpoints_are_rate_limited_per_client()
    {
        using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:AuthStrictPermitsPerMinute", "3"));
        using var client = limited.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            statuses.Add((await client.PostJsonAsync("/api/v1/auth/login", new LoginRequest(NewEmail(), "da igual cuál sea"))).StatusCode);
        }

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests], statuses);
        var rejected = await client.PostJsonAsync("/api/v1/auth/forgot-password", new EmailRequest(NewEmail()));
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.RetryAfter is not null);
        Assert.Equal("application/problem+json", rejected.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Api_does_not_allow_cross_origin_requests()
    {
        using var client = factory.CreateHttpsClient();
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/refresh");
        preflight.Headers.Add("Origin", "https://malicioso.example");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "x-csrf");

        var response = await client.SendAsync(preflight, Ct);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
