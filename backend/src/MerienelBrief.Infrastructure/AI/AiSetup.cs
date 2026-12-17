using MerienelBrief.Application.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Infrastructure.AI;

public static class AiSetup
{
    /// <summary>
    /// Solo en el Worker (ninguna llamada a IA desde la API). El proveedor siempre va envuelto en el
    /// decorador de presupuesto, que registra cada llamada en <c>ai_usage_records</c>. El guionizado
    /// (<c>AI:Provider=Scripted</c>) es para desarrollo y E2E: en Production el arranque falla.
    /// </summary>
    public static IServiceCollection AddAiProvider(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var production = environment.IsProduction();
        services.AddOptions<AiOptions>()
            .Bind(configuration.GetSection(AiOptions.SectionName))
            .Validate(o => !(production && o.Provider == AiProviders.Scripted), "AI:Provider=Scripted está prohibido en Production.")
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AiOptions>, AiOptionsValidator>();
        services.AddSingleton<IAiUsageLedger, AiUsageLedger>();
        services.AddSingleton<AnthropicAIProvider>();
        services.AddSingleton<ScriptedAIProvider>();
        services.AddScoped<IAIProvider>(sp =>
        {
            IAIProvider inner = sp.GetRequiredService<IOptions<AiOptions>>().Value.Provider == AiProviders.Scripted
                ? sp.GetRequiredService<ScriptedAIProvider>()
                : sp.GetRequiredService<AnthropicAIProvider>();
            return ActivatorUtilities.CreateInstance<BudgetGuardedAIProvider>(sp, inner);
        });
        return services;
    }

    /// <summary>Pruebas: otro proveedor (simulado) detrás del mismo decorador de presupuesto.</summary>
    public static IServiceCollection ReplaceAiProvider(this IServiceCollection services, IAIProvider provider) =>
        services.AddScoped<IAIProvider>(sp => ActivatorUtilities.CreateInstance<BudgetGuardedAIProvider>(sp, provider));
}
