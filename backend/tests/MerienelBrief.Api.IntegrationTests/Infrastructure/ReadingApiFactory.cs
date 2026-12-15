using MerienelBrief.Infrastructure.Seed;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace MerienelBrief.Api.IntegrationTests.Infrastructure;

/// <summary>
/// API con reloj controlado (<see cref="TestClock"/>) y la edición de demostración publicada.
/// Los tokens de acceso duran un día de reloj de prueba para poder simular diez minutos de lectura
/// sin renovar sesión; la caducidad con el reloj de la aplicación tiene su propia prueba.
/// </summary>
public sealed class ReadingApiFactory : PostgresApiFactory
{
    public const int AccessTokenMinutes = 24 * 60;

    public TestClock Clock { get; } = new();

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DevEditionSeeder>().SeedAsync(DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime), CancellationToken.None);
    }

    protected override void ConfigureOverrides(IWebHostBuilder builder)
    {
        builder.UseSetting("Auth:Jwt:AccessTokenMinutes", AccessTokenMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:ReadingPermitsPerMinute", "100000");
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
    }
}

[CollectionDefinition(Name)]
public sealed class ReadingCollection : ICollectionFixture<ReadingApiFactory>
{
    public const string Name = "reading";
}
