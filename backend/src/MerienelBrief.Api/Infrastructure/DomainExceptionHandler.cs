using MerienelBrief.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MerienelBrief.Api.Infrastructure;

/// <summary>Traduce violaciones de reglas de dominio a 422 con ProblemDetails; el resto lo gestiona el manejador por defecto (500 sin detalles).</summary>
internal sealed class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DomainException domain)
        {
            return false;
        }

        httpContext.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Type = $"https://merienel-brief/problems/{domain.Code}",
                Title = "Regla de negocio incumplida",
                Detail = domain.Message,
            },
        });
    }
}
