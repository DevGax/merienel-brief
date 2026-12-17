using MerienelBrief.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;

namespace MerienelBrief.Api.Auth;

/// <summary>
/// Distingue el 403 de «tienes el rol, pero tu sesión no ha pasado el segundo factor» (<c>mfa-required</c>), para
/// que el cliente lleve a configurarlo, del 403 de «no tienes el rol», que sigue igual.
/// </summary>
internal sealed class MfaRequiredResultHandler(IProblemDetailsService problems) : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler fallback = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authorizeResult);
        if (authorizeResult.Forbidden && authorizeResult.AuthorizationFailure is { } failure && OnlyMfaMissing(failure))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await problems.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = Problems.Create(
                    StatusCodes.Status403Forbidden,
                    "mfa-required",
                    "Necesitas la verificación en dos pasos",
                    "La mesa de redacción exige entrar con un código de tu app de autenticación. Actívala en tu perfil."),
            });
            return;
        }

        await fallback.HandleAsync(next, context, policy, authorizeResult);
    }

    private static bool OnlyMfaMissing(AuthorizationFailure failure)
    {
        var failed = failure.FailedRequirements.ToList();
        return failed.Count > 0
            && failed.All(r => r is ClaimsAuthorizationRequirement { ClaimType: AccessTokenIssuer.AmrClaim });
    }
}
