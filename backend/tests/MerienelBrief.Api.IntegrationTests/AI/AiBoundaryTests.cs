using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Application;
using MerienelBrief.Application.AI;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Infrastructure;
using MerienelBrief.Infrastructure.AI;
using MerienelBrief.Infrastructure.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Api.IntegrationTests.AI;

/// <summary>Regla de arquitectura (CLAUDE.md): ninguna llamada a IA desde la API; solo el Worker registra el proveedor.</summary>
[Collection(ApiCollection.Name)]
public sealed class AiBoundaryTests(PostgresApiFactory factory)
{
    [Fact]
    public void The_api_host_cannot_resolve_an_ai_provider()
    {
        using var scope = factory.Services.CreateScope();

        Assert.Null(scope.ServiceProvider.GetService<IAIProvider>());
        Assert.Null(scope.ServiceProvider.GetService<IAiUsageLedger>());
    }

    /// <summary>El mismo registro que <c>MerienelBrief.Worker/Program.cs</c>, con validación de DI al construir.</summary>
    [Theory]
    [InlineData("Disabled")]
    [InlineData("Anthropic")]
    public void The_worker_composition_resolves_the_whole_pipeline(string provider)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = "Host=localhost;Database=nada;Username=nadie;Password=nada",
            ["Ingestion:ContactUrl"] = "https://contacto.test",
            ["AI:Provider"] = provider,
            ["AI:Operations:Triage:Effort"] = "medium",
        });
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddSourceConnectors(builder.Configuration);
        builder.Services.AddAiProvider(builder.Configuration);
        builder.Services.AddMerienelScheduler(builder.Configuration, runJobs: true);

        using var services = builder.Services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<PipelineRunner>());
        Assert.IsType<BudgetGuardedAIProvider>(scope.ServiceProvider.GetRequiredService<IAIProvider>());
        var options = scope.ServiceProvider.GetRequiredService<IOptions<AiOptions>>().Value;
        Assert.Equal((provider, "medium", "claude-opus-5-5"), (options.Provider, options.For(Domain.AI.AiOperation.Triage).Effort, options.For(Domain.AI.AiOperation.Draft).Model));
    }
}
