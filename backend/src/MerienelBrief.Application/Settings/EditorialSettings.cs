using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.AI;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Reading;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Application.Settings;

/// <summary>Valores por defecto de la composición de ediciones (sección <c>Edition</c>); se pueden cambiar en los ajustes.</summary>
public sealed class EditionOptions
{
    public const string SectionName = "Edition";

    [Range(1, CompositionRules.AbsoluteMaxPieces)]
    public int MinPieces { get; set; } = 4;

    [Range(1, CompositionRules.AbsoluteMaxPieces)]
    public int MinReducedPieces { get; set; } = 3;

    [Range(1, CompositionRules.AbsoluteMaxPieces)]
    public int MaxPieces { get; set; } = 6;

    [Range(1, CompositionRules.AbsoluteMaxPieces)]
    public int MaxPerCategory { get; set; } = 2;

    [Range(0, CompositionRules.AbsoluteMaxPieces)]
    public int MaxNews { get; set; } = 2;

    [Range(0, CompositionRules.AbsoluteMaxPieces)]
    public int MaxBriefs { get; set; } = 1;

    [Range(120, 1_800)]
    public int MaxTotalSeconds { get; set; } = 720;

    [Range(6, 168)]
    public int NewsMaxAgeHours { get; set; } = 48;

    public CompositionRules ToRules() =>
        new(MinPieces, MinReducedPieces, MaxPieces, MaxPerCategory, MaxNews, MaxBriefs, MaxTotalSeconds, NewsMaxAgeHours);
}

/// <summary>Valor por defecto de la política del archivo (sección <c>Archive</c>); se puede cambiar en los ajustes.</summary>
public sealed class ArchiveOptions
{
    public const string SectionName = "Archive";

    public ArchiveReadingPolicy ReadingPolicy { get; set; } = ArchiveReadingPolicy.SharedDailyBudget;
}

public sealed record ArchiveSettings(ArchiveReadingPolicy ReadingPolicy);

public sealed record QualitySettings(double ApproveThreshold, double RejectThreshold, bool AutoApprove);

public sealed record BudgetSettings(decimal DailyUsd, decimal MonthlyUsd, int MaxArticlesPerDay);

public sealed record GenerationSettings(int NewsPerRun, int EphemeridesPerRun, int EvergreenPerRun, double MinRelevance);

/// <summary>
/// Ajustes editoriales que un Admin cambia en caliente (sin reiniciar): composición de la edición, umbrales
/// de calidad, presupuesto de IA, mezcla de la generación y política del archivo. El resto de la configuración (modelos, precios,
/// claves) sigue en la configuración del despliegue.
/// </summary>
public sealed record EditorialSettingsValues(
    CompositionRules Composition, QualitySettings Quality, BudgetSettings Budget, GenerationSettings Generation, ArchiveSettings Archive)
{
    public IReadOnlyList<string> Problems()
    {
        var problems = Composition.Problems().ToList();
        if (Quality.RejectThreshold is < 0 or > 1 || Quality.ApproveThreshold is < 0 or > 1 || Quality.RejectThreshold >= Quality.ApproveThreshold)
        {
            problems.Add("Los umbrales de calidad van de 0 a 1 y el de rechazo es menor que el de aprobación.");
        }

        if (Budget.DailyUsd is < 0 or > 10_000 || Budget.MonthlyUsd is < 0 or > 100_000 || Budget.MonthlyUsd < Budget.DailyUsd)
        {
            problems.Add("El presupuesto diario y el mensual no pueden ser negativos, y el mensual no es menor que el diario.");
        }

        if (Budget.MaxArticlesPerDay is < 0 or > 50)
        {
            problems.Add("Los artículos por día van de 0 a 50.");
        }

        if (Generation.NewsPerRun is < 0 or > 10 || Generation.EphemeridesPerRun is < 0 or > 10 || Generation.EvergreenPerRun is < 0 or > 10)
        {
            problems.Add("Cada tipo de pieza por ejecución va de 0 a 10.");
        }

        if (Generation.MinRelevance is < 0 or > 1)
        {
            problems.Add("La relevancia mínima va de 0 a 1.");
        }

        if (!Enum.IsDefined(Archive.ReadingPolicy))
        {
            problems.Add("La política del archivo no es válida.");
        }

        return problems;
    }
}

public sealed record EditorialSettingsSnapshot(EditorialSettingsValues Values, int Version, DateTimeOffset? UpdatedAt, Guid? UpdatedBy);

