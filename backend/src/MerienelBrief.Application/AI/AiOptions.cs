using System.ComponentModel.DataAnnotations;
using MerienelBrief.Domain.AI;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Application.AI;

/// <summary>Configuración de la IA (sección <c>AI</c>). La clave nunca va en el repositorio.</summary>
public sealed class AiOptions
{
    public const string SectionName = "AI";

    /// <summary><c>Disabled</c> (por defecto: no se llama a nadie) o <c>Anthropic</c>.</summary>
    public string Provider { get; set; } = AiProviders.Disabled;

    public AnthropicSettings Anthropic { get; set; } = new();

    /// <summary>
    /// Modelo de las operaciones que no fijan el suyo (<c>AI__Model</c>). Por defecto Claude Opus 5.5; para una
    /// primera versión de coste mínimo, <c>claude-haiku-5-5</c> (docs/AI_INTEGRATION.md).
    /// </summary>
    public string Model { get; set; } = AiModels.Default;

    /// <summary>
    /// Ajustes por operación (<c>AI__Operations__Draft__Model</c>…). Cada campo que falte toma el valor por defecto
    /// de la operación, y el modelo, el de <see cref="Model"/>.
    /// </summary>
    public Dictionary<string, AiOperationSettings> Operations { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Precio por millón de tokens de cada modelo. Sin precio no se puede presupuestar: no se llama.</summary>
    public Dictionary<string, AiModelPricing> Pricing { get; set; } = new(StringComparer.Ordinal)
    {
        [AiModels.Default] = new() { InputPerMTok = 4m, OutputPerMTok = 20m, CacheReadPerMTok = 0.20m, CacheWritePerMTok = 5m },
        // Tarifa de prompts de hasta 100 000 tokens (los del pipeline son mucho menores); por encima es 5 veces mayor.
        [AiModels.Haiku] = new() { InputPerMTok = 0.10m, OutputPerMTok = 0.50m, CacheReadPerMTok = 0.01m, CacheWritePerMTok = 0.125m },
    };

    public AiBudgetOptions Budget { get; set; } = new();

    public QualityOptions Quality { get; set; } = new();

    public GenerationOptions Generation { get; set; } = new();

    /// <summary>Modelo, esfuerzo y <c>max_tokens</c> efectivos de una operación.</summary>
    public AiOperationPlan For(AiOperation operation)
    {
        var defaults = AiOperationSettings.DefaultFor(operation);
        Operations.TryGetValue(operation.ToString(), out var configured);
        return new AiOperationPlan(
            NonBlank(configured?.Model) ?? NonBlank(Model) ?? AiModels.Default,
            NonBlank(configured?.Effort) ?? defaults.Effort!,
            configured?.MaxTokens ?? defaults.MaxTokens!.Value);
    }

    private static string? NonBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>Configuración resuelta de una operación de IA.</summary>
public sealed record AiOperationPlan(string Model, string Effort, int MaxTokens);

public static class AiModels
{
    public const string Default = "claude-opus-5-5";
    public const string Haiku = "claude-haiku-5-5";

    /// <summary>
    /// Modelos que admiten el <i>fallback</i> de servidor ante rechazos (beta <c>server-side-fallback-2026-07-01</c>).
    /// Claude Haiku 5.5 no lo tiene: con él no se envía y un rechazo se queda en rechazo.
    /// </summary>
    private static readonly HashSet<string> WithRefusalFallbacks = new(StringComparer.Ordinal)
    {
        "claude-opus-5-5", "claude-opus-5", "claude-sonnet-5-5", "claude-fable-5-2", "claude-fable-5-1",
    };

    public static bool SupportsRefusalFallbacks(string model) => WithRefusalFallbacks.Contains(model);
}

public static class AiProviders
{
    public const string Disabled = "Disabled";
    public const string Anthropic = "Anthropic";

    /// <summary>Respuestas guionizadas sin red ni coste (desarrollo y E2E). Prohibido en Production.</summary>
    public const string Scripted = "Scripted";
}

public sealed class AnthropicSettings
{
    /// <summary>Opcional: si falta, el SDK usa <c>ANTHROPIC_API_KEY</c> o el perfil de <c>ant auth login</c>.</summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Si el modelo rechaza la petición, el servidor la reintenta con el modelo recomendado (beta). Solo se envía a
    /// los modelos que lo admiten (<see cref="AiModels.SupportsRefusalFallbacks"/>).
    /// </summary>
    public bool UseRefusalFallbacks { get; set; } = true;

    [Range(10, 900)]
    public int TimeoutSeconds { get; set; } = 300;
}

/// <summary>Ajustes configurados de una operación; los que falten se resuelven en <see cref="AiOptions.For"/>.</summary>
public sealed class AiOperationSettings
{
    public string? Model { get; set; }

    /// <summary><c>low</c>, <c>medium</c>, <c>high</c>, <c>xhigh</c> o <c>max</c>.</summary>
    public string? Effort { get; set; }

    public int? MaxTokens { get; set; }

    public static AiOperationSettings DefaultFor(AiOperation operation) => operation switch
    {
        AiOperation.Triage => new() { Effort = "low", MaxTokens = 6_000 },
        AiOperation.ExtractFacts => new() { Effort = "medium", MaxTokens = 8_000 },
        AiOperation.Draft => new() { Effort = "high", MaxTokens = 16_000 },
        AiOperation.VerifyClaims => new() { Effort = "medium", MaxTokens = 8_000 },
        AiOperation.Evaluate => new() { Effort = "medium", MaxTokens = 4_000 },
        _ => new() { Effort = "high", MaxTokens = 8_000 },
    };
}

public sealed class AiModelPricing
{
    public decimal InputPerMTok { get; set; }

    public decimal OutputPerMTok { get; set; }

    public decimal CacheReadPerMTok { get; set; }

    public decimal CacheWritePerMTok { get; set; }

    public decimal Cost(AiUsage usage) =>
        ((usage.InputTokens * InputPerMTok) + (usage.OutputTokens * OutputPerMTok)
         + (usage.CacheReadTokens * CacheReadPerMTok) + (usage.CacheWriteTokens * CacheWritePerMTok)) / 1_000_000m;
}

public sealed class AiBudgetOptions
{
    [Range(0, 10_000)]
    public decimal DailyUsd { get; set; } = 5m;

    [Range(0, 100_000)]
    public decimal MonthlyUsd { get; set; } = 60m;

    [Range(1, 1_000)]
    public int MaxCallsPerRun { get; set; } = 40;

    [Range(0, 50)]
    public int MaxArticlesPerDay { get; set; } = 4;

    /// <summary>Al cruzar esta fracción del presupuesto se avisa en el log.</summary>
    [Range(0.1, 1.0)]
    public double AlertAt { get; set; } = 0.8;
}

public sealed class QualityOptions
{
    [Range(0.0, 1.0)]
    public double ApproveThreshold { get; set; } = 0.85;

    [Range(0.0, 1.0)]
    public double RejectThreshold { get; set; } = 0.65;

    /// <summary>Calibración (CONTENT_PIPELINE §6.2): desactivado, ninguna pieza se aprueba sin revisión humana.</summary>
    public bool AutoApprove { get; set; }

    [Range(1, 90)]
    public int DuplicateWindowDays { get; set; } = 14;
}

public sealed class GenerationOptions
{
    /// <summary>Candidatos que se evalúan por ejecución de triaje y cuántos van en cada llamada.</summary>
    [Range(1, 200)]
    public int TriageMaxCandidates { get; set; } = 30;

    [Range(1, 30)]
    public int TriageBatchSize { get; set; } = 10;

    /// <summary>Por debajo de esta relevancia un candidato se descarta aunque el modelo lo vea apto.</summary>
    [Range(0.0, 1.0)]
    public double MinRelevance { get; set; } = 0.5;

    [Range(0, 10)]
    public int NewsPerRun { get; set; } = 1;

    [Range(0, 10)]
    public int EphemeridesPerRun { get; set; } = 1;

    [Range(0, 10)]
    public int EvergreenPerRun { get; set; } = 1;

    /// <summary>Una efeméride se redacta con esta antelación como mucho.</summary>
    [Range(0, 14)]
    public int EphemerisLeadDays { get; set; } = 2;

    [Range(1, 10)]
    public int MaxDocumentsPerArticle { get; set; } = 6;
}

public sealed class AiOptionsValidator : IValidateOptions<AiOptions>
{
    private static readonly string[] Efforts = ["low", "medium", "high", "xhigh", "max"];

    public ValidateOptionsResult Validate(string? name, AiOptions options)
    {
        var errors = new List<string>();
        if (options.Provider is not (AiProviders.Disabled or AiProviders.Anthropic or AiProviders.Scripted))
        {
            errors.Add($"AI:Provider debe ser {AiProviders.Disabled}, {AiProviders.Anthropic} o {AiProviders.Scripted}.");
        }

        foreach (var operation in Enum.GetValues<AiOperation>())
        {
            var settings = options.For(operation);
            if (!options.Pricing.ContainsKey(settings.Model))
            {
                errors.Add($"AI:Pricing no tiene precio para {settings.Model} (operación {operation}): sin precio no hay presupuesto.");
            }

            if (!Efforts.Contains(settings.Effort, StringComparer.Ordinal))
            {
                errors.Add($"AI:Operations:{operation}:Effort no válido ({settings.Effort}).");
            }

            if (settings.MaxTokens is < 256 or > 64_000)
            {
                errors.Add($"AI:Operations:{operation}:MaxTokens fuera de rango (256–64000).");
            }
        }

        if (options.Budget.MonthlyUsd < options.Budget.DailyUsd)
        {
            errors.Add("AI:Budget:MonthlyUsd no puede ser menor que DailyUsd.");
        }

        if (options.Quality.RejectThreshold >= options.Quality.ApproveThreshold)
        {
            errors.Add("AI:Quality:RejectThreshold debe ser menor que ApproveThreshold.");
        }

        AddAnnotations(options.Budget, errors);
        AddAnnotations(options.Quality, errors);
        AddAnnotations(options.Generation, errors);
        AddAnnotations(options.Anthropic, errors);
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static void AddAnnotations(object instance, List<string> errors)
    {
        var results = new List<ValidationResult>();
        if (!Validator.TryValidateObject(instance, new ValidationContext(instance), results, validateAllProperties: true))
        {
            errors.AddRange(results.Select(r => $"AI: {r.ErrorMessage}"));
        }
    }
}
