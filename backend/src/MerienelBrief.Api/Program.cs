using MerienelBrief.Api;
using MerienelBrief.Application.Common;
using MerienelBrief.Infrastructure.Identity;
using MerienelBrief.Infrastructure.Seed;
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

    // --grant-role <email> <Rol>: única forma de crear el primer administrador (auditada).
    var grant = Array.IndexOf(args, "--grant-role");
    if (grant >= 0)
    {
        if (grant + 2 >= args.Length)
        {
            Log.Error("Uso: --grant-role <email> <Reader|Editor|Admin>");
            return 2;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var granted = await scope.ServiceProvider.GetRequiredService<RoleAdministration>().GrantAsync(args[grant + 1], args[grant + 2], CancellationToken.None);
        Log.Information(granted ? "Rol {Role} concedido" : "La cuenta ya tenía el rol {Role}", args[grant + 2]);
        return 0;
    }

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
        var editionDate = scope.ServiceProvider.GetRequiredService<IEditorialCalendar>().Today();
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