/// <summary>
/// Lee los ajustes vigentes: lo guardado en <c>editorial_settings</c> o, si no hay nada, los valores de la
/// configuración. Se lee una vez por ámbito (una petición, una ejecución de job).
/// </summary>
public sealed class EditorialSettingsStore(
    IAppDbContext db, IOptions<AiOptions> ai, IOptions<EditionOptions> edition, IOptions<ArchiveOptions> archive)
{
    public const string Key = "editorial";

    /// <summary>JSON guardado en BD (ajustes, motivos de selección, detalle de jobs): enums como texto camelCase, igual que la API.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private EditorialSettingsSnapshot? _current;

    public EditorialSettingsValues Defaults()
    {
        var o = ai.Value;
        return new EditorialSettingsValues(
            edition.Value.ToRules(),
            new QualitySettings(o.Quality.ApproveThreshold, o.Quality.RejectThreshold, o.Quality.AutoApprove),
            new BudgetSettings(o.Budget.DailyUsd, o.Budget.MonthlyUsd, o.Budget.MaxArticlesPerDay),
            new GenerationSettings(o.Generation.NewsPerRun, o.Generation.EphemeridesPerRun, o.Generation.EvergreenPerRun, o.Generation.MinRelevance),
            new ArchiveSettings(archive.Value.ReadingPolicy));
    }

    public async Task<EditorialSettingsSnapshot> GetAsync(CancellationToken cancellationToken)
    {
        if (_current is not null)
        {
            return _current;
        }

        var row = await db.EditorialSettings.AsNoTracking().SingleOrDefaultAsync(s => s.Key == Key, cancellationToken);
        var defaults = Defaults();
        _current = row is null
            ? new EditorialSettingsSnapshot(defaults, 0, null, null)
            : new EditorialSettingsSnapshot(Merge(defaults, row.ValueJson), row.Version, row.UpdatedAt, row.UpdatedBy);
        return _current;
    }

    /// <summary>Opciones de IA con los ajustes guardados aplicados (presupuesto, calidad, mezcla de generación).</summary>
    public async Task<AiOptions> AiAsync(CancellationToken cancellationToken)
    {
        var values = (await GetAsync(cancellationToken)).Values;
        var o = ai.Value;
        return new AiOptions
        {
            Provider = o.Provider,
            Anthropic = o.Anthropic,
            Model = o.Model,
            Operations = o.Operations,
            Pricing = o.Pricing,
            Budget = new AiBudgetOptions
            {
                DailyUsd = values.Budget.DailyUsd,
                MonthlyUsd = values.Budget.MonthlyUsd,
                MaxArticlesPerDay = values.Budget.MaxArticlesPerDay,
                MaxCallsPerRun = o.Budget.MaxCallsPerRun,
                AlertAt = o.Budget.AlertAt,
            },
            Quality = new QualityOptions
            {
                ApproveThreshold = values.Quality.ApproveThreshold,
                RejectThreshold = values.Quality.RejectThreshold,
                AutoApprove = values.Quality.AutoApprove,
                DuplicateWindowDays = o.Quality.DuplicateWindowDays,
            },
            Generation = new GenerationOptions
            {
                NewsPerRun = values.Generation.NewsPerRun,
                EphemeridesPerRun = values.Generation.EphemeridesPerRun,
                EvergreenPerRun = values.Generation.EvergreenPerRun,
                MinRelevance = values.Generation.MinRelevance,
                TriageMaxCandidates = o.Generation.TriageMaxCandidates,
                TriageBatchSize = o.Generation.TriageBatchSize,
                EphemerisLeadDays = o.Generation.EphemerisLeadDays,
                MaxDocumentsPerArticle = o.Generation.MaxDocumentsPerArticle,
            },
        };
    }

    /// <summary>Tras guardar, el ámbito vuelve a leer.</summary>
    public void Invalidate() => _current = null;

    /// <summary>Un documento guardado incompleto o ilegible no tumba el pipeline: las partes que falten salen de la configuración.</summary>
    private static EditorialSettingsValues Merge(EditorialSettingsValues defaults, string json)
    {
        try
        {
            var saved = JsonSerializer.Deserialize<EditorialSettingsValues>(json, Json);
            if (saved is null)
            {
                return defaults;
            }

            var merged = new EditorialSettingsValues(
                saved.Composition ?? defaults.Composition,
                saved.Quality ?? defaults.Quality,
                saved.Budget ?? defaults.Budget,
                saved.Generation ?? defaults.Generation,
                saved.Archive ?? defaults.Archive);
            return merged.Problems().Count == 0 ? merged : defaults;
        }
        catch (JsonException)
        {
            return defaults;
        }
    }
}
