using System.ComponentModel.DataAnnotations;

namespace MerienelBrief.Infrastructure.Email;

public enum SmtpSecurity
{
    /// <summary>Sin cifrado (solo Mailpit en local).</summary>
    None,
    StartTls,
    SslOnConnect,
}

/// <summary>Sección <c>Smtp</c>. Usuario y contraseña solo por secreto/variable de entorno.</summary>
public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    [Required]
    public string Host { get; set; } = string.Empty;

    [Range(1, 65535)]
    public int Port { get; set; } = 587;

    public SmtpSecurity Security { get; set; } = SmtpSecurity.StartTls;

    public string? Username { get; set; }

    public string? Password { get; set; }

    [Required]
    [EmailAddress]
    public string FromAddress { get; set; } = string.Empty;

    public string FromName { get; set; } = "MERIENEL BRIEF";
}
