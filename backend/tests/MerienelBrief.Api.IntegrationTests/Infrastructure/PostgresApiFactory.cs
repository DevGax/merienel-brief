using MerienelBrief.Infrastructure.Email;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace MerienelBrief.Api.IntegrationTests.Infrastructure;

/// <summary>
/// API real contra un PostgreSQL real en contenedor (nunca EF InMemory, docs/TESTING.md).
/// Aplica las migraciones igual que el comando <c>--migrate</c>. El correo se captura en memoria.
/// </summary>
public class PostgresApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string PublicBaseUrl = "https://brief.test";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("merienel_test")
        .Build();

    public string ConnectionString => _postgres.GetConnectionString();

    /// <summary>
    /// Los hosts de las distintas colecciones se construyen de uno en uno. <c>Program</c> crea el
    /// logger de arranque de Serilog en el estático <c>Log.Logger</c> y cada host lo congela al
    /// construirse: dos a la vez se pisan («The logger is already frozen»). En producción hay un
    /// único host por proceso.
    /// </summary>
    private static readonly SemaphoreSlim HostStartup = new(1, 1);

    public CapturingEmailSender Mail { get; } = new();

    public virtual async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();

        await HostStartup.WaitAsync();
        try
        {
            _ = Services;
        }
        finally
        {
            HostStartup.Release();
        }

        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>Cliente sobre https para que viaje la cookie Secure del refresh token.</summary>
    public HttpClient CreateHttpsClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    public async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        await using var scope = Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:ConnectionString", _postgres.GetConnectionString());
        builder.UseSetting("Auth:PublicBaseUrl", PublicBaseUrl);
        builder.UseSetting("Smtp:Host", "smtp.invalid");
        builder.UseSetting("Smtp:FromAddress", "no-reply@brief.test");
        builder.UseSetting("RateLimiting:AuthStrictPermitsPerMinute", "100000");
        builder.UseSetting("RateLimiting:AuthSessionPermitsPerMinute", "100000");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(Mail);
            services.AddSingleton<IEmailSender>(Mail);
        });
        ConfigureOverrides(builder);
    }

    /// <summary>Punto de extensión para factorías especializadas (p. ej. reloj controlado).</summary>
    protected virtual void ConfigureOverrides(IWebHostBuilder builder)
    {
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<PostgresApiFactory>
{
    public const string Name = "api";
}
