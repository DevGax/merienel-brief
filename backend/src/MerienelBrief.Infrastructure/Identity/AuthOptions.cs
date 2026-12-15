using System.ComponentModel.DataAnnotations;

namespace MerienelBrief.Infrastructure.Identity;

/// <summary>Configuración de autenticación (sección <c>Auth</c>). La clave de firma llega solo por secreto/variable de entorno.</summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>URL pública de la aplicación web, para los enlaces de los correos (p. ej. https://brief.example.com).</summary>
    [Required]
    [Url]
    public string PublicBaseUrl { get; set; } = string.Empty;

    [Required]
    public JwtOptions Jwt { get; set; } = new();

    [Range(1, 365)]
    public int RefreshTokenDays { get; set; } = 30;

    [Range(1, 20)]
    public int MaxFailedAccessAttempts { get; set; } = 5;

    [Range(1, 1440)]
    public int LockoutMinutes { get; set; } = 15;

    [Range(1, 168)]
    public int EmailTokenLifespanHours { get; set; } = 24;
}

public sealed class JwtOptions
{
    [Required]
    public string Issuer { get; set; } = "merienel-brief";

    [Required]
    public string Audience { get; set; } = "merienel-brief";

    /// <summary>Clave HMAC en Base64 (≥ 32 bytes). Vacía solo en Development/Testing: se genera una efímera.</summary>
    public string SigningKey { get; set; } = string.Empty;

    [Range(1, 60)]
    public int AccessTokenMinutes { get; set; } = 10;
}
