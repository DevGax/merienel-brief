using MerienelBrief.Application.Abstractions;
using MerienelBrief.Domain.Jobs;
using Microsoft.Extensions.Logging;

namespace MerienelBrief.Application.Pipeline;

/// <summary>
/// Punto de entrada de los jobs: abre la ejecución de forma idempotente, ejecuta el paso y la cierra
/// con su resultado. Un mismo disparo entregado dos veces (doble fire, reintento) se ignora.
/// </summary>
public sealed partial class PipelineRunner(
    IAppDbContext db,
    JobRunLedger ledger,
    IngestionService ingestion,
    ClusteringService clustering,
    CleanupService cleanup,
    TriageService triage,
    GenerationService generation,
    EvaluationService evaluation,
    Editions.EditionScheduleService editions,
    ILogger<PipelineRunner> logger)
{
    /// <returns>La ejecución terminada, o <c>null</c> si ese disparo ya se había procesado.</returns>
    public async Task<JobRun?> RunAsync(JobKind kind, JobTrigger trigger, string idempotencyKey, Guid? triggeredBy, CancellationToken cancellationToken)
    {
        var run = await ledger.TryStartAsync(kind, trigger, idempotencyKey, triggeredBy, cancellationToken);
        if (run is null)
        {
            LogDuplicate(logger, kind, idempotencyKey);
            return null;
        }

        try
        {
            var result = kind switch
            {
                JobKind.Ingest => await ingestion.IngestDueSourcesAsync(cancellationToken),
                JobKind.Cluster => await clustering.ClusterNewItemsAsync(cancellationToken),
                JobKind.Cleanup => await cleanup.RunAsync(cancellationToken),
                JobKind.Triage => await triage.RunAsync(run.Id, cancellationToken),
                JobKind.Generate => await generation.RunAsync(run.Id, cancellationToken),
                JobKind.Evaluate => await evaluation.RunAsync(run.Id, cancellationToken),
                JobKind.PrepareEdition => await editions.PrepareNextAsync(cancellationToken),
                JobKind.PublishEdition => await editions.PublishTodayAsync(cancellationToken),
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Tipo de ejecución sin implementar."),
            };
            await FinishAsync(run, result.Status, result.ItemsIn, result.ItemsOut, result.ErrorSummary, result.Details, cancellationToken);
            LogFinished(logger, kind, run.Status, run.ItemsIn, run.ItemsOut);
            return run;
        }
        catch (OperationCanceledException)
        {
            await TryRecordFailureAsync(run, "Cancelada: el nodo se estaba deteniendo.");
            throw;
        }
        catch (Exception ex)
        {
            LogFailed(logger, ex, kind);
            await TryRecordFailureAsync(run, ex.Message);
            throw;
        }
    }

    /// <summary>Si ni siquiera se puede cerrar la ejecución, queda «en curso» y se marcará abandonada; se conserva el error original.</summary>
    private async Task TryRecordFailureAsync(JobRun run, string error)
    {
        try
        {
            await FinishAsync(run, JobRunStatus.Failed, 0, 0, error, null, CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogCloseFailed(logger, ex, run.Id);
        }
    }

    /// <summary>El paso puede haber descartado los cambios pendientes: se vuelve a seguir la ejecución antes de cerrarla.</summary>
    private Task FinishAsync(JobRun run, JobRunStatus status, int itemsIn, int itemsOut, string? error, string? details, CancellationToken cancellationToken)
    {
        if (status == JobRunStatus.Failed)
        {
            db.ChangeTracker.Clear();
        }

        db.JobRuns.Attach(run);
        return ledger.FinishAsync(run, status, itemsIn, itemsOut, error, details, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Disparo duplicado de {Kind} ({Key}): ya registrado, no se repite")]
    private static partial void LogDuplicate(ILogger logger, JobKind kind, string key);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Kind} terminado: {Status}, {ItemsIn} → {ItemsOut}")]
    private static partial void LogFinished(ILogger logger, JobKind kind, JobRunStatus status, int itemsIn, int itemsOut);

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudo cerrar la ejecución {RunId}")]
    private static partial void LogCloseFailed(ILogger logger, Exception exception, Guid runId);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Kind} falló")]
    private static partial void LogFailed(ILogger logger, Exception exception, JobKind kind);
}
