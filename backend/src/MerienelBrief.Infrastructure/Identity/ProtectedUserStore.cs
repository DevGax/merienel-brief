using System.Security.Cryptography;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MerienelBrief.Infrastructure.Identity;

/// <summary>
/// Almacén de Identity que cifra con Data Protection los valores de <c>identity.user_tokens</c>: el secreto TOTP,
/// los códigos de recuperación y el último código usado (M10, ADR-035). Con una copia de la base no basta para
/// generar códigos: hacen falta además las claves de Data Protection, cifradas a su vez con el certificado
/// (ADR-032). Un valor que no se puede descifrar se trata como inexistente.
/// </summary>
public sealed partial class ProtectedUserStore(
    AppDbContext context,
    IDataProtectionProvider protection,
    ILogger<ProtectedUserStore> logger,
    IdentityErrorDescriber? describer = null)
    : UserStore<AppUser, AppRole, AppDbContext, Guid>(context, describer)
{
    /// <summary>Proveedor y nombre internos de Identity para los códigos de recuperación (<c>UserStoreBase</c>).</summary>
    public const string InternalProvider = "[AspNetUserStore]";

    public const string RecoveryCodesTokenName = "RecoveryCodes";

    public const string AuthenticatorKeyTokenName = "AuthenticatorKey";

    private const string Prefix = "dp1:";

    private readonly IDataProtector protector = protection.CreateProtector("MerienelBrief.Identity.UserTokens.v1");

    public override Task SetTokenAsync(AppUser user, string loginProvider, string name, string? value, CancellationToken cancellationToken) =>
        base.SetTokenAsync(user, loginProvider, name, value is null ? null : Prefix + protector.Protect(value), cancellationToken);

    public override async Task<string?> GetTokenAsync(AppUser user, string loginProvider, string name, CancellationToken cancellationToken)
    {
        var stored = await base.GetTokenAsync(user, loginProvider, name, cancellationToken);
        if (stored is null || !stored.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            return protector.Unprotect(stored[Prefix.Length..]);
        }
        catch (CryptographicException)
        {
            LogUnreadable(logger, user.Id, loginProvider, name);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se puede descifrar el token {Provider}/{Name} del usuario {UserId}; se ignora")]
    private static partial void LogUnreadable(ILogger logger, Guid userId, string provider, string name);
}
