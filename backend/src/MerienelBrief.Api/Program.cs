using MerienelBrief.Api;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(formatProvider: System.Globalization.CultureInfo.InvariantCulture)
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.AddMerienelApi();

    var app = builder.Build();

    if (args.Contains("--migrate", StringComparer.Ordinal))
    {
        // Las migraciones se aplican con un comando explícito, nunca al arrancar la API (docs/DATABASE.md).
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Log.Information("Aplicando migraciones de base de datos…");
        await db.Database.MigrateAsync();
        Log.Information("Migraciones aplicadas");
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
