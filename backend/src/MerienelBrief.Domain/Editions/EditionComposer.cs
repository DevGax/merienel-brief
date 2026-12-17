using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Editions;

/// <summary>
/// Reglas de composición de una edición (configurables en <c>editorial_settings</c>). Por defecto siguen la
/// línea editorial de ADR-013: piezas de interés y efemérides, con la actualidad como complemento opcional.
/// </summary>
public sealed record CompositionRules(
    int MinPieces = 4,
    int MinReducedPieces = 3,
    int MaxPieces = 6,
    int MaxPerCategory = 2,
    int MaxNews = 2,
    int MaxBriefs = 1,
    int MaxTotalSeconds = 720,
    int NewsMaxAgeHours = 48)
{
    public const int AbsoluteMaxPieces = 10;

    /// <summary>Problemas de coherencia; vacío si las reglas son válidas.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (MinReducedPieces < 1 || MinReducedPieces > MinPieces)
        {
            problems.Add("La edición reducida necesita al menos 1 pieza y no más que la completa.");
        }

        if (MinPieces > MaxPieces || MaxPieces > AbsoluteMaxPieces)
        {
            problems.Add($"Las piezas van de la mínima a la máxima, y como mucho {AbsoluteMaxPieces}.");
        }

        if (MaxPerCategory < 1 || MaxNews < 0 || MaxBriefs < 0)
        {
            problems.Add("Los topes por sección y tipo no pueden ser negativos (por sección, al menos 1).");
        }

        if (MaxTotalSeconds is < 120 or > 1_800)
        {
            problems.Add("El tiempo total de la edición va de 120 a 1800 segundos.");
        }

        if (NewsMaxAgeHours is < 6 or > 168)
        {
            problems.Add("La antigüedad máxima de la actualidad va de 6 a 168 horas.");
        }

        return problems;
    }

    public void EnsureValid()
    {
        var problems = Problems();
        if (problems.Count > 0)
        {
            throw new DomainException("invalid-composition-rules", string.Join(" ", problems));
        }
    }
}

/// <summary>Un artículo aprobado que podría entrar en la edición.</summary>
/// <param name="Anniversary">Fecha que conmemora una efeméride (la del aniversario para el que se escribió); <c>null</c> si no lo es.</param>
/// <param name="ApprovedAt">Momento de la aprobación: la reserva educativa sale por orden de llegada.</param>
public sealed record EditionCandidate(
    Guid ArticleId,
    string Headline,
    ArticleKind Kind,
    Guid CategoryId,
    int ReadingTimeSeconds,
    decimal? QualityScore,
    DateTimeOffset ApprovedAt,
    DateOnly? Anniversary);

public sealed record ComposedPiece(Guid ArticleId, string Headline, EditionSlot Slot, string Reason);

public sealed record ExcludedCandidate(Guid ArticleId, string Headline, string Reason);

/// <param name="Kind"><c>null</c> si no hay piezas suficientes ni para una edición reducida: se mantiene la vigente.</param>
/// <param name="Expired">Aprobados que ya no tienen sentido en ninguna edición (efemérides pasadas, actualidad caducada).</param>
public sealed record CompositionPlan(
    EditionKind? Kind,
    IReadOnlyList<ComposedPiece> Pieces,
    IReadOnlyList<ExcludedCandidate> Excluded,
    IReadOnlyList<ExcludedCandidate> Expired,
    int TotalSeconds);

/// <summary>
/// Selección determinista y explicable de la edición de un día (CONTENT_PIPELINE §7): cada pieza elegida y
/// cada descartada llevan su motivo, que se guarda en <c>selection_rationale</c>. Prioridad: efemérides que
/// se cumplen ese día, actualidad reciente, un dato breve y la reserva educativa por orden de llegada; dentro
/// de cada grupo, la sección menos repetida y la mejor puntuación de calidad.
/// </summary>
public static class EditionComposer
{
    private enum Tier
    {
        EphemerisOfDay,
        News,
        Brief,
        Explainer,
    }

    public static CompositionPlan Compose(DateOnly editionDate, DateTimeOffset now, IEnumerable<EditionCandidate> candidates, CompositionRules rules)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(rules);
        rules.EnsureValid();

