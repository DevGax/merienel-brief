using MerienelBrief.Application.AI;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Infrastructure.AI;
using MerienelBrief.Infrastructure.Identity;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Api.IntegrationTests.Infrastructure;

/// <summary>
/// API + pipeline contra PostgreSQL real: reloj de negocio controlado, fuentes simuladas (la red real solo
/// en las pruebas «live») y planificador sondeando el JobStore cada segundo.
/// </summary>
public sealed class PipelineApiFactory : PostgresApiFactory
{
    public TestClock Clock { get; } = new();

    public FakeSourceConnector Sources { get; } = new();

    public FakeAIProvider Ai { get; } = new();

    /// <summary>Opciones de IA vivas (singleton): cada prueba que las cambia las restaura con <see cref="ResetPipelineAsync"/>.</summary>
    public AiOptions AiOptions => Services.GetRequiredService<IOptions<AiOptions>>().Value;

    /// <summary>
    /// Estado limpio del pipeline para cada prueba (las de una colección van en serie). La auditoría no se
    /// borra (es solo de inserción): las pruebas la filtran por entidad.
    /// </summary>
    public async Task ResetPipelineAsync()
    {
        Sources.Reset();
        Ai.Reset();
        var fresh = new AiOptions { Provider = AiProviders.Anthropic };
        AiOptions.Provider = fresh.Provider;
        AiOptions.Budget = fresh.Budget;
        AiOptions.Quality = fresh.Quality;
        AiOptions.Generation = fresh.Generation;
        Clock.Set(DateTimeOffset.UtcNow);

        // DELETE y no TRUNCATE: los artículos referencian historias, temas y entradas, y las ediciones, artículos.
        await WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            """
            DELETE FROM app.reading_sessions;
            TRUNCATE app.daily_usage;
            DELETE FROM app.reading_history WHERE article_id IN (SELECT id FROM app.articles WHERE NOT is_sample);
            DELETE FROM app.saved_articles WHERE article_id IN (SELECT id FROM app.articles WHERE NOT is_sample);
            DELETE FROM app.user_question_answers WHERE question_id IN (SELECT q.id FROM app.article_questions q JOIN app.articles a ON a.id = q.article_id WHERE NOT a.is_sample);
            DELETE FROM app.daily_edition_articles;
            DELETE FROM app.daily_editions;
            DELETE FROM app.editorial_reviews WHERE article_id IN (SELECT id FROM app.articles WHERE NOT is_sample);
            DELETE FROM app.articles WHERE NOT is_sample;
            DELETE FROM app.editorial_settings;
            TRUNCATE app.ai_usage_records, app.quality_evaluations;
            DELETE FROM app.topic_backlog;
            DELETE FROM app.source_items;
            DELETE FROM app.story_clusters;
            DELETE FROM app.content_generation_runs;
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

    /// <summary>
    /// Cliente autenticado con un rol (el token se emite tras conceder el rol). Editor y Admin activan además la
    /// verificación en dos pasos, como exige la mesa (ADR-035).
    /// </summary>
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
        if (role != SystemRoles.Reader)
        {
            await client.EnrollMfaAsync();
        }

        return (client, userId);
    }

    protected override void ConfigureOverrides(IWebHostBuilder builder)
    {
        builder.UseSetting("Scheduler:IdleWaitSeconds", "1");
        builder.UseSetting("RateLimiting:AdminPermitsPerMinute", "100000");
        builder.UseSetting("AI:Provider", AiProviders.Anthropic);

        // La API real no registra IA (solo el Worker); aquí el pipeline se ejecuta en el host de pruebas con
        // el proveedor simulado detrás del decorador de presupuesto real.
        builder.ConfigureServices((context, services) => services.AddAiProvider(context.Configuration, context.HostingEnvironment));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<ISourceConnector>(Sources);
            services.ReplaceAiProvider(Ai);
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
