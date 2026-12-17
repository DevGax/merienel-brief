using FluentValidation;
using MerienelBrief.Domain.Accounts;
using MerienelBrief.Infrastructure.Identity;

namespace MerienelBrief.Api.Contracts;

public sealed record RegisterRequest(string Email, string Password, string? DisplayName, string TimeZone);

public sealed record LoginRequest(string Email, string Password);

public sealed record EmailRequest(string Email);

public sealed record VerifyEmailRequest(Guid UserId, string Token);

public sealed record ResetPasswordRequest(Guid UserId, string Token, string NewPassword);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record DeleteAccountRequest(string Password);

public sealed record UpdateProfileRequest(string? DisplayName, string? TimeZone);

public sealed record PreferencesRequest(ThemePreference Theme, int FontScalePercent, bool ReducedMotion, IReadOnlyList<Guid> PreferredCategoryIds);

/// <param name="Mfa">La sesión superó el segundo factor (lo exigen las rutas de Editor y Admin).</param>
public sealed record SessionResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, UserSummary User, bool Mfa);

/// <summary>Respuesta de <c>/auth/login</c> cuando la cuenta tiene segundo factor: no hay sesión todavía.</summary>
public sealed record MfaChallengeResponse(bool MfaRequired, string Challenge, DateTimeOffset ExpiresAt);

public sealed record MfaLoginRequest(string Challenge, string Code);

public sealed record MfaCodeRequest(string Code);

public sealed record MfaDisableRequest(string Password, string Code);

public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

public sealed record AcceptedResponse(string Message);

internal static class Rules
{
    public const int EmailMaxLength = 256;

    public static IRuleBuilderOptions<T, string> ValidEmail<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty().WithMessage("Escribe tu correo.")
        .MaximumLength(EmailMaxLength).WithMessage("El correo es demasiado largo.")
        .EmailAddress().WithMessage("La dirección de correo no es válida.");

    /// <summary>Código de 6 dígitos de la app o código de recuperación (<c>XXXXX-XXXXX</c>).</summary>
    public static IRuleBuilderOptions<T, string> MfaCode<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty().WithMessage("Escribe el código.")
        .MaximumLength(32).WithMessage("El código es demasiado largo.");

    public static IRuleBuilderOptions<T, string> PresentPassword<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty().WithMessage("Escribe la contraseña.")
        .MaximumLength(PasswordPolicyLimits.MaxLength).WithMessage("La contraseña es demasiado larga.");

    public static IRuleBuilderOptions<T, string> EmailToken<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty().WithMessage("Falta el código del enlace.")
        .MaximumLength(2048).WithMessage("El enlace no es válido.");
}

/// <summary>Límites de contraseña visibles para la capa HTTP (la política completa vive en Identity).</summary>
internal static class PasswordPolicyLimits
{
    public const int MaxLength = 128;
}

internal sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.Password).PresentPassword();
        RuleFor(r => r.DisplayName).MaximumLength(AccountService.DisplayNameMaxLength).WithMessage("El nombre es demasiado largo.");
        RuleFor(r => r.TimeZone).NotEmpty().WithMessage("Falta la zona horaria.").MaximumLength(64);
    }
}

internal sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.Password).PresentPassword();
    }
}

internal sealed class EmailRequestValidator : AbstractValidator<EmailRequest>
{
    public EmailRequestValidator() => RuleFor(r => r.Email).ValidEmail();
}

internal sealed class VerifyEmailRequestValidator : AbstractValidator<VerifyEmailRequest>
{
    public VerifyEmailRequestValidator()
    {
        RuleFor(r => r.UserId).NotEmpty().WithMessage("El enlace no es válido.");
        RuleFor(r => r.Token).EmailToken();
    }
}

internal sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(r => r.UserId).NotEmpty().WithMessage("El enlace no es válido.");
        RuleFor(r => r.Token).EmailToken();
        RuleFor(r => r.NewPassword).PresentPassword();
    }
}

internal sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(r => r.CurrentPassword).PresentPassword();
        RuleFor(r => r.NewPassword).PresentPassword();
    }
}

internal sealed class MfaLoginRequestValidator : AbstractValidator<MfaLoginRequest>
{
    public MfaLoginRequestValidator()
    {
        RuleFor(r => r.Challenge).NotEmpty().MaximumLength(2_000);
        RuleFor(r => r.Code).MfaCode();
    }
}

internal sealed class MfaCodeRequestValidator : AbstractValidator<MfaCodeRequest>
{
    public MfaCodeRequestValidator() => RuleFor(r => r.Code).MfaCode();
}

internal sealed class MfaDisableRequestValidator : AbstractValidator<MfaDisableRequest>
{
    public MfaDisableRequestValidator()
    {
        RuleFor(r => r.Password).PresentPassword();
        RuleFor(r => r.Code).MfaCode();
    }
}

internal sealed class DeleteAccountRequestValidator : AbstractValidator<DeleteAccountRequest>
{
    public DeleteAccountRequestValidator() => RuleFor(r => r.Password).PresentPassword();
}

internal sealed class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(r => r.DisplayName).MaximumLength(AccountService.DisplayNameMaxLength).WithMessage("El nombre es demasiado largo.");
        RuleFor(r => r.TimeZone).MaximumLength(64);
    }
}

internal sealed class PreferencesRequestValidator : AbstractValidator<PreferencesRequest>
{
    public PreferencesRequestValidator()
    {
        RuleFor(r => r.Theme).IsInEnum().WithMessage("Tema no válido.");
        RuleFor(r => r.FontScalePercent)
            .InclusiveBetween(UserPreferences.MinFontScalePercent, UserPreferences.MaxFontScalePercent)
            .WithMessage($"El tamaño de letra debe estar entre el {UserPreferences.MinFontScalePercent} % y el {UserPreferences.MaxFontScalePercent} %.");
        RuleFor(r => r.PreferredCategoryIds).NotNull().Must(ids => ids.Count <= 50).WithMessage("Demasiadas categorías.");
    }
}
