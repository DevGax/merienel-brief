using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.Common;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Infrastructure.Ingestion;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<EditorialOptions>()
            .Bind(configuration.GetSection(EditorialOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<EditorialOptions>, EditorialOptionsValidator>();
        services.AddOptions<PipelineOptions>()
            .Bind(configuration.GetSection(PipelineOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Valores por defecto de los ajustes editoriales (EditorialSettingsStore). La API también los lee
        // para mostrarlos; solo el Worker registra el proveedor de IA y valida su configuración completa.
        services.AddOptions<Application.AI.AiOptions>().Bind(configuration.GetSection(Application.AI.AiOptions.SectionName));
        services.AddOptions<Application.Settings.EditionOptions>()
            .Bind(configuration.GetSection(Application.Settings.EditionOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => o.ToRules().Problems().Count == 0, "Edition: reglas de composición incoherentes.")
            .ValidateOnStart();
        services.AddOptions<Application.Settings.ArchiveOptions>()
            .Bind(configuration.GetSection(Application.Settings.ArchiveOptions.SectionName))
            .Validate(o => Enum.IsDefined(o.ReadingPolicy), "Archive:ReadingPolicy no es válida.")
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<AuditingInterceptor>();

        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            var db = sp.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            options
                .UseNpgsql(db.ConnectionString, npgsql =>
                    npgsql.MigrationsHistoryTable("__ef_migrations_history", AppDbContext.AppSchema))
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(sp.GetRequiredService<AuditingInterceptor>());
        });
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IUserTimeZones, Identity.UserTimeZones>();
        services.AddScoped<Seed.DevEditionSeeder>();
        services.AddSingleton<IEditorialCalendar, EditorialCalendar>();
        services.AddScoped<IIdentityCleanup, Identity.IdentityCleanup>();

        return services;
    }

    /// <summary>Conectores de fuentes (solo el Worker lee fuentes; la API nunca hace peticiones salientes).</summary>
    public static IServiceCollection AddSourceConnectors(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<IngestionHttpOptions>()
            .Bind(configuration.GetSection(IngestionHttpOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => o.ContactUrl.StartsWith("https://", StringComparison.Ordinal), "Ingestion:ContactUrl debe ser https.")
            .ValidateOnStart();
        services.AddHttpClient(HttpSourceConnector.ClientName, (sp, client) =>
            {
                var options = sp.GetRequiredService<IOptions<IngestionHttpOptions>>().Value;
                client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
                client.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
            })
            .ConfigurePrimaryHttpMessageHandler(SourceHttpHandler.Create);
        services.AddScoped<ISourceConnector, HttpSourceConnector>();

        return services;
    }
}
