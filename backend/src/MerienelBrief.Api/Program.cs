using MerienelBrief.Api;
using MerienelBrief.Api.Configuration;
using MerienelBrief.Infrastructure.Seed;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(formatProvider: System.Globalization.CultureInfo.InvariantCulture)
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.AddMerienelApi();

    var app = builder.Build();

    var migrate = args.Contains("--migrate", StringComparer.Ordinal);
    var seed = args.Contains("--seed-dev-edition", StringComparer.Ordinal);

    if (migrate)
    {
        // Las migraciones se aplican con un comando explícito, nunca al arrancar la API (docs/DATABASE.md).
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Log.Information("Aplicando migraciones de base de datos…");
        await db.Database.MigrateAsync();
        Log.Information("Migraciones aplicadas");
        if (!seed)
        {
            return 0;
        }
    }

    if (seed)
    {
        // Edición de demostración (docs/ROADMAP.md, M4): solo desarrollo y pruebas, nunca producción.
        if (app.Environment.IsProduction())
        {
            Log.Error("--seed-dev-edition está prohibido en producción");
            return 2;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var editorial = scope.ServiceProvider.GetRequiredService<IOptions<EditorialOptions>>().Value;
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(editorial.TimeZone);
        var editionDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        await scope.ServiceProvider.GetRequiredService<DevEditionSeeder>().SeedAsync(editionDate, CancellationToken.None);
        Log.Information("Edición de demostración lista para {EditionDate}", editionDate);
        return 0;
    }

    app.UseMerienelApi();
    await app.RunAsync();
    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "La API terminó de forma inesperada");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

/// <summary>Expuesto para WebApplicationFactory en las pruebas de integración.</summary>
public partial class Program;
