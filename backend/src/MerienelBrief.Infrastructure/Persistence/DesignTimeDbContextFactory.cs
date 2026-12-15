using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MerienelBrief.Infrastructure.Persistence;

/// <summary>
/// Solo para <c>dotnet ef migrations add</c>: generar migraciones no abre conexión,
/// así que basta una cadena ficticia. Nunca se usa en ejecución.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=design-time;Database=design-time", npgsql =>
                npgsql.MigrationsHistoryTable("__ef_migrations_history", AppDbContext.AppSchema))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new AppDbContext(options);
    }
}
