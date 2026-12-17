using MerienelBrief.Api.Auth;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MerienelBrief.Api.Controllers;

/// <summary>Registro, verificación, acceso y sesión (docs/API.md, Auth).</summary>
[ApiController]
[Route("api/v1/auth")]
[Tags("Auth")]
[NoStore]
public sealed class AuthController(AccountService accounts) : ControllerBase
{
    private const string CheckYourEmail = "Si los datos son correctos, recibirás un correo con las instrucciones en unos minutos.";

    [AllowAnonymous]
    [EnableRateLimiting(AuthSetup.AuthStrictLimit)]
    [HttpPost("register")]
    [ProducesResponseType<AcceptedResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await accounts.RegisterAsync(new RegisterCommand(request.Email, request.Password, request.DisplayName, request.TimeZone), cancellationToken);
        return result.Succeeded ? Accepted(new AcceptedResponse(CheckYourEmail)) : Invalid(result);
    }

    [AllowAnonymous]
    [EnableRateLimiting(AuthSetup.AuthStrictLimit)]
    [HttpPost("verify-email")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> VerifyEmail(VerifyEmailRequest request) =>
        await accounts.VerifyEmailAsync(request.UserId, request.Token)
            ? NoContent()
            : Problems.Result(StatusCodes.Status400BadRequest, "invalid-or-expired-link", "El enlace no es válido o ha caducado", "Solicita un nuevo correo de verificación.");

    [AllowAnonymous]
    [EnableRateLimiting(AuthSetup.AuthStrictLimit)]
    [HttpPost("resend-verification")]
    [ProducesResponseType<AcceptedResponse>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ResendVerification(EmailRequest request)
    {
        await accounts.ResendVerificationAsync(request.Email);
        return Accepted(new AcceptedResponse(CheckYourEmail));
    }

    [AllowAnonymous]
    [EnableRateLimiting(AuthSetup.AuthStrictLimit)]
    [HttpPost("login")]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<MfaChallengeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await accounts.LoginAsync(request.Email, request.Password, Client(), cancellationToken);
        return result.Outcome switch
        {
            LoginOutcome.Success => Session(result.Session!),
            LoginOutcome.MfaRequired => Ok(new MfaChallengeResponse(true, result.Challenge!.Value, result.Challenge.ExpiresAt)),
            LoginOutcome.EmailNotVerified => Problems.Result(
                StatusCodes.Status403Forbidden, "email-not-verified", "Confirma tu correo", "Antes de entrar, confirma tu correo con el enlace que te enviamos."),
            _ => Problems.Result(
                StatusCodes.Status401Unauthorized, "invalid-credentials", "No hemos podido iniciar sesión", "El correo o la contraseña no son correctos, o la cuenta está bloqueada temporalmente."),
        };
    }

    /// <summary>
    /// Segundo paso del acceso con verificación en dos pasos: el reto de <c>/auth/login</c> y un código de la app o
    /// de recuperación. Los fallos cuentan para el bloqueo por intentos, como la contraseña.
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(AuthSetup.AuthStrictLimit)]
    [HttpPost("login/mfa")]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> LoginMfa(MfaLoginRequest request, CancellationToken cancellationToken)
    {
        var result = await accounts.CompleteMfaLoginAsync(request.Challenge, request.Code, Client(), cancellationToken);
        return result.Outcome == LoginOutcome.Success
            ? Session(result.Session!)
            : Problems.Result(
                StatusCodes.Status401Unauthorized, "invalid-mfa-code", "El código no es válido", "Revisa el código de tu app (cambia cada 30 segundos) o usa un código de recuperación. Si el acceso ha caducado, vuelve a escribir la contraseña.");
    }

    /// <summary>Rota el refresh token de la cookie. Sin cookie responde 204 (no hay sesión que recuperar).</summary>
    [AllowAnonymous]
    [EnableRateLimiting(AuthSetup.AuthSessionLimit)]
    [RequireCsrfHeader]
    [HttpPost("refresh")]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        if (RefreshCookie.Read(Request) is not { } presented)
        {
            return NoContent();
        }

        var (outcome, session) = await accounts.RefreshAsync(presented, Client(), cancellationToken);
        if (outcome == RefreshOutcome.Rotated && session is not null)
        {
            return Session(session);
        }

        // Ante reutilización se borra la cookie; ante una carrera entre pestañas se conserva
        // (la otra pestaña ya ha escrito la nueva).
        if (outcome == RefreshOutcome.Reused)
        {
            RefreshCookie.Clear(Response);
        }

        return Problems.Result(StatusCodes.Status401Unauthorized, "session-expired", "La sesión ha caducado", "Vuelve a iniciar sesión.");
    }

    [AllowAnonymous]
    [EnableRateLimiting(AuthSetup.AuthSessionLimit)]
    [RequireCsrfHeader]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (RefreshCookie.Read(Request) is { } presented)
        {
            await accounts.LogoutAsync(presented, cancellationToken);
        }

        RefreshCookie.Clear(Response);
        return NoContent();
    }

    [AllowAnonymous]
    [EnableRateLimiting(AuthSetup.AuthStrictLimit)]
    [HttpPost("forgot-password")]
    [ProducesResponseType<AcceptedResponse>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ForgotPassword(EmailRequest request)
    {
        await accounts.ForgotPasswordAsync(request.Email);
        return Accepted(new AcceptedResponse(CheckYourEmail));
    }

    [AllowAnonymous]
    [EnableRateLimiting(AuthSetup.AuthStrictLimit)]
    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await accounts.ResetPasswordAsync(request.UserId, request.Token, request.NewPassword, cancellationToken);
        if (!result.Succeeded)
        {
            return Invalid(result);
        }

        RefreshCookie.Clear(Response);
        return NoContent();
    }

    /// <summary>Cambia la contraseña y cierra las demás sesiones (la cookie identifica la actual).</summary>
    [EnableRateLimiting(AuthSetup.AuthStrictLimit)]
    [RequireCsrfHeader]
    [HttpPost("change-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, [FromServices] RefreshTokenService refreshTokens, CancellationToken cancellationToken)
    {
        Guid? currentSession = RefreshCookie.Read(Request) is { } presented ? await refreshTokens.FindFamilyAsync(presented, cancellationToken) : null;
        var result = await accounts.ChangePasswordAsync(User.GetUserId(), request.CurrentPassword, request.NewPassword, currentSession, cancellationToken);
        return result.Succeeded ? NoContent() : Invalid(result);
    }

    private OkObjectResult Session(SessionTokens session)
    {
        RefreshCookie.Write(Response, session.Refresh);
        return Ok(new SessionResponse(session.Access.Token, session.Access.ExpiresAt, session.User, session.Refresh.Mfa));
    }

    private static ObjectResult Invalid(AccountResult result) =>
        Problems.Validation(result.Errors.ToDictionary(e => e.Key, e => e.Value));

    private ClientInfo Client() =>
        new(HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());
}
