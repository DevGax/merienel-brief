using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Application;
using MerienelBrief.Application.Admin;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Infrastructure;
using MerienelBrief.Infrastructure.AI;
using MerienelBrief.Infrastructure.Identity;
using MerienelBrief.Infrastructure.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Quartz;
using JobRunStatus = MerienelBrief.Domain.Jobs.JobRunStatus;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests.Pipeline;

/// <summary>
/// Criterio de aceptación de M5: dos planificadores en clúster sobre el mismo PostgreSQL (mismo nombre,
/// distinto id de instancia) no ejecutan dos veces un mismo disparo, respetan la exclusión de los jobs
/// <see cref="DisallowConcurrentExecutionAttribute"/> en todo el clúster y ejecutan los disparos
/// manuales que encola la API.
/// </summary>
[Collection(PipelineCollection.Name)]
public sealed class QuartzClusterTests(PipelineApiFactory factory) : IAsyncLifetime
{
    private readonly List<(IScheduler Scheduler, ServiceProvider Services)> _nodes = [];

    public async ValueTask InitializeAsync()
    {
        await factory.ResetPipelineAsync();
        ProbeJob.Reset();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var (scheduler, services) in _nodes)
        {
            await scheduler.Shutdown(waitForJobsToComplete: true);
            await services.DisposeAsync();
        }
    }

    [Fact]
    public async Task Two_clustered_nodes_never_run_the_same_fire_twice_nor_overlap_an_exclusive_job()
    {
        const int fires = 16;
        ProbeJob.Duration = TimeSpan.FromMilliseconds(500);
        var a = await StartNodeAsync("nodo-a");
        var job = JobBuilder.Create<ProbeJob>().WithIdentity($"sonda-{Guid.NewGuid():N}", "pruebas").Build();
        var trigger = TriggerBuilder.Create()
            .StartNow()
            .WithSimpleSchedule(s => s.WithInterval(TimeSpan.FromMilliseconds(100)).WithRepeatCount(fires - 1))
            .Build();
        await a.ScheduleJob(job, trigger, new ScheduleJobOptions(), Ct);

        // Fase 1: solo A. Fase 2: B arranca MIENTRAS A ejecuta (un nodo fuera de clúster «recuperaría» el
        // disparo en curso de A y rompería la exclusión) y ambos compiten. Fase 3: A en espera, B toma el relevo.
        await WaitUntilAsync(() => ProbeJob.Executions.Count >= 2 && ProbeJob.Running == 1, TimeSpan.FromSeconds(30));
        await StartNodeAsync("nodo-b");
        await WaitUntilAsync(() => ProbeJob.Executions.Count >= 8, TimeSpan.FromSeconds(30));
        await a.Standby(Ct);
        await WaitUntilAsync(() => ProbeJob.Executions.Count >= fires, TimeSpan.FromSeconds(60));
        await Task.Delay(TimeSpan.FromSeconds(2), Ct); // margen para que aflore cualquier duplicado tardío

        var executions = ProbeJob.Executions.ToList();
        Assert.Equal(fires, executions.Count);
        Assert.Equal(fires, executions.Select(e => e.Scheduled).Distinct().Count());
        Assert.Equal(1, ProbeJob.MaxConcurrent);
        Assert.Equal(["nodo-a", "nodo-b"], executions.Select(e => e.Node).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_manual_trigger_from_the_api_runs_once_on_one_node_and_repeating_it_is_idempotent()
    {
        await StartNodeAsync("nodo-a");
        await StartNodeAsync("nodo-b");
        var (admin, adminId) = await factory.ClientWithRoleAsync(SystemRoles.Admin);
        var key = $"manual-{Guid.NewGuid():N}";

        var first = await TriggerAsync(admin, "cleanup", key);
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.True((await first.Content.ReadFromJsonAsync<TriggerResult>(Ct))!.Accepted);

        JobRun? run = null;
        await WaitUntilAsync(async () =>
        {
            run = await factory.InScopeAsync(sp => sp.GetRequiredService<Application.Abstractions.IAppDbContext>().JobRuns.AsNoTracking()
                .SingleOrDefaultAsync(r => r.IdempotencyKey == PipelineJobs.ManualKey(key) && r.Status != JobRunStatus.Running));
            return run is not null;
        }, TimeSpan.FromSeconds(30));

        var again = await TriggerAsync(admin, "cleanup", key);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.False((await again.Content.ReadFromJsonAsync<TriggerResult>(Ct))!.Accepted);
        await Task.Delay(TimeSpan.FromSeconds(3), Ct);

        Assert.Equal((JobKind.Cleanup, JobTrigger.Manual, JobRunStatus.Succeeded, adminId), (run!.Kind, run.Trigger, run.Status, run.TriggeredBy!.Value));
        await factory.WithDbAsync(async db =>
        {
            Assert.Equal(1, await db.JobRuns.CountAsync(r => r.IdempotencyKey == PipelineJobs.ManualKey(key)));
            var audit = (await db.AuditLogs.Where(a => a.Action == "job.trigger" && a.EntityId == "cleanup").ToListAsync())
                .Where(a => a.After!.Contains(key, StringComparison.Ordinal))
                .ToList();
            Assert.Single(audit);
            Assert.Equal(adminId, audit[0].ActorId);
        });
    }

    [Fact]
    public async Task Triggering_before_any_worker_registered_the_job_is_503()
    {
        await factory.WithDbAsync(db => db.Database.ExecuteSqlRawAsync("TRUNCATE quartz.qrtz_job_details CASCADE"));
        var (admin, _) = await factory.ClientWithRoleAsync(SystemRoles.Admin);

        var response = await TriggerAsync(admin, "ingest", $"sin-worker-{Guid.NewGuid():N}");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("scheduler-not-ready", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Workers_register_the_three_pipeline_jobs_with_their_calendar_in_the_shared_store()
    {
        var node = await StartNodeAsync("nodo-a");

        foreach (var key in new[] { IngestSourcesJob.Key, ClusterStoriesJob.Key, CleanupJob.Key })
        {
            var detail = await node.GetJobDetail(key, Ct);
            Assert.NotNull(detail);
            Assert.True(detail.Durable);
            Assert.True(detail.ConcurrentExecutionDisallowed);
            var trigger = Assert.Single(await node.GetTriggersOfJob(key, Ct));
            Assert.IsAssignableFrom<ICronTrigger>(trigger);
        }

        Assert.True((await node.GetMetadata(Ct)).JobStoreClustered);
    }

    private static Task<HttpResponseMessage> TriggerAsync(HttpClient client, string job, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/jobs/{job}/trigger");
        request.Headers.Add("Idempotency-Key", key);
        return client.SendAsync(request, Ct);
    }

    /// <summary>Un «Worker» en este proceso: misma composición que el host real, con su propio id de instancia.</summary>
    [Fact]
    public async Task The_worker_heartbeat_tracks_the_scheduler_and_the_database()
    {
        var scheduler = await StartNodeAsync("nodo-latido");
        var services = _nodes.Single(n => n.Scheduler == scheduler).Services;
        var file = Path.Combine(Path.GetTempPath(), $"merienel-latido-{Guid.NewGuid():N}.alive");
        var heartbeat = new WorkerHeartbeat(
            services.GetRequiredService<ISchedulerFactory>(),
            services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new WorkerHeartbeatOptions { HeartbeatFile = file }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<WorkerHeartbeat>.Instance);
        try
        {
            Assert.True(await heartbeat.BeatAsync(Ct));
            Assert.True(File.Exists(file));

            // En espera (p. ej. a medio apagar) deja de estar sano y el fichero desaparece.
            await scheduler.Standby(Ct);
            Assert.False(await heartbeat.BeatAsync(Ct));
            Assert.False(File.Exists(file));

            await scheduler.Start(Ct);
            Assert.True(await heartbeat.BeatAsync(Ct));
        }
        finally
        {
            File.Delete(file);
        }
    }

    private async Task<IScheduler> StartNodeAsync(string instanceId)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = factory.ConnectionString,
            ["Editorial:TimeZone"] = "Europe/Madrid",
            ["Scheduler:IdleWaitSeconds"] = "1",

            // Calendario lejano: en estas pruebas solo cuentan los disparos que crean las propias pruebas.
            ["Scheduler:IngestCron"] = "0 0 0 1 1 ? 2099",
            ["Scheduler:ClusterCron"] = "0 0 0 1 1 ? 2099",
            ["Scheduler:CleanupCron"] = "0 0 0 1 1 ? 2099",
            ["Scheduler:TriageCron"] = "0 0 0 1 1 ? 2099",
            ["Scheduler:GenerateCron"] = "0 0 0 1 1 ? 2099",
            ["Scheduler:EvaluateCron"] = "0 0 0 1 1 ? 2099",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddApplication();
        services.AddInfrastructure(configuration);
        services.AddAiProvider(configuration, new Microsoft.Extensions.Hosting.Internal.HostingEnvironment { EnvironmentName = Microsoft.Extensions.Hosting.Environments.Development });
        services.AddMerienelScheduler(configuration, runJobs: true, o =>
        {
            o.InstanceId = instanceId;
            o.GenerateInstanceId = false;
        });
        services.AddSingleton<ISourceConnector>(factory.Sources);
        services.AddTransient<ProbeJob>();
        var provider = services.BuildServiceProvider();
        var scheduler = await provider.GetRequiredService<ISchedulerFactory>().GetScheduler(Ct);
        await scheduler.Start(Ct);
        _nodes.Add((scheduler, provider));
        return scheduler;
    }

    private static Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout) => WaitUntilAsync(() => Task.FromResult(condition()), timeout);

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "La condición no se cumplió a tiempo.");
            await Task.Delay(100, Ct);
        }
    }
}

