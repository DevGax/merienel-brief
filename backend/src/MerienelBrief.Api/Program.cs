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
        try
        {
            var granted = await scope.ServiceProvider.GetRequiredService<RoleAdministration>().GrantAsync(args[grant + 1], args[grant + 2], CancellationToken.None);
            Log.Information(granted ? "Rol {Role} concedido" : "La cuenta ya tenía el rol {Role}", args[grant + 2]);
            return 0;
        }
        catch (Exception ex) when (ex is NotFoundException or MerienelBrief.Domain.Common.DomainException)
        {
            // Error del operador (cuenta o rol inexistentes): mensaje claro, sin traza.
            Log.Error("No se concedió el rol: {Reason}", ex.Message);
            return 1;
        }
    }

    var migrate = args.Contains("--migrate", StringComparer.Ordinal);
    var seed = args.Contains("--seed-dev-edition", StringComparer.Ordinal);
    var seedPipeline = args.Contains("--seed-dev-pipeline", StringComparer.Ordinal);

    if (migrate)
    {
        // Las migraciones se aplican con un comando explícito, nunca al arrancar la API (docs/DATABASE.md).
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Log.Information("Aplicando migraciones de base de datos…");
        await db.Database.MigrateAsync();
        Log.Information("Migraciones aplicadas");

        // Rol de ejecución solo de datos para la API y el Worker (ADR-031). El migrador es el único que usa el propietario.
        var runtimeRole = app.Configuration["Database:RuntimeRole:Name"];
        var runtimePassword = app.Configuration["Database:RuntimeRole:Password"];
        if (!string.IsNullOrWhiteSpace(runtimeRole) && !string.IsNullOrWhiteSpace(runtimePassword))
        {
            await DatabaseRoles.EnsureRuntimeRoleAsync(db, runtimeRole, runtimePassword, CancellationToken.None);
            Log.Information("Rol de ejecución {Role} preparado (solo datos)", runtimeRole);
        }
        else if (app.Environment.IsProduction())
        {
            Log.Warning("Sin Database:RuntimeRole: la API y el Worker conectarán con el propietario del esquema (ver docs/OPERATIONS.md)");
        }
        if (!seed && !seedPipeline)
        {
            return 0;
        }
    }

    if (seed || seedPipeline)
    {
        // Semillas de desarrollo y E2E (docs/ROADMAP.md, M4 y M8): nunca en producción.
        if (app.Environment.IsProduction())
        {
            Log.Error("--seed-dev-edition y --seed-dev-pipeline están prohibidos en producción");
            return 2;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var today = scope.ServiceProvider.GetRequiredService<IEditorialCalendar>().Today();
        if (seed)
        {
            // DevSeed:EditionDaysAgo (0 por defecto): la E2E del flujo 13 la siembra ayer para publicar hoy una nueva.
            var editionDate = today.AddDays(-Math.Clamp(app.Configuration.GetValue("DevSeed:EditionDaysAgo", 0), 0, 30));
            await scope.ServiceProvider.GetRequiredService<DevEditionSeeder>().SeedAsync(editionDate, CancellationToken.None);
            Log.Information("Edición de demostración lista para {EditionDate}", editionDate);
        }

        if (seedPipeline)
        {
            var seeder = scope.ServiceProvider.GetRequiredService<DevPipelineSeeder>();
            await seeder.SeedTopicsAsync(today, CancellationToken.None);
            var adminEmail = app.Configuration["DevSeed:AdminEmail"];
            var adminPassword = app.Configuration["DevSeed:AdminPassword"];
            if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword))
            {
                await seeder.SeedAdminAsync(adminEmail, adminPassword, CancellationToken.None);
            }
        }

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
