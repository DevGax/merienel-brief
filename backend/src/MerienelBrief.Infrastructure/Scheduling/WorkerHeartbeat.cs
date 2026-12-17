using System.ComponentModel.DataAnnotations;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Quartz;

namespace MerienelBrief.Infrastructure.Scheduling;

/// <summary>Latido del Worker (M9): fichero que el HEALTHCHECK de Docker comprueba por su fecha.</summary>
public sealed class WorkerHeartbeatOptions
{
    public const string SectionName = "Worker";

    /// <summary>Fichero del latido. En el contenedor, <c>/tmp</c> (tmpfs con la raíz en solo lectura).</summary>
    [Required]
    public string HeartbeatFile { get; set; } = Path.Combine(Path.GetTempPath(), "merienel-worker.alive");

    [Range(5, 300)]
    public int HeartbeatSeconds { get; set; } = 30;
}

/// <summary>
/// El Worker no expone HTTP. Cada <see cref="WorkerHeartbeatOptions.HeartbeatSeconds"/> comprueba que el
/// planificador de Quartz está arrancado (ni en espera ni apagado) y que PostgreSQL responde; si todo va bien
/// toca el fichero del latido y, si no, lo borra. El HEALTHCHECK de la imagen marca el contenedor como
/// no sano cuando el fichero falta o es antiguo (docs/OPERATIONS.md).
/// </summary>
public sealed partial class WorkerHeartbeat(
    ISchedulerFactory schedulers,
    IServiceScopeFactory scopes,
    IOptions<WorkerHeartbeatOptions> options,
    ILogger<WorkerHeartbeat> logger) : BackgroundService
{
    private bool? _lastHealthy;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // El primer latido espera un intervalo: Quartz arranca después que este servicio y, si no, el primer
        // resultado sería siempre «no sano» (el HEALTHCHECK tiene su periodo de gracia al arrancar).
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.HeartbeatSeconds));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await BeatAsync(stoppingToken);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        TryDelete(); // apagándose ya no está sano
    }

    /// <summary>Una comprobación: devuelve si el Worker está sano y deja el fichero en consonancia.</summary>
    public async Task<bool> BeatAsync(CancellationToken ct)
    {
        var healthy = false;
        try
        {
            var scheduler = await schedulers.GetScheduler(ct);
            if (await scheduler.GetStatus(ct) == SchedulerStatus.Running)
            {
                await using var scope = scopes.CreateAsyncScope();
                healthy = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.CanConnectAsync(ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogProbeFailed(logger, ex);
        }

        if (healthy)
        {
            var file = options.Value.HeartbeatFile;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            await File.WriteAllTextAsync(file, DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture), ct);
        }
        else
        {
            TryDelete();
        }

        if (healthy != _lastHealthy)
        {
            LogState(logger, healthy);
            _lastHealthy = healthy;
        }

        return healthy;
    }

    private void TryDelete()
    {
        try
        {
            File.Delete(options.Value.HeartbeatFile);
        }
        catch (IOException)
        {
            // Sin fichero o sin acceso: el HEALTHCHECK lo tratará como no sano igualmente.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Comprobación de salud del Worker fallida")]
    private static partial void LogProbeFailed(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Information, Message = "Salud del Worker: {Healthy}")]
    private static partial void LogState(ILogger logger, bool healthy);
}
