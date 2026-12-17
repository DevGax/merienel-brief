using MerienelBrief.Api.Auth;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MerienelBrief.Api.Controllers;

/// <summary>
/// Verificación en dos pasos de la propia cuenta (M10, ADR-035). Va bajo <c>/auth</c> porque activarla marca como
/// verificada la sesión actual, que se identifica por la cookie de refresco (su ruta es <c>/api/v1/auth</c>).
/// Accesible con cualquier rol y sin segundo factor previo: es donde se configura.
/// </summary>
[ApiController]
[Route("api/v1/auth/mfa")]
[Tags("Auth")]
[NoStore]
public sealed class MfaController(MfaService mfa) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<MfaStatus>(StatusCodes.Status200OK)]
    public Task<MfaStatus> Status() => mfa.StatusAsync(User.GetUserId());

    /// <summary>Genera un secreto nuevo para la app de autenticación. No se activa hasta confirmar un código.</summary>
    [EnableRateLimiting(AuthSetup.AuthStrictLimit)]
    [RequireCsrfHeader]
    [HttpPost("setup")]
    [ProducesResponseType<MfaSetup>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Setup()
    {
        var (outcome, setup) = await mfa.SetupAsync(User.GetUserId());
        return outcome == MfaOutcome.Done ? Ok(setup) : Failure(outcome);
    }

    /// <summary>Activa el segundo factor y devuelve los códigos de recuperación (solo esta vez).</summary>
    [EnableRateLimiting(AuthSetup.AuthStrictLimit)]
    [RequireCsrfHeader]
    [HttpPost("enable")]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Enable(MfaCodeRequest request, [FromServices] RefreshTokenService refreshTokens, CancellationToken cancellationToken)
    {
        Guid? currentSession = RefreshCookie.Read(Request) is { } presented ? await refreshTokens.FindFamilyAsync(presented, cancellationToken) : null;
        var result = await mfa.EnableAsync(User.GetUserId(), request.Code, currentSession, HttpContext.ToAuditActor(), cancellationToken);
        return result.Outcome == MfaOutcome.Done ? Ok(new RecoveryCodesResponse(result.RecoveryCodes!)) : Failure(result.Outcome);
    }

    /// <summary>Desactiva el segundo factor. Con rol de Editor o Admin, la mesa deja de estar accesible.</summary>
    [EnableRateLimiting(AuthSetup.AuthStrictLimit)]
    [RequireCsrfHeader]
    [HttpPost("disable")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Disable(MfaDisableRequest request, CancellationToken cancellationToken)
    {
        var result = await mfa.DisableAsync(User.GetUserId(), request.Password, request.Code, HttpContext.ToAuditActor(), cancellationToken);
        return result.Outcome == MfaOutcome.Done ? NoContent() : Failure(result.Outcome);
    }

    /// <summary>Sustituye los códigos de recuperación por diez nuevos (los anteriores dejan de valer).</summary>
    [EnableRateLimiting(AuthSetup.AuthStrictLimit)]
    [RequireCsrfHeader]
    [HttpPost("recovery-codes")]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RecoveryCodes(MfaCodeRequest request, CancellationToken cancellationToken)
    {
        var result = await mfa.RegenerateRecoveryCodesAsync(User.GetUserId(), request.Code, HttpContext.ToAuditActor(), cancellationToken);
        return result.Outcome == MfaOutcome.Done ? Ok(new RecoveryCodesResponse(result.RecoveryCodes!)) : Failure(result.Outcome);
    }

    private static ObjectResult Failure(MfaOutcome outcome) => outcome switch
    {
        MfaOutcome.InvalidCode => Problems.Result(StatusCodes.Status400BadRequest, "invalid-mfa-code", "El código no es válido", "Escribe el código de 6 dígitos que muestra ahora tu app."),
        MfaOutcome.WrongPassword => Problems.Result(StatusCodes.Status400BadRequest, "wrong-password", "La contraseña no es correcta"),
        MfaOutcome.AlreadyEnabled => Problems.Result(StatusCodes.Status409Conflict, "mfa-already-enabled", "La verificación en dos pasos ya está activada"),
        _ => Problems.Result(StatusCodes.Status409Conflict, "mfa-not-enabled", "La verificación en dos pasos no está activada"),
    };
}
