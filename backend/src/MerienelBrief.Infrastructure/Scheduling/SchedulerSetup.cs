using MerienelBrief.Application.Common;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Quartz;

namespace MerienelBrief.Infrastructure.Scheduling;

/// <summary>
/// Quartz con JobStore en PostgreSQL (esquema <c>quartz</c>, tablas creadas por migración) y en clúster:
/// todos los nodos comparten <see cref="SchedulerOptions.InstanceName"/> y cada uno genera su propio
/// id. Un disparo lo ejecuta un único nodo (bloqueos de fila de Quartz) y los jobs son
/// <see cref="DisallowConcurrentExecutionAttribute"/> en todo el clúster.
/// </summary>
public static class SchedulerSetup
{
    public const string TablePrefix = AppDbContext.QuartzSchema + "." + AppDbContext.QuartzTablePrefix;

    /// <param name="runJobs">
    /// Worker: registra los jobs con su calendario y los ejecuta (con <c>AddQuartzHostedService</c>).
    /// API: solo encola disparos manuales en el JobStore; su planificador nunca arranca ni ejecuta nada.
    /// </param>
    /// <param name="configureScheduler">Ajustes extra del planificador (pruebas: id de instancia fijo).</param>
    public static IServiceCollection AddMerienelScheduler(
        this IServiceCollection services,
        IConfiguration configuration,
        bool runJobs,
        Action<QuartzSchedulerOptions>? configureScheduler = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddOptions<SchedulerOptions>()
            .Bind(configuration.GetSection(SchedulerOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => new[] { o.IngestCron, o.ClusterCron, o.CleanupCron, o.TriageCron, o.GenerateCron, o.EvaluateCron, o.PrepareEditionCron, o.PublishEditionCron }.All(c => CronExpression.TryParse(c, out _)), "Scheduler: expresión cron no válida.")
            .ValidateOnStart();

        var settings = configuration.GetSection(SchedulerOptions.SectionName).Get<SchedulerOptions>() ?? new SchedulerOptions();
        var connectionString = configuration.GetSection(DatabaseOptions.SectionName)[nameof(DatabaseOptions.ConnectionString)]
            ?? throw new InvalidOperationException("Database:ConnectionString es obligatoria para el planificador.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(configuration.GetSection(EditorialOptions.SectionName)[nameof(EditorialOptions.TimeZone)] ?? new EditorialOptions().TimeZone);

        services.AddQuartz(q =>
        {
            q.ConfigureScheduler(o =>
            {
                o.InstanceName = settings.InstanceName;
                o.GenerateInstanceId = true;
                o.IdleWaitTime = TimeSpan.FromSeconds(settings.IdleWaitSeconds);
                configureScheduler?.Invoke(o);
            });
            // Quartz va con el reloj del sistema, no con el TimeProvider de la aplicación (reloj de negocio,
            // controlado en pruebas): los disparos tienen que ocurrir en tiempo real.
            q.UseTimeProvider(TimeProvider.System);
            q.UseDefaultThreadPool(settings.MaxConcurrency);
            q.UsePersistentStore(store =>
            {
                store.UsePostgres(connectionString);
                store.UseSystemTextJsonSerializer();
                store.UseClustering(c =>
                {
                    c.CheckinInterval = TimeSpan.FromSeconds(settings.CheckinIntervalSeconds);
                    c.CheckinMisfireThreshold = TimeSpan.FromSeconds(settings.CheckinMisfireThresholdSeconds);
                });
                store.ConfigureStore(o =>
                {
                    o.TablePrefix = TablePrefix;

                    // El esquema lo crea la migración de EF (nunca Quartz al arrancar); aquí solo se comprueba.
                    o.SchemaProvisioning = SchemaProvisioning.Validate;
                });
            });

            if (runJobs)
            {
                Schedule<IngestSourcesJob>(q, IngestSourcesJob.Key, settings.IngestCron, zone, "Ingesta de fuentes con licencia");
                Schedule<ClusterStoriesJob>(q, ClusterStoriesJob.Key, settings.ClusterCron, zone, "Agrupamiento y deduplicación de historias");
                Schedule<CleanupJob>(q, CleanupJob.Key, settings.CleanupCron, zone, "Limpieza de datos caducados");
                Schedule<TriageJob>(q, TriageJob.Key, settings.TriageCron, zone, "Triaje con IA de historias y temas");
                Schedule<GenerateArticlesJob>(q, GenerateArticlesJob.Key, settings.GenerateCron, zone, "Generación de artículos con IA");
                Schedule<EvaluateArticlesJob>(q, EvaluateArticlesJob.Key, settings.EvaluateCron, zone, "Evaluación de calidad de artículos generados");
                Schedule<PrepareEditionJob>(q, PrepareEditionJob.Key, settings.PrepareEditionCron, zone, "Preparación de la edición de mañana");
                Schedule<PublishEditionJob>(q, PublishEditionJob.Key, settings.PublishEditionCron, zone, "Publicación de la edición del día");
            }
        });

        services.AddScoped<IJobScheduler, QuartzJobScheduler>();
        return services;
    }

    public static JobKey JobKeyFor(Domain.Jobs.JobKind kind) => kind switch
    {
        Domain.Jobs.JobKind.Ingest => IngestSourcesJob.Key,
        Domain.Jobs.JobKind.Cluster => ClusterStoriesJob.Key,
        Domain.Jobs.JobKind.Cleanup => CleanupJob.Key,
        Domain.Jobs.JobKind.Triage => TriageJob.Key,
        Domain.Jobs.JobKind.Generate => GenerateArticlesJob.Key,
        Domain.Jobs.JobKind.Evaluate => EvaluateArticlesJob.Key,
        Domain.Jobs.JobKind.PrepareEdition => PrepareEditionJob.Key,
        Domain.Jobs.JobKind.PublishEdition => PublishEditionJob.Key,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Job sin registrar."),
    };

    private static void Schedule<T>(IQuartzBuilder q, JobKey key, string cron, TimeZoneInfo zone, string description)
        where T : IJob
    {
        // Durable: el job sigue en el JobStore aunque no tenga triggers, para poder dispararlo a mano.
        q.AddJob<T>(j => j.WithIdentity(key).StoreDurably().WithDescription(description));
        q.AddTrigger(t => t
            .ForJob(key)
            .WithIdentity(key.Name, key.Group)
            .WithCronSchedule(cron, c => c.InTimeZone(zone).WithMisfireInstruction(CronTriggerMisfireInstruction.FireAndProceed)));
    }
}
