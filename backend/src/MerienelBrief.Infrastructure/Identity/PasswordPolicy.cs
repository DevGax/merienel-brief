using System.Reflection;
using Microsoft.AspNetCore.Identity;

namespace MerienelBrief.Infrastructure.Identity;

/// <summary>
/// Política de contraseñas (docs/SECURITY.md §1, NIST 800-63B): longitud 12–128, sin reglas de composición,
/// rechazo de contraseñas comunes (lista local, nada se envía a terceros) y de las que contienen
/// el nombre del servicio o la parte local del correo.
/// </summary>
internal sealed class PasswordPolicyValidator : IPasswordValidator<AppUser>
{
    public const int MinLength = 12;
    public const int MaxLength = 128;

    private static readonly Lazy<HashSet<string>> CommonPasswords = new(LoadCommonPasswords);

    public Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (password is null)
        {
            return Task.FromResult(IdentityResult.Failed(Error("PasswordRequired", "Escribe una contraseña.")));
        }

        var errors = new List<IdentityError>();
        if (password.Length > MaxLength)
        {
            errors.Add(Error("PasswordTooLong", $"La contraseña no puede superar los {MaxLength} caracteres."));
        }

        var normalized = password.Trim().ToLowerInvariant();
        if (CommonPasswords.Value.Contains(normalized) || IsRepetitive(normalized))
        {
            errors.Add(Error("PasswordTooCommon", "Esa contraseña es demasiado común o fácil de adivinar. Prueba con una frase que solo tú conozcas."));
        }

        if (normalized.Contains("merienel", StringComparison.Ordinal)
            || (user.Email?.Split('@')[0] is { Length: >= 4 } local && normalized.Contains(local.ToLowerInvariant(), StringComparison.Ordinal)))
        {
            errors.Add(Error("PasswordContainsContext", "La contraseña no debe contener tu correo ni el nombre del servicio."));
        }

        return Task.FromResult(errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed([.. errors]));
    }

    /// <summary>Un único carácter o una secuencia corta repetida («aaaaaaaaaaaa», «abcabcabcabc»).</summary>
    private static bool IsRepetitive(string value)
    {
        for (var period = 1; period <= 4; period++)
        {
            if (value.Length >= period * 3 && value.Select((c, i) => c == value[i % period]).All(x => x))
            {
                return true;
            }
        }

        return false;
    }

    private static HashSet<string> LoadCommonPasswords()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MerienelBrief.common-passwords.txt")
            ?? throw new InvalidOperationException("Falta el recurso common-passwords.txt");
        using var reader = new StreamReader(stream);
        var set = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            var entry = line.Trim();
            if (entry.Length > 0 && !entry.StartsWith('#'))
            {
                set.Add(entry.ToLowerInvariant());
            }
        }

        return set;
    }

    private static IdentityError Error(string code, string description) => new() { Code = code, Description = description };
}

/// <summary>Mensajes de Identity en español (solo los que pueden llegar al usuario).</summary>
internal sealed class SpanishIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError PasswordTooShort(int length) =>
        new() { Code = nameof(PasswordTooShort), Description = $"La contraseña debe tener al menos {length} caracteres." };

    public override IdentityError InvalidToken() =>
        new() { Code = nameof(InvalidToken), Description = "El enlace no es válido o ha caducado." };

    public override IdentityError PasswordMismatch() =>
        new() { Code = nameof(PasswordMismatch), Description = "La contraseña actual no es correcta." };

    public override IdentityError InvalidEmail(string? email) =>
        new() { Code = nameof(InvalidEmail), Description = "La dirección de correo no es válida." };

    public override IdentityError DuplicateEmail(string email) =>
        new() { Code = nameof(DuplicateEmail), Description = "No se ha podido completar el registro." };

    public override IdentityError DuplicateUserName(string userName) =>
        new() { Code = nameof(DuplicateUserName), Description = "No se ha podido completar el registro." };

    public override IdentityError ConcurrencyFailure() =>
        new() { Code = nameof(ConcurrencyFailure), Description = "Los datos han cambiado mientras tanto. Vuelve a intentarlo." };
}
