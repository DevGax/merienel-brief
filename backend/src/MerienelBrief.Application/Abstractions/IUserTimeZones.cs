using MerienelBrief.Domain.Accounts;

namespace MerienelBrief.Application.Abstractions;

/// <summary>Zona horaria (y cambio programado) de un usuario: decide su día de lectura.</summary>
public interface IUserTimeZones
{
    Task<TimeZoneSchedule> GetAsync(Guid userId, CancellationToken cancellationToken);
}
