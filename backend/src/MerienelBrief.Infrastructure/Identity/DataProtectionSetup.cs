using System.Security.Cryptography.X509Certificates;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MerienelBrief.Infrastructure.Identity;

/// <summary>Cifrado de las claves de Data Protection en reposo (M9, ADR-032).</summary>
public sealed class DataProtectionKeyOptions
{
    public const string SectionName = "DataProtection";

    /// <summary>Si es <c>true</c> (producción), la API no arranca sin certificado.</summary>
    public bool RequireKeyEncryption { get; set; }

    /// <summary>PFX en Base64 con un certificado RSA y su clave privada. Solo por secreto, nunca en el repositorio.</summary>
    public string? CertificateBase64 { get; set; }

    public string? CertificatePassword { get; set; }

    /// <summary>Certificado anterior durante una rotación: solo descifra las claves que ya cifró.</summary>
    public string? PreviousCertificateBase64 { get; set; }

    public string? PreviousCertificatePassword { get; set; }
}

public static class DataProtectionSetup
{
    public const string ApplicationName = "merienel-brief";

    /// <summary>
    /// Claves en PostgreSQL (los enlaces de correo siguen valiendo tras reinicios y con varias instancias) y,
    /// con certificado, cifradas con él: quien lea la base o una copia de seguridad no puede usarlas para
    /// falsificar enlaces de verificación o de restablecimiento de contraseña.
    /// </summary>
    public static IDataProtectionBuilder AddMerienelDataProtection(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(DataProtectionKeyOptions.SectionName).Get<DataProtectionKeyOptions>() ?? new DataProtectionKeyOptions();
        var builder = services.AddDataProtection()
            .SetApplicationName(ApplicationName)
            .PersistKeysToDbContext<AppDbContext>();

        var current = Load(options.CertificateBase64, options.CertificatePassword, "DataProtection:CertificateBase64");
        if (current is null)
        {
            if (options.RequireKeyEncryption)
            {
                throw new InvalidOperationException(
                    "DataProtection:RequireKeyEncryption exige DataProtection:CertificateBase64 (PFX RSA en Base64; ver docs/OPERATIONS.md).");
            }

            return builder;
        }

        var previous = Load(options.PreviousCertificateBase64, options.PreviousCertificatePassword, "DataProtection:PreviousCertificateBase64");
        builder.ProtectKeysWithCertificate(current);
        builder.UnprotectKeysWithAnyCertificate(previous is null ? [current] : [current, previous]);
        return builder;
    }

    private static X509Certificate2? Load(string? base64, string? password, string setting)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64.Trim());
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException($"{setting} no es Base64 válido.", ex);
        }

        // Clave efímera: no se escribe en ningún almacén del sistema (la raíz del contenedor es de solo lectura).
        var certificate = X509CertificateLoader.LoadPkcs12(bytes, password, X509KeyStorageFlags.EphemeralKeySet);
        using var rsa = certificate.GetRSAPrivateKey();
        if (rsa is null)
        {
            certificate.Dispose();
            throw new InvalidOperationException($"{setting} debe ser un certificado RSA con su clave privada.");
        }

        return certificate;
    }
}
