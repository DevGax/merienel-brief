using MerienelBrief.Application.Common;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MerienelBrief.Api.Infrastructure;

/// <summary>
/// Traduce excepciones de aplicación a ProblemDetails: reglas de dominio → 422 (salvo el límite diario,
/// que es 403 <c>daily-limit-reached</c>, y el conflicto de versión de los ajustes, 409), recurso inexistente → 404, job sin Worker que lo registre → 503. El resto lo gestiona el manejador
/// por defecto (500 sin detalles).
/// </summary>
internal sealed class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public const string DailyLimitReached = "daily-limit-reached";
    public const string SettingsConflict = "settings-version-conflict";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, code, title, detail) = exception switch
        {
            DomainException { Code: DailyLimitReached } d => (StatusCodes.Status403Forbidden, d.Code, "Has completado tus diez minutos de hoy", d.Message),
            DomainException { Code: SettingsConflict } d => (StatusCodes.Status409Conflict, d.Code, "Conflicto de edición", d.Message),
            DomainException d => (StatusCodes.Status422UnprocessableEntity, d.Code, "Regla de negocio incumplida", d.Message),
            NotFoundException n => (StatusCodes.Status404NotFound, n.Code, "No encontrado", n.Message),
            JobNotRegisteredException j => (StatusCodes.Status503ServiceUnavailable, "scheduler-not-ready", "El planificador aún no está listo", j.Message),
            _ => (0, string.Empty, string.Empty, string.Empty),
        };
        if (status == 0)
        {
            return false;
        }

        httpContext.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Type = $"https://merienel-brief/problems/{code}",
                Title = title,
                Detail = detail,
            },
        });
    }
}
