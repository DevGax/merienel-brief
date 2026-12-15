using Microsoft.AspNetCore.Identity;

namespace MerienelBrief.Infrastructure.Identity;

/// <summary>Usuario de la aplicación (ASP.NET Core Identity con clave Guid, ADR-011).</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public string? DisplayName { get; set; }

    /// <summary>Zona horaria IANA del usuario; determina su reinicio diario de lectura.</summary>
    public string TimeZone { get; set; } = "Europe/Madrid";

    public DateTimeOffset? TimeZoneChangedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }
}
