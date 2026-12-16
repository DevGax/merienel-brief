using MerienelBrief.Application.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Infrastructure.AI;

public static class AiSetup
{
    /// <summary>
    /// Solo en el Worker (ninguna llamada a IA desde la API). El proveedor real siempre va envuelto en el
    /// decorador de presupuesto, que registra cada llamada en <c>ai_usage_records</c>.
    /// </summary>
    public static IServiceCollection AddAiProvider(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AiOptions>()
            .Bind(configuration.GetSection(AiOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AiOptions>, AiOptionsValidator>();
        services.AddSingleton<IAiUsageLedger, AiUsageLedger>();
        services.AddSingleton<AnthropicAIProvider>();
        services.AddScoped<IAIProvider>(sp => ActivatorUtilities.CreateInstance<BudgetGuardedAIProvider>(
            sp, sp.GetRequiredService<AnthropicAIProvider>()));
        return services;
    }

    /// <summary>Pruebas: otro proveedor (simulado) detrás del mismo decorador de presupuesto.</summary>
    public static IServiceCollection ReplaceAiProvider(this IServiceCollection services, IAIProvider provider) =>
        services.AddScoped<IAIProvider>(sp => ActivatorUtilities.CreateInstance<BudgetGuardedAIProvider>(sp, provider));
}
