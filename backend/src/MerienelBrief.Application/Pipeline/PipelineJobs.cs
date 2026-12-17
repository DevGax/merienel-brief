using MerienelBrief.Domain.Jobs;

namespace MerienelBrief.Application.Pipeline;

/// <summary>Claves públicas de los jobs (<c>POST /admin/jobs/{jobKey}/trigger</c>) y su tipo de ejecución.</summary>
public static class PipelineJobs
{
    public static readonly IReadOnlyDictionary<string, JobKind> ByKey = new Dictionary<string, JobKind>(StringComparer.Ordinal)
    {
        ["ingest"] = JobKind.Ingest,
        ["cluster"] = JobKind.Cluster,
        ["cleanup"] = JobKind.Cleanup,
        ["triage"] = JobKind.Triage,
        ["generate"] = JobKind.Generate,
        ["evaluate"] = JobKind.Evaluate,
        ["prepare-edition"] = JobKind.PrepareEdition,
        ["publish-edition"] = JobKind.PublishEdition,
    };

    public static string KeyOf(JobKind kind) => ByKey.Single(p => p.Value == kind).Key;

    /// <summary>Clave de idempotencia de un disparo manual en <c>content_generation_runs</c>.</summary>
    public static string ManualKey(string requestId) => "manual:" + requestId;
}

/// <summary>Encola una ejecución manual en el planificador del clúster (la ejecuta un Worker).</summary>
public interface IJobScheduler
{
    /// <returns><c>false</c> si esa misma petición (misma clave) ya estaba encolada o ejecutada.</returns>
    Task<bool> TriggerAsync(JobKind kind, string requestId, Guid requestedBy, CancellationToken cancellationToken);
}

/// <summary>El planificador no conoce el job todavía (ningún Worker lo ha registrado).</summary>
public sealed class JobNotRegisteredException : Exception
{
    public JobNotRegisteredException()
    {
    }

    public JobNotRegisteredException(string message)
        : base(message)
    {
    }

    public JobNotRegisteredException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
