using MerienelBrief.Application.Abstractions;
using MerienelBrief.Domain.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Application.Pipeline;

/// <summary>
/// Registro de ejecuciones (<c>content_generation_runs</c>). Abrir una ejecución es atómico e
/// idempotente: <c>INSERT … ON CONFLICT DO NOTHING</c> sobre (tipo, clave). Si dos nodos reciben el
/// mismo disparo, solo uno lo registra; el otro no hace nada.
/// </summary>
public sealed class JobRunLedger(IAppDbContext db, TimeProvider clock, IOptions<PipelineOptions> options)
{
    /// <returns>La ejecución abierta, o <c>null</c> si ese disparo ya se registró.</returns>
    public async Task<JobRun?> TryStartAsync(JobKind kind, JobTrigger trigger, string idempotencyKey, Guid? triggeredBy, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var run = JobRun.Start(Guid.CreateVersion7(), kind, trigger, idempotencyKey, triggeredBy, now);
        await AbandonStaleAsync(kind, now, cancellationToken);

        var inserted = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO app.content_generation_runs (id, kind, trigger, triggered_by, idempotency_key, status, started_at, items_in, items_out, error_summary)
            VALUES ({run.Id}, {kind.ToString()}, {trigger.ToString()}, {triggeredBy}, {run.IdempotencyKey}, {nameof(JobRunStatus.Running)}, {now}, 0, 0, '')
            ON CONFLICT (kind, idempotency_key) DO NOTHING
            """,
            cancellationToken);
        if (inserted == 0)
        {
            return null;
        }

        return await db.JobRuns.SingleAsync(r => r.Id == run.Id, cancellationToken);
    }

    public async Task FinishAsync(JobRun run, JobRunStatus status, int itemsIn, int itemsOut, string? errorSummary, string? details, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Finish(status, itemsIn, itemsOut, errorSummary, details, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Cierra como fallidas las ejecuciones de un nodo que cayó a mitad de trabajo.</summary>
    private Task<int> AbandonStaleAsync(JobKind kind, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var limit = now.AddMinutes(-options.Value.StaleRunMinutes);
        return db.JobRuns
            .Where(r => r.Kind == kind && r.Status == JobRunStatus.Running && r.StartedAt < limit)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(r => r.Status, JobRunStatus.Failed)
                    .SetProperty(r => r.FinishedAt, now)
                    .SetProperty(r => r.ErrorSummary, "Abandonada: el nodo que la ejecutaba no la terminó."),
                cancellationToken);
    }
}
