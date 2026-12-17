using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Jobs;

/// <summary>Procesos del pipeline: ingesta y limpieza (M5), IA (M6), edición y publicación (M7).</summary>
public enum JobKind
{
    Ingest,
    Cluster,
    Cleanup,
    Triage,
    Generate,
    Evaluate,
    PrepareEdition,
    PublishEdition,
}

public enum JobTrigger
{
    Schedule,
    Manual,
    Retry,
}

public enum JobRunStatus
{
    Running,
    Succeeded,
    PartiallySucceeded,
    Failed,
    Skipped,
}

/// <summary>
/// Registro de una ejecución (tabla <c>content_generation_runs</c>). La clave de idempotencia es
/// única por tipo: el mismo disparo nunca se procesa dos veces, aunque Quartz lo entregue dos veces.
/// </summary>
public sealed class JobRun
{
    public const int KeyMaxLength = 200;
    public const int ErrorMaxLength = 2000;

    private JobRun(Guid id) => Id = id;

    public Guid Id { get; private set; }

    public JobKind Kind { get; private set; }

    public JobTrigger Trigger { get; private set; }

    public Guid? TriggeredBy { get; private set; }

    public string IdempotencyKey { get; private set; } = string.Empty;

    public JobRunStatus Status { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public int ItemsIn { get; private set; }

    public int ItemsOut { get; private set; }

    public string ErrorSummary { get; private set; } = string.Empty;

    /// <summary>Detalle por fuente o por paso, en JSON.</summary>
    public string? Details { get; private set; }

    public static JobRun Start(Guid id, JobKind kind, JobTrigger trigger, string idempotencyKey, Guid? triggeredBy, DateTimeOffset now) =>
        new(id)
        {
            Kind = kind,
            Trigger = trigger,
            IdempotencyKey = Text.Require(idempotencyKey, KeyMaxLength, "idempotency_key"),
            TriggeredBy = triggeredBy,
            Status = JobRunStatus.Running,
            StartedAt = now,
        };

    public void Finish(JobRunStatus status, int itemsIn, int itemsOut, string? errorSummary, string? details, DateTimeOffset now)
    {
        if (Status != JobRunStatus.Running)
        {
            throw new DomainException("run-already-finished", "La ejecución ya terminó.");
        }

        if (status == JobRunStatus.Running)
        {
            throw new DomainException("invalid-run-status", "Una ejecución no puede terminar en curso.");
        }

        Status = status;
        ItemsIn = itemsIn;
        ItemsOut = itemsOut;
        var error = errorSummary?.Trim() ?? string.Empty;
        ErrorSummary = error.Length > ErrorMaxLength ? error[..ErrorMaxLength] : error;
        Details = details;
        FinishedAt = now;
    }
}
