using System.Net;
using System.Threading.RateLimiting;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace MerienelBrief.Api.Auth;

/// <summary>Autenticación JWT, autorización deny-by-default, límites de peticiones y cabeceras de proxy.</summary>
internal static class AuthSetup
{
    public const string RequireEditor = nameof(RequireEditor);
    public const string RequireAdmin = nameof(RequireAdmin);
    public const string AuthStrictLimit = "auth-strict";
    public const string AuthSessionLimit = "auth-session";

    public static IServiceCollection AddMerienelAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>, JwtSigningKey>((bearer, auth, key) =>
            {
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = auth.Value.Jwt.Issuer,
                    ValidAudience = auth.Value.Jwt.Audience,
                    IssuerSigningKey = key.Key,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "sub",
                    RoleClaimType = AccessTokenIssuer.RoleClaim,
                };
            });

        // Deny by default: todo endpoint exige usuario autenticado salvo [AllowAnonymous] explícito (docs/SECURITY.md §2).
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(RequireEditor, p => p.RequireRole(SystemRoles.Editor, SystemRoles.Admin))
            .AddPolicy(RequireAdmin, p => p.RequireRole(SystemRoles.Admin));

        var limits = configuration.GetSection("RateLimiting");
        var strictPermits = limits.GetValue("AuthStrictPermitsPerMinute", 10);
        var sessionPermits = limits.GetValue("AuthSessionPermitsPerMinute", 60);
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(AuthStrictLimit, ctx => PerClientIp(ctx, strictPermits));
            options.AddPolicy(AuthSessionLimit, ctx => PerClientIp(ctx, sessionPermits));
            options.OnRejected = async (ctx, cancellationToken) =>
            {
                var response = ctx.HttpContext.Response;
                response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                await ctx.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = ctx.HttpContext,
                    ProblemDetails = Problems.Create(StatusCodes.Status429TooManyRequests, "too-many-requests", "Demasiados intentos", "Espera un momento antes de volver a intentarlo."),
                });
            };
        });

        // Detrás de Caddy: la IP real llega en X-Forwarded-For. Solo se confía en las redes configuradas.
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            foreach (var cidr in configuration.GetSection("Network:TrustedProxies").Get<string[]>() ?? [])
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(cidr));
            }
        });

        return services;
    }

    private static RateLimitPartition<string> PerClientIp(HttpContext ctx, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? IPAddress.None.ToString(),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
}
