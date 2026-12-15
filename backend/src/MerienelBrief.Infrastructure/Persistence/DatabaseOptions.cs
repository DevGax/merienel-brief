using System.ComponentModel.DataAnnotations;

namespace MerienelBrief.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Cadena de conexión de PostgreSQL. Solo por variable de entorno o user-secrets.</summary>
    [Required]
    public string ConnectionString { get; set; } = string.Empty;
}
