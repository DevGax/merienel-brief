using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Jobs;
using Quartz;

namespace MerienelBrief.Infrastructure.Scheduling;

/// <summary>
/// Encola un disparo manual en el JobStore compartido; lo ejecuta el Worker que lo adquiera. La clave del
/// trigger deriva de la petición: repetirla mientras está pendiente devuelve <c>false</c>.
/// </summary>
internal sealed class QuartzJobScheduler(ISchedulerFactory schedulers) : IJobScheduler
{
    public async Task<bool> TriggerAsync(JobKind kind, string requestId, Guid requestedBy, CancellationToken cancellationToken)
    {
        var scheduler = await schedulers.GetScheduler(cancellationToken);
        var jobKey = SchedulerSetup.JobKeyFor(kind);
        if (!await scheduler.Exists(jobKey, cancellationToken))
        {
            throw new JobNotRegisteredException($"El job «{jobKey}» aún no está registrado: arranca al menos un Worker.");
        }

        var data = new JobDataMap
        {
            [PipelineQuartzJob.RequestIdKey] = requestId,
            [PipelineQuartzJob.RequestedByKey] = requestedBy.ToString(),
        };
        try
        {
            await scheduler.TriggerJob(
                jobKey,
                new TriggerJobOptions
                {
                    Data = data,
                    RequestedBy = requestedBy.ToString(),
                    TriggerKey = new TriggerKey($"{jobKey.Name}-{requestId}", "manual"),
                },
                cancellationToken);
            return true;
        }
        catch (ObjectAlreadyExistsException)
        {
            return false;
        }
    }
}
