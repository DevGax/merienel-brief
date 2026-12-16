using System.ComponentModel.DataAnnotations;

namespace MerienelBrief.Infrastructure.Ingestion;

/// <summary>Cómo se presenta y se limita el cliente HTTP de ingesta (sección <c>Ingestion</c>).</summary>
public sealed class IngestionHttpOptions
{
    public const string SectionName = "Ingestion";

    /// <summary>
    /// URL pública de contacto que viaja en el User-Agent (CONTENT_PIPELINE §2.3; política de User-Agent
    /// de Wikimedia). Obligatoria: un cliente anónimo no lee fuentes de terceros.
    /// </summary>
    [Required]
    [Url]
    public string ContactUrl { get; set; } = string.Empty;

    [Range(5, 120)]
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>Tamaño máximo de una respuesta; por encima, la lectura falla.</summary>
    [Range(64 * 1024, 50 * 1024 * 1024)]
    public int MaxResponseBytes { get; set; } = 5 * 1024 * 1024;

    public string UserAgent => $"MerienelBrief/1.0 (+{ContactUrl})";
}
