using System.ComponentModel.DataAnnotations;

namespace MerienelBrief.Infrastructure.Scheduling;

/// <summary>Planificador Quartz (sección <c>Scheduler</c>). Los cron se interpretan en la zona editorial.</summary>
public sealed class SchedulerOptions
{
    public const string SectionName = "Scheduler";

    /// <summary>Igual en todos los nodos: es el nombre del clúster.</summary>
    [Required]
    [StringLength(80)]
    public string InstanceName { get; set; } = "merienel-brief";

    /// <summary>Cada 30 minutos (CONTENT_PIPELINE §4); cada fuente respeta además su propio intervalo.</summary>
    [Required]
    public string IngestCron { get; set; } = "0 0/30 * * * ?";

    [Required]
    public string ClusterCron { get; set; } = "0 15 * * * ?";

    [Required]
    public string CleanupCron { get; set; } = "0 30 3 * * ?";

    /// <summary>Triaje con IA, cada hora tras el agrupamiento.</summary>
    [Required]
    public string TriageCron { get; set; } = "0 25 * * * ?";

    /// <summary>Generación a las 15:00 y 19:00 (hora editorial), para la edición del día siguiente.</summary>
    [Required]
    public string GenerateCron { get; set; } = "0 0 15,19 * * ?";

    /// <summary>Evaluación de lo generado, cada hora.</summary>
    [Required]
    public string EvaluateCron { get; set; } = "0 40 * * * ?";

    /// <summary>Preparación de la edición de mañana a las 21:00, para que un editor pueda revisarla (CONTENT_PIPELINE §4).</summary>
    [Required]
    public string PrepareEditionCron { get; set; } = "0 0 21 * * ?";

    /// <summary>Publicación de la edición del día a las 00:00 (hora editorial).</summary>
    [Required]
    public string PublishEditionCron { get; set; } = "0 0 0 * * ?";

    [Range(1, 300)]
    public int CheckinIntervalSeconds { get; set; } = 10;

    [Range(1, 600)]
    public int CheckinMisfireThresholdSeconds { get; set; } = 20;

    /// <summary>
    /// Cada cuánto consulta un nodo ocioso el JobStore: acota lo que tarda en empezar un disparo manual
    /// encolado desde la API (Quartz usa 30 s por defecto).
    /// </summary>
    [Range(1, 60)]
    public int IdleWaitSeconds { get; set; } = 10;

    [Range(1, 32)]
    public int MaxConcurrency { get; set; } = 4;
}
