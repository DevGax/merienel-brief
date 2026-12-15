using System.Security.Cryptography;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace MerienelBrief.Infrastructure.Identity;

/// <summary>
/// Clave de firma de los access tokens (HS256). En producción es obligatoria (≥ 256 bits) y el arranque
/// falla sin ella; en Development/Testing, si falta, se genera una efímera (los access tokens caducan
/// al reiniciar, la sesión continúa gracias al refresh token, que vive en BD).
/// </summary>
public sealed class JwtSigningKey
{
    public const int MinimumKeyBytes = 32;

    public JwtSigningKey(IOptions<AuthOptions> options, IHostEnvironment environment, ILogger<JwtSigningKey> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        var configured = options.Value.Jwt.SigningKey;

        byte[] bytes;
        if (string.IsNullOrWhiteSpace(configured))
        {
            if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
            {
                throw new InvalidOperationException("Falta Auth:Jwt:SigningKey (Base64, ≥ 32 bytes).");
            }

            bytes = RandomNumberGenerator.GetBytes(MinimumKeyBytes);
            JwtSigningKeyLog.EphemeralKey(logger);
        }
        else
        {
            bytes = Convert.FromBase64String(configured);
            if (bytes.Length < MinimumKeyBytes)
            {
                throw new InvalidOperationException($"Auth:Jwt:SigningKey debe tener al menos {MinimumKeyBytes} bytes.");
            }
        }

        Key = new SymmetricSecurityKey(bytes) { KeyId = Convert.ToHexString(SHA256.HashData(bytes))[..16] };
    }

    public SymmetricSecurityKey Key { get; }
}

internal static partial class JwtSigningKeyLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Auth:Jwt:SigningKey no configurada: se usa una clave efímera (solo desarrollo/pruebas)")]
    public static partial void EphemeralKey(ILogger logger);
}
