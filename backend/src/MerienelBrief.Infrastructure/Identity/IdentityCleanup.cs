using MerienelBrief.Application.Pipeline;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Infrastructure.Identity;

internal sealed class IdentityCleanup(AppDbContext db) : IIdentityCleanup
{
    public Task<int> PurgeExpiredRefreshTokensAsync(DateTimeOffset expiredBefore, CancellationToken cancellationToken) =>
        db.RefreshTokens.Where(t => t.ExpiresAt < expiredBefore).ExecuteDeleteAsync(cancellationToken);
}
