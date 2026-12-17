using System.Globalization;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Jobs;
using Quartz;

namespace MerienelBrief.Infrastructure.Scheduling;

/// <summary>
/// Base de los jobs del pipeline. La clave de idempotencia sale del disparo: para el calendario,
/// trigger + hora programada (igual en todos los nodos); para un disparo manual, la clave de la petición.
/// Así un mismo disparo entregado dos veces se procesa una sola vez (<see cref="JobRunLedger"/>).
/// </summary>
public abstract class PipelineQuartzJob(PipelineRunner runner, JobKind kind) : IJob
{
    public const string RequestIdKey = "requestId";
    public const string RequestedByKey = "requestedBy";

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var data = context.MergedJobDataMap;
        var (trigger, key, requestedBy) = data.TryGetString(RequestIdKey, out var requestId) && !string.IsNullOrEmpty(requestId)
            ? (JobTrigger.Manual, PipelineJobs.ManualKey(requestId), Guid.TryParse(data.GetString(RequestedByKey), out var by) ? by : (Guid?)null)
            : (context.Recovering ? JobTrigger.Retry : JobTrigger.Schedule, ScheduleKey(context), (Guid?)null);

        try
        {
            await runner.RunAsync(kind, trigger, key, requestedBy, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Ya queda registrada como fallida; Quartz no la reintenta: la siguiente ejecución programada lo hará.
            throw new JobExecutionException(ex) { RefireImmediately = false };
        }
    }

    private static string ScheduleKey(IJobExecutionContext context)
    {
        var fireTime = context.ScheduledFireTimeUtc ?? context.FireTimeUtc;
        return $"schedule:{context.Trigger.Key}:{fireTime.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)}";
    }
}

[DisallowConcurrentExecution]
public sealed class IngestSourcesJob(PipelineRunner runner) : PipelineQuartzJob(runner, JobKind.Ingest)
{
    public static readonly JobKey Key = new("ingest", "pipeline");
}

[DisallowConcurrentExecution]
public sealed class ClusterStoriesJob(PipelineRunner runner) : PipelineQuartzJob(runner, JobKind.Cluster)
{
    public static readonly JobKey Key = new("cluster", "pipeline");
}

[DisallowConcurrentExecution]
public sealed class CleanupJob(PipelineRunner runner) : PipelineQuartzJob(runner, JobKind.Cleanup)
{
    public static readonly JobKey Key = new("cleanup", "pipeline");
}

[DisallowConcurrentExecution]
public sealed class TriageJob(PipelineRunner runner) : PipelineQuartzJob(runner, JobKind.Triage)
{
    public static readonly JobKey Key = new("triage", "pipeline");
}

[DisallowConcurrentExecution]
public sealed class GenerateArticlesJob(PipelineRunner runner) : PipelineQuartzJob(runner, JobKind.Generate)
{
    public static readonly JobKey Key = new("generate", "pipeline");
}

[DisallowConcurrentExecution]
public sealed class EvaluateArticlesJob(PipelineRunner runner) : PipelineQuartzJob(runner, JobKind.Evaluate)
{
    public static readonly JobKey Key = new("evaluate", "pipeline");
}

[DisallowConcurrentExecution]
public sealed class PrepareEditionJob(PipelineRunner runner) : PipelineQuartzJob(runner, JobKind.PrepareEdition)
{
    public static readonly JobKey Key = new("prepare-edition", "pipeline");
}

[DisallowConcurrentExecution]
public sealed class PublishEditionJob(PipelineRunner runner) : PipelineQuartzJob(runner, JobKind.PublishEdition)
{
    public static readonly JobKey Key = new("publish-edition", "pipeline");
}
