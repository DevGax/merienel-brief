using System.ComponentModel.DataAnnotations;

namespace MerienelBrief.Application.Pipeline;

/// <summary>Parámetros del pipeline de ingesta (sección <c>Pipeline</c>).</summary>
public sealed class PipelineOptions
{
    public const string SectionName = "Pipeline";

    /// <summary>Máximo de entradas que se procesan por lectura de una fuente.</summary>
    [Range(1, 1000)]
    public int MaxItemsPerFetch { get; set; } = 200;

    /// <summary>Días por delante para los que se preparan efemérides.</summary>
    [Range(0, 31)]
    public int EphemerisLookaheadDays { get; set; } = 7;

    /// <summary>Similitud mínima de titulares (Jaccard de palabras) para agrupar dos entradas en la misma historia.</summary>
    [Range(0.1, 1.0)]
    public double ClusterSimilarityThreshold { get; set; } = 0.5;

    /// <summary>Entradas por ejecución de agrupamiento.</summary>
    [Range(1, 5000)]
    public int ClusterBatchSize { get; set; } = 500;

    [Range(1, 3650)]
    public int SourceItemRetentionDays { get; set; } = 30;

    [Range(1, 3650)]
    public int ReadingSessionRetentionDays { get; set; } = 90;

    /// <summary>Meses que se conserva el uso diario agregado (<c>daily_usage</c>), SECURITY.md §5.</summary>
    [Range(1, 120)]
    public int DailyUsageRetentionMonths { get; set; } = 13;

    /// <summary>Margen tras la caducidad antes de borrar un refresh token (sirve para detectar reutilización).</summary>
    [Range(0, 365)]
    public int ExpiredTokenGraceDays { get; set; } = 7;

    /// <summary>Una ejecución que lleva más de esto «en curso» se da por abandonada (nodo caído).</summary>
    [Range(1, 1440)]
    public int StaleRunMinutes { get; set; } = 120;
}
