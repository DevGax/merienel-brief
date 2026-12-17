using MerienelBrief.Domain.Accounts;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Domain.Topics;
using MerienelBrief.Infrastructure.Identity;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MerienelBrief.Infrastructure.Seed;

/// <summary>
/// Material para recorrer el pipeline sin red ni IA real (M8, flujo 13 de la E2E): una fuente con licencia
/// verificada pero deshabilitada (nunca se descarga), cuatro entradas con su extracto y cuatro efemérides
/// propuestas para hoy; y, si se configura, una cuenta Admin verificada. Solo desarrollo y E2E: el comando
/// <c>--seed-dev-pipeline</c> se rechaza en Production.
/// </summary>
public sealed partial class DevPipelineSeeder(AppDbContext db, UserManager<AppUser> users, TimeProvider clock, ILogger<DevPipelineSeeder> logger)
{
    public const string SourceName = "Fuente de desarrollo (sin red)";

    private static readonly (string Key, string Title, int Year, string Excerpt)[] Topics =
    [
        ("imprenta-gutenberg", "La imprenta de Gutenberg", 1455, "Hacia 1455 Johannes Gutenberg terminó en Maguncia la primera Biblia impresa con tipos móviles de metal."),
        ("vuelo-hermanos-wright", "El primer vuelo de los hermanos Wright", 1903, "En 1903 el Flyer de los hermanos Wright voló doce segundos sobre las dunas de Kitty Hawk."),
        ("descubrimiento-penicilina", "El descubrimiento de la penicilina", 1928, "En 1928 Alexander Fleming observó que un moho detenía el crecimiento de las bacterias en una placa."),
        ("primera-vuelta-al-mundo", "La primera vuelta al mundo", 1522, "En 1522 la nao Victoria regresó a Sanlúcar de Barrameda con dieciocho supervivientes de la expedición."),
    ];

    public async Task SeedTopicsAsync(DateOnly today, CancellationToken cancellationToken)
    {
        if (await db.ContentSources.AnyAsync(s => s.Name == SourceName, cancellationToken))
        {
            LogAlreadySeeded(logger);
            return;
        }

        var now = clock.GetUtcNow();
        var source = ContentSource.Create(
            Guid.CreateVersion7(), SourceName, SourceConnector.Feed, "https://fuente-desarrollo.invalid/feed.xml", "https://fuente-desarrollo.invalid",
            "es", UsageMode.SummaryOnly, 1, null, 1440);
        source.RecordLicense(LicenseType.CcBy40, "https://fuente-desarrollo.invalid/licencia", "Contenido de desarrollo escrito para el proyecto", null, now);
        db.ContentSources.Add(source);

        foreach (var (key, title, year, excerpt) in Topics)
        {
            var url = $"https://fuente-desarrollo.invalid/{key}";
            var item = SourceItem.Create(Guid.CreateVersion7(), source, key, url, title, excerpt, null, now, null, now);
            db.SourceItems.Add(item);
            db.TopicBacklog.Add(TopicBacklogItem.ProposeEphemeris(Guid.CreateVersion7(), title, today.Month, today.Day, year, [url], null, item.Id));
        }

        await db.SaveChangesAsync(cancellationToken);
        LogSeeded(logger, Topics.Length, today);
    }

    /// <summary>Cuenta Admin verificada (y lectora) para la E2E. Si ya existe, no cambia nada.</summary>
    public async Task SeedAdminAsync(string email, string password, CancellationToken cancellationToken)
    {
        if (await users.FindByEmailAsync(email) is not null)
        {
            return;
        }

        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            Email = email,
            UserName = email,
            EmailConfirmed = true,
            DisplayName = "Administración de desarrollo",
            CreatedAt = clock.GetUtcNow(),
            TimeZoneSchedule = TimeZoneSchedule.Initial("Europe/Madrid"),
        };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            throw new InvalidOperationException("No se pudo crear la cuenta de desarrollo: " + string.Join("; ", created.Errors.Select(e => e.Description)));
        }

        await users.AddToRolesAsync(user, [SystemRoles.Reader, SystemRoles.Admin]);
        db.UserPreferences.Add(UserPreferences.CreateDefault(user.Id));
        await db.SaveChangesAsync(cancellationToken);
        LogAdminSeeded(logger, user.Id);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "La fuente de desarrollo ya existe; no se siembran temas")]
    private static partial void LogAlreadySeeded(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} efemérides de desarrollo propuestas para {Date}")]
    private static partial void LogSeeded(ILogger logger, int count, DateOnly date);

    [LoggerMessage(Level = LogLevel.Information, Message = "Cuenta Admin de desarrollo creada ({UserId})")]
    private static partial void LogAdminSeeded(ILogger logger, Guid userId);
}
