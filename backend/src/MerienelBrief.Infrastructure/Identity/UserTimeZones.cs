using MerienelBrief.Application.Abstractions;
using MerienelBrief.Domain.Accounts;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Infrastructure.Identity;

internal sealed class UserTimeZones(AppDbContext db) : IUserTimeZones
{
    public async Task<TimeZoneSchedule> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var row = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.TimeZone, u.PendingTimeZone, u.PendingTimeZoneEffectiveAt, u.TimeZoneChangedAt })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new Application.Common.NotFoundException("user-not-found", "El usuario no existe.");
        return new TimeZoneSchedule(row.TimeZone, row.PendingTimeZone, row.PendingTimeZoneEffectiveAt, row.TimeZoneChangedAt);
    }
}
