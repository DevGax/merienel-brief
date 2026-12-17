using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Infrastructure;
using MerienelBrief.Infrastructure.Identity;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests;

/// <summary>
/// Claves de Data Protection cifradas en reposo (M9, ADR-032). Cada prueba usa una base propia: en la
/// compartida ya hay claves sin cifrar, que el anillo de claves reutilizaría.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class DataProtectionKeyTests(PostgresApiFactory factory) : IAsyncLifetime
{
    private const string Purpose = "pruebas-cifrado-claves";
    private readonly string _database = $"dp_{Guid.NewGuid():N}";
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await ExecuteOnServerAsync($"CREATE DATABASE \"{_database}\"");
        _connectionString = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = _database, Pooling = false }.ConnectionString;
        await using var services = Build(null);
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync(Ct);
    }

    public async ValueTask DisposeAsync() => await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)");

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private static (string Base64, string Password) NewCertificate(string name)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        return (Convert.ToBase64String(certificate.Export(X509ContentType.Pkcs12, password)), password);
    }

    private ServiceProvider Build((string Base64, string Password)? current, (string Base64, string Password)? previous = null, bool require = false)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = _connectionString,
            ["DataProtection:RequireKeyEncryption"] = require.ToString(),
            ["DataProtection:CertificateBase64"] = current?.Base64,
            ["DataProtection:CertificatePassword"] = current?.Password,
            ["DataProtection:PreviousCertificateBase64"] = previous?.Base64,
            ["DataProtection:PreviousCertificatePassword"] = previous?.Password,
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddInfrastructure(configuration);
        services.AddMerienelDataProtection(configuration);
        return services.BuildServiceProvider();
    }

    private static IDataProtector Protector(ServiceProvider services) =>
        services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);

    private async Task<List<string>> StoredKeysAsync()
    {
        await using var services = Build(null);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().DataProtectionKeys.Select(k => k.Xml!).ToListAsync(Ct);
    }

    [Fact]
    public async Task With_a_certificate_keys_are_stored_encrypted_and_only_it_can_read_them()
    {
        var certificate = NewCertificate("merienel-dp-a");
        string token;
        await using (var services = Build(certificate))
        {
            token = Protector(services).Protect("enlace de verificación");
        }

        var key = Assert.Single(await StoredKeysAsync());
        Assert.Contains("encryptedSecret", key, StringComparison.Ordinal);
        Assert.DoesNotContain("<value>", key, StringComparison.Ordinal);

        // Otra instancia con el mismo certificado lee los enlaces; sin él, no.
        await using (var services = Build(certificate))
        {
            Assert.Equal("enlace de verificación", Protector(services).Unprotect(token));
        }

        await using (var services = Build(null))
        {
            Assert.ThrowsAny<CryptographicException>(() => Protector(services).Unprotect(token));
        }
    }

    [Fact]
    public async Task During_a_rotation_the_previous_certificate_still_reads_existing_keys()
    {
        var (old, next) = (NewCertificate("merienel-dp-vieja"), NewCertificate("merienel-dp-nueva"));
        string token;
        await using (var services = Build(old))
        {
            token = Protector(services).Protect("restablecer contraseña");
        }

        await using (var services = Build(next, previous: old))
        {
            Assert.Equal("restablecer contraseña", Protector(services).Unprotect(token));
        }

        await using (var services = Build(next))
        {
            Assert.ThrowsAny<CryptographicException>(() => Protector(services).Unprotect(token));
        }
    }

    [Fact]
    public void Production_refuses_to_start_without_a_certificate_and_rejects_bad_ones()
    {
        var missing = Assert.Throws<InvalidOperationException>(() => Build(null, require: true));
        Assert.Contains("RequireKeyEncryption", missing.Message, StringComparison.Ordinal);

        var invalid = Assert.Throws<InvalidOperationException>(() => Build(("esto no es base64", "x")));
        Assert.Contains("Base64", invalid.Message, StringComparison.Ordinal);
    }
}
