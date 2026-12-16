using MerienelBrief.Application.AI;
using MerienelBrief.Domain.AI;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MerienelBrief.Infrastructure.AI;

/// <summary>
/// Escribe y consulta <c>ai_usage_records</c> en su propio contexto: el gasto queda registrado aunque la
/// transacción del artículo se descarte, y no arrastra cambios pendientes del servicio que llama.
/// </summary>
internal sealed class AiUsageLedger(IServiceScopeFactory scopes) : IAiUsageLedger
{
    public async Task RecordAsync(AiUsageRecord record, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AiUsageRecords.Add(record);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<decimal> SpentSinceAsync(DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.AiUsageRecords.Where(r => r.CreatedAt >= since).SumAsync(r => r.EstimatedCostUsd, cancellationToken);
    }

    public async Task<int> CallsInRunAsync(Guid runId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.AiUsageRecords.CountAsync(r => r.RunId == runId && r.Outcome != AiOutcome.BudgetExceeded, cancellationToken);
    }
}
