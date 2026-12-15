using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MerienelBrief.Api.Auth;

/// <summary>
/// Exige la cabecera <c>X-CSRF: 1</c> en los endpoints que usan la cookie de sesión. Un sitio ajeno no puede
/// enviarla sin una petición preflight CORS, que la API no autoriza (docs/SECURITY.md §1).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class RequireCsrfHeaderAttribute : ActionFilterAttribute
{
    public const string HeaderName = "X-CSRF";

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (context.HttpContext.Request.Headers[HeaderName] != "1")
        {
            context.Result = Problems.Result(StatusCodes.Status400BadRequest, "csrf-header-missing", "Falta la cabecera X-CSRF");
        }
    }
}

/// <summary>Respuestas con datos de usuario: nunca en cachés (docs/API.md).</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class NoStoreAttribute : ResultFilterAttribute
{
    public override void OnResultExecuting(ResultExecutingContext context)
    {
        context.HttpContext.Response.Headers.CacheControl = "private, no-store";
        context.HttpContext.Response.Headers.Pragma = "no-cache";
    }
}

internal static class ClaimsPrincipalExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue("sub"), out var id) ? id : throw new InvalidOperationException("Token sin identificador de usuario.");
}
