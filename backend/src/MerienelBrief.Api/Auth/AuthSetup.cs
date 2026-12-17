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
    public const string ReadingLimit = "reading";
    public const string AdminLimit = "admin";
    public const string SearchLimit = "search";
    public const string RequireReader = nameof(RequireReader);

    public static IServiceCollection AddMerienelAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>, JwtSigningKey, TimeProvider>((bearer, auth, key, clock) =>
            {
                bearer.MapInboundClaims = false;
                // Un único reloj para emitir y validar tokens (el mismo que cobra el tiempo de lectura).
                bearer.TimeProvider = clock;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = auth.Value.Jwt.Issuer,
                    ValidAudience = auth.Value.Jwt.Audience,
                    IssuerSigningKey = key.Key,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "sub",
                    RoleClaimType = AccessTokenIssuer.RoleClaim,
                    LifetimeValidator = (notBefore, expires, _, parameters) => IsWithinLifetime(clock, notBefore, expires, parameters.ClockSkew),
                };
            });

        // Deny by default: todo endpoint exige usuario autenticado salvo [AllowAnonymous] explícito (docs/SECURITY.md §2).
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(RequireReader, p => p.RequireRole(SystemRoles.Reader, SystemRoles.Editor, SystemRoles.Admin))
            // Mesa de redacción y administración: además del rol, una sesión con segundo factor (M10, ADR-035).
            .AddPolicy(RequireEditor, p => p.RequireRole(SystemRoles.Editor, SystemRoles.Admin).RequireClaim(AccessTokenIssuer.AmrClaim, AccessTokenIssuer.MfaMethod))
            .AddPolicy(RequireAdmin, p => p.RequireRole(SystemRoles.Admin).RequireClaim(AccessTokenIssuer.AmrClaim, AccessTokenIssuer.MfaMethod));
        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, MfaRequiredResultHandler>();

        var limits = configuration.GetSection("RateLimiting");
        var strictPermits = limits.GetValue("AuthStrictPermitsPerMinute", 10);
        var sessionPermits = limits.GetValue("AuthSessionPermitsPerMinute", 60);
        var readingPermits = limits.GetValue("ReadingPermitsPerMinute", 60);
        var adminPermits = limits.GetValue("AdminPermitsPerMinute", 60);
        var searchPermits = limits.GetValue("SearchPermitsPerMinute", 30);
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(AuthStrictLimit, ctx => PerClientIp(ctx, strictPermits));
            options.AddPolicy(AuthSessionLimit, ctx => PerClientIp(ctx, sessionPermits));
            options.AddPolicy(ReadingLimit, ctx => PerUser(ctx, readingPermits));
            options.AddPolicy(AdminLimit, ctx => PerUser(ctx, adminPermits));
            options.AddPolicy(SearchLimit, ctx => PerUser(ctx, searchPermits));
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

    /// <summary>Vigencia del token con el reloj de la aplicación (inyectable en pruebas), con el margen configurado.</summary>
    internal static bool IsWithinLifetime(TimeProvider clock, DateTime? notBefore, DateTime? expires, TimeSpan skew)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return expires is { } exp
            && exp.ToUniversalTime() > now - skew
            && (notBefore is not { } nbf || nbf.ToUniversalTime() <= now + skew);
    }

    /// <summary>Por usuario autenticado (lectura): varias pestañas de una misma persona comparten cupo.</summary>
    private static RateLimitPartition<string> PerUser(HttpContext ctx, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.User.FindFirst("sub")?.Value ?? "ip:" + (ctx.Connection.RemoteIpAddress?.ToString() ?? IPAddress.None.ToString()),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
}
