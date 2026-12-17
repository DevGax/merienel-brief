using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MerienelBrief.Infrastructure.Identity;

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>
/// Emite access tokens JWT de vida corta. Solo lleva el id de usuario, sus roles y cómo se autenticó la sesión
/// (sin datos personales).
/// </summary>
public sealed class AccessTokenIssuer(IOptions<AuthOptions> options, JwtSigningKey signingKey, TimeProvider clock)
{
    public const string RoleClaim = "role";

    /// <summary>Métodos de autenticación de la sesión (RFC 8176): <c>pwd</c> siempre; <c>mfa</c> con segundo factor.</summary>
    public const string AmrClaim = "amr";

    public const string MfaMethod = "mfa";

    public AccessToken Issue(Guid userId, IEnumerable<string> roles, bool mfa = false)
    {
        var jwt = options.Value.Jwt;
        var now = clock.GetUtcNow();
        var expires = now.AddMinutes(jwt.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7().ToString()),
        };
        claims.AddRange(roles.Select(r => new Claim(RoleClaim, r)));
        claims.Add(new Claim(AmrClaim, "pwd"));
        if (mfa)
        {
            claims.Add(new Claim(AmrClaim, MfaMethod));
        }

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(signingKey.Key, SecurityAlgorithms.HmacSha256),
        });

        return new AccessToken(token, expires);
    }
}