        var excluded = new List<ExcludedCandidate>();
        var expired = new List<ExcludedCandidate>();
        var pool = new List<(EditionCandidate Candidate, Tier Tier)>();

        foreach (var c in candidates.DistinctBy(c => c.ArticleId))
        {
            if (c.Anniversary is { } anniversary)
            {
                if (anniversary < editionDate)
                {
                    expired.Add(new(c.ArticleId, c.Headline, $"Efeméride del {anniversary:dd/MM/yyyy}: ya ha pasado."));
                }
                else if (anniversary > editionDate)
                {
                    excluded.Add(new(c.ArticleId, c.Headline, $"Efeméride del {anniversary:dd/MM/yyyy}: aún no toca."));
                }
                else
                {
                    pool.Add((c, Tier.EphemerisOfDay));
                }

                continue;
            }

            if (c.Kind == ArticleKind.News && now - c.ApprovedAt > TimeSpan.FromHours(rules.NewsMaxAgeHours))
            {
                expired.Add(new(c.ArticleId, c.Headline, $"Actualidad de hace más de {rules.NewsMaxAgeHours} h."));
                continue;
            }

            pool.Add((c, c.Kind switch
            {
                ArticleKind.News => Tier.News,
                ArticleKind.Brief => Tier.Brief,
                _ => Tier.Explainer,
            }));
        }

        var pieces = new List<ComposedPiece>();
        var perCategory = new Dictionary<Guid, int>();
        int news = 0, briefs = 0, total = 0;

        while (pool.Count > 0)
        {
            var next = pool
                .OrderBy(p => p.Tier)
                .ThenBy(p => perCategory.GetValueOrDefault(p.Candidate.CategoryId))
                .ThenByDescending(p => p.Candidate.QualityScore ?? 0m)
                .ThenBy(p => p.Candidate.ApprovedAt)
                .ThenBy(p => p.Candidate.ArticleId)
                .First();
            pool.Remove(next);
            var c = next.Candidate;

            var reason = pieces.Count >= rules.MaxPieces ? $"La edición ya tiene {rules.MaxPieces} piezas."
                : perCategory.GetValueOrDefault(c.CategoryId) >= rules.MaxPerCategory ? $"Ya hay {rules.MaxPerCategory} piezas de esa sección."
                : next.Tier == Tier.News && news >= rules.MaxNews ? $"Ya hay {rules.MaxNews} piezas de actualidad."
                : next.Tier == Tier.Brief && briefs >= rules.MaxBriefs ? $"Ya hay {rules.MaxBriefs} dato(s) breve(s)."
                : total + c.ReadingTimeSeconds > rules.MaxTotalSeconds ? $"No cabe: la edición pasaría de {rules.MaxTotalSeconds} s de lectura."
                : null;
            if (reason is not null)
            {
                excluded.Add(new(c.ArticleId, c.Headline, reason));
                continue;
            }

            var slot = pieces.Count == 0 ? EditionSlot.Lead
                : c.Kind switch
                {
                    ArticleKind.News => EditionSlot.News,
                    ArticleKind.Brief => EditionSlot.Brief,
                    _ => EditionSlot.Explainer,
                };
            pieces.Add(new(c.ArticleId, c.Headline, slot, next.Tier switch
            {
                Tier.EphemerisOfDay => "Efeméride que se cumple ese día.",
                Tier.News => "Actualidad reciente.",
                Tier.Brief => "Dato breve.",
                _ => "Reserva educativa (por orden de aprobación).",
            }));
            perCategory[c.CategoryId] = perCategory.GetValueOrDefault(c.CategoryId) + 1;
            news += next.Tier == Tier.News ? 1 : 0;
            briefs += next.Tier == Tier.Brief ? 1 : 0;
            total += c.ReadingTimeSeconds;
        }

        EditionKind? kind = pieces.Count >= rules.MinPieces ? EditionKind.Full
            : pieces.Count >= rules.MinReducedPieces ? EditionKind.Reduced
            : null;
        return new CompositionPlan(kind, pieces, excluded, expired, total);
    }
}
