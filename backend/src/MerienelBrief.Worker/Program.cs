using MerienelBrief.Application;
using MerienelBrief.Infrastructure;
using MerienelBrief.Infrastructure.AI;
using MerienelBrief.Infrastructure.Scheduling;
using Quartz;
using Serilog;

// Host del pipeline editorial: Quartz en clúster (JobStore en PostgreSQL) con los jobs de ingesta,
// agrupamiento, limpieza, triaje, generación y evaluación (docs/CONTENT_PIPELINE.md). Las llamadas a IA
// solo ocurren aquí, nunca en la API.
Log.Logger = new LoggerConfiguration().WriteTo.Console(formatProvider: System.Globalization.CultureInfo.InvariantCulture).CreateBootstrapLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);
    builder.Services.AddSerilog((services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddSourceConnectors(builder.Configuration);
    builder.Services.AddAiProvider(builder.Configuration, builder.Environment);
    builder.Services.AddMerienelScheduler(builder.Configuration, runJobs: true);

    // Al parar, espera a que terminen los jobs en curso (stop_grace_period en Compose).
    builder.Services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);

    // Latido para el HEALTHCHECK de la imagen (el Worker no expone HTTP; M9).
    builder.Services.AddOptions<WorkerHeartbeatOptions>()
        .Bind(builder.Configuration.GetSection(WorkerHeartbeatOptions.SectionName))
        .ValidateDataAnnotations()
        .ValidateOnStart();
    builder.Services.AddHostedService<WorkerHeartbeat>();

    await builder.Build().RunAsync();
    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "El Worker terminó de forma inesperada");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}
