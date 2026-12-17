using MerienelBrief.Application.Abstractions;
using MerienelBrief.Domain.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Application.Pipeline;

/// <summary>Borra credenciales caducadas (la tabla de tokens es de infraestructura).</summary>
public interface IIdentityCleanup
{
    Task<int> PurgeExpiredRefreshTokensAsync(DateTimeOffset expiredBefore, CancellationToken cancellationToken);
}

/// <summary>
/// Limpieza diaria (CONTENT_PIPELINE §4): entradas de fuentes no usadas con más de 30 días, grupos
/// cerrados vacíos, sesiones de lectura de más de 90 días, uso diario de más de 13 meses y refresh tokens
/// caducados.
/// Nunca toca artículos, ediciones, el historial del lector ni la auditoría.
/// </summary>
public sealed class CleanupService(IAppDbContext db, IIdentityCleanup identity, TimeProvider clock, IOptions<PipelineOptions> options)
{
    public async Task<StepResult> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var settings = options.Value;

        var itemsBefore = now.AddDays(-settings.SourceItemRetentionDays);
        var items = await db.SourceItems
            .Where(i => i.Status != SourceItemStatus.Used && i.FetchedAt < itemsBefore)
            .ExecuteDeleteAsync(cancellationToken);

        var clusters = await db.StoryClusters
            .Where(c => c.Status == StoryClusterStatus.Closed && !db.SourceItems.Any(i => i.ClusterId == c.Id))
            .ExecuteDeleteAsync(cancellationToken);

        var sessionsBefore = now.AddDays(-settings.ReadingSessionRetentionDays);
        var sessions = await db.ReadingSessions
            .Where(s => s.StartedAt < sessionsBefore)
            .ExecuteDeleteAsync(cancellationToken);

        // El día de uso es la fecha local del lector; un día de margen cubre cualquier zona horaria.
        var usageBefore = DateOnly.FromDateTime(now.UtcDateTime).AddMonths(-settings.DailyUsageRetentionMonths).AddDays(-1);
        var usage = await db.DailyUsage
            .Where(u => u.UsageDate < usageBefore)
            .ExecuteDeleteAsync(cancellationToken);

        var tokens = await identity.PurgeExpiredRefreshTokensAsync(now.AddDays(-settings.ExpiredTokenGraceDays), cancellationToken);

        var total = items + clusters + sessions + usage + tokens;
        return StepResult.Done(total, total, new { sourceItems = items, storyClusters = clusters, readingSessions = sessions, dailyUsage = usage, refreshTokens = tokens });
    }
}
