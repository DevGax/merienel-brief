using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Infrastructure.Identity;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MerienelBrief.Api.IntegrationTests.Infrastructure;

/// <summary>
/// API + pipeline contra PostgreSQL real: reloj de negocio controlado, fuentes simuladas (la red real solo
/// en las pruebas «live») y planificador sondeando el JobStore cada segundo.
/// </summary>
public sealed class PipelineApiFactory : PostgresApiFactory
{
    public TestClock Clock { get; } = new();

    public FakeSourceConnector Sources { get; } = new();

    /// <summary>
    /// Estado limpio del pipeline para cada prueba (las de una colección van en serie). La auditoría no se
    /// borra (es solo de inserción): las pruebas la filtran por entidad.
    /// </summary>
    public async Task ResetPipelineAsync()
    {
        Sources.Reset();
        Clock.Set(DateTimeOffset.UtcNow);
        await WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            """
            TRUNCATE app.topic_backlog, app.source_items, app.story_clusters, app.content_generation_runs;
            UPDATE app.content_sources SET is_enabled = false, next_fetch_at = NULL, consecutive_failures = 0, e_tag = NULL, last_modified = NULL;
            """));
    }

    /// <summary>Fuente nueva con licencia verificada y habilitada, lista para leerse.</summary>
    public async Task<ContentSource> AddSourceAsync(
        SourceConnector connector = SourceConnector.Feed,
        UsageMode usage = UsageMode.SummaryOnly,
        int intervalMinutes = 60,
        string? endpoint = null)
    {
        var id = Guid.CreateVersion7();
        var url = endpoint ?? connector switch
        {
            SourceConnector.Feed => $"https://fuente.test/{id:N}/feed.xml",
            SourceConnector.WikidataOnThisDay => $"https://wikidata.test/{id:N}/sparql",
            _ => $"https://efemerides.test/{id:N}/{{MM}}/{{DD}}",
        };
        var source = ContentSource.Create(id, $"Fuente {id:N}", connector, url, "https://fuente.test", "es", usage, 1, null, intervalMinutes);
        source.RecordLicense(LicenseType.CcBy40, "https://fuente.test/aviso-legal", "Licencia de prueba", null, Clock.GetUtcNow());
        source.Enable(Clock.GetUtcNow());
        await WithDbAsync(async db =>
        {
            db.ContentSources.Add(source);
            await db.SaveChangesAsync();
        });
        return source;
    }

    public async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public Task<Domain.Jobs.JobRun?> RunAsync(Domain.Jobs.JobKind kind, string key, Domain.Jobs.JobTrigger trigger = Domain.Jobs.JobTrigger.Schedule) =>
        InScopeAsync(sp => sp.GetRequiredService<PipelineRunner>().RunAsync(kind, trigger, key, null, TestContext.Current.CancellationToken));

    /// <summary>Cliente autenticado con un rol (el token se emite tras conceder el rol).</summary>
    public async Task<(HttpClient Client, Guid UserId)> ClientWithRoleAsync(string role)
    {
        var client = CreateHttpsClient();
        var email = AuthHelpers.NewEmail(role.ToLowerInvariant());
        var userId = await client.RegisterAndVerifyAsync(this, email);
        if (role != SystemRoles.Reader)
        {
            await InScopeAsync(async sp =>
            {
                var users = sp.GetRequiredService<UserManager<AppUser>>();
                var user = await users.FindByIdAsync(userId.ToString());
                return await users.AddToRoleAsync(user!, role);
            });
        }

        var session = await client.LoginAsync(email);
        client.DefaultRequestHeaders.Authorization = new("Bearer", session.AccessToken);
        return (client, userId);
    }

    protected override void ConfigureOverrides(IWebHostBuilder builder)
    {
        builder.UseSetting("Scheduler:IdleWaitSeconds", "1");
        builder.UseSetting("RateLimiting:AdminPermitsPerMinute", "100000");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<ISourceConnector>(Sources);
        });
    }
}

[CollectionDefinition(Name)]
public sealed class PipelineCollection : ICollectionFixture<PipelineApiFactory>
{
    public const string Name = "pipeline";
}

internal static class Entries
{
    public static FetchedEntry News(string id, string title, string? url = null, string? excerpt = "Resumen de la noticia") =>
        new(id, url ?? $"https://noticias.test/{Uri.EscapeDataString(id)}", title, excerpt, "Redacción", DateTimeOffset.UtcNow);
}