/// <summary>Job sonda: registra cada ejecución (disparo programado, nodo) y la concurrencia máxima observada.</summary>
[DisallowConcurrentExecution]
public sealed class ProbeJob : IJob
{
    private static int _running;
    private static int _maxConcurrent;

    public static TimeSpan Duration { get; set; } = TimeSpan.FromMilliseconds(150);

    public static int Running => Volatile.Read(ref _running);

    public static ConcurrentQueue<(DateTimeOffset Scheduled, string Node)> Executions { get; } = new();

    public static int MaxConcurrent => Volatile.Read(ref _maxConcurrent);

    public static void Reset()
    {
        Executions.Clear();
        Volatile.Write(ref _running, 0);
        Volatile.Write(ref _maxConcurrent, 0);
        Duration = TimeSpan.FromMilliseconds(150);
    }

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var running = Interlocked.Increment(ref _running);
        int observed;
        while (running > (observed = Volatile.Read(ref _maxConcurrent)) && Interlocked.CompareExchange(ref _maxConcurrent, running, observed) != observed)
        {
        }

        try
        {
            await Task.Delay(Duration, cancellationToken);
        }
        finally
        {
            Interlocked.Decrement(ref _running);
            Executions.Enqueue((context.ScheduledFireTimeUtc ?? context.FireTimeUtc, context.Scheduler.SchedulerInstanceId));
        }
    }
}
