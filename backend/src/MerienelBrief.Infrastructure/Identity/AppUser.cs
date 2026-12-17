using MerienelBrief.Domain.Accounts;
using Microsoft.AspNetCore.Identity;

namespace MerienelBrief.Infrastructure.Identity;

/// <summary>Usuario de la aplicación (ASP.NET Core Identity con clave Guid, ADR-011).</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public string? DisplayName { get; set; }

    /// <summary>Zona horaria IANA vigente del usuario; determina su reinicio diario de lectura.</summary>
    public string TimeZone { get; set; } = "Europe/Madrid";

    /// <summary>Zona horaria solicitada que entra en vigor en <see cref="PendingTimeZoneEffectiveAt"/>.</summary>
    public string? PendingTimeZone { get; set; }

    public DateTimeOffset? PendingTimeZoneEffectiveAt { get; set; }

    /// <summary>Momento del último cambio solicitado (límite de un cambio cada 7 días).</summary>
    public DateTimeOffset? TimeZoneChangedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// Bloqueo administrativo (no confundir con el bloqueo por intentos fallidos de Identity, que se levanta
    /// al restablecer la contraseña): solo un Admin lo quita.
    /// </summary>
    public DateTimeOffset? BlockedAt { get; set; }

    public string? BlockedReason { get; set; }

    public TimeZoneSchedule TimeZoneSchedule
    {
        get => new(TimeZone, PendingTimeZone, PendingTimeZoneEffectiveAt, TimeZoneChangedAt);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            TimeZone = value.Current;
            PendingTimeZone = value.Pending;
            PendingTimeZoneEffectiveAt = value.PendingEffectiveAt;
            TimeZoneChangedAt = value.LastChangedAt;
        }
    }
}
