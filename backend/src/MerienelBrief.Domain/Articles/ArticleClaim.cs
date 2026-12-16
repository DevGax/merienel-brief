using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Articles;

public enum ClaimImportance
{
    /// <summary>Sostiene la pieza: sin respaldo, el artículo no se aprueba.</summary>
    Key,

    Supporting,
}

public enum ClaimSupport
{
    /// <summary>Extraída pero aún sin verificar contra las fuentes.</summary>
    Pending,
    Supported,
    Partial,
    Unsupported,
    Contradicted,
}

/// <summary>
/// Afirmación verificable de un artículo y su respaldo en las fuentes (trazabilidad afirmación → fuente).
/// Nace <see cref="ClaimSupport.Pending"/> al extraer los hechos; la verificación con citas fija su estado
/// y adjunta la evidencia.
/// </summary>
public sealed class ArticleClaim
{
    public const int TextMaxLength = 600;
    public const int MaxEvidence = 5;

    private readonly List<ClaimEvidence> _evidence = [];

    private ArticleClaim(Guid id, int position, string claimText, ClaimImportance importance)
    {
        Id = id;
        Position = position;
        ClaimText = claimText;
        Importance = importance;
        Support = ClaimSupport.Pending;
    }

    public Guid Id { get; private set; }

    public Guid ArticleId { get; private set; }

    public int Position { get; private set; }

    public string ClaimText { get; private set; }

    public ClaimImportance Importance { get; private set; }

    public ClaimSupport Support { get; private set; }

    public IReadOnlyList<ClaimEvidence> Evidence => _evidence;

    /// <summary>Respaldada total o parcialmente por al menos un pasaje.</summary>
    public bool IsBacked => Support is ClaimSupport.Supported or ClaimSupport.Partial;

    internal static ArticleClaim Create(Guid id, int position, string claimText, ClaimImportance importance) =>
        new(id, position, Text.Require(claimText, TextMaxLength, "claim_text"), importance);

    /// <summary>
    /// Resultado de la verificación. «Respaldada» o «parcial» sin ningún pasaje no es respaldo: se registra
    /// como sin respaldo, porque la trazabilidad exige el pasaje.
    /// </summary>
    public void RecordVerification(ClaimSupport support, IEnumerable<(Guid SourceItemId, string? Quote, string Locator)> evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (support == ClaimSupport.Pending)
        {
            throw new DomainException("invalid-claim-support", "La verificación debe fijar un estado.");
        }

        _evidence.Clear();
        foreach (var (itemId, quote, locator) in evidence.DistinctBy(e => e.SourceItemId).Take(MaxEvidence))
        {
            _evidence.Add(ClaimEvidence.Create(Id, itemId, quote, locator));
        }

        Support = support is ClaimSupport.Supported or ClaimSupport.Partial && _evidence.Count == 0
            ? ClaimSupport.Unsupported
            : support;
    }
}

/// <summary>Pasaje de una fuente que respalda una afirmación. La cita solo se guarda si la licencia lo permite.</summary>
public sealed class ClaimEvidence
{
    public const int QuoteMaxLength = 300;
    public const int LocatorMaxLength = 100;

    private ClaimEvidence(Guid claimId, Guid sourceItemId, string? quoteSnippet, string locator)
    {
        ClaimId = claimId;
        SourceItemId = sourceItemId;
        QuoteSnippet = quoteSnippet;
        Locator = locator;
    }

    public Guid ClaimId { get; private set; }

    public Guid SourceItemId { get; private set; }

    public string? QuoteSnippet { get; private set; }

    public string Locator { get; private set; }

    internal static ClaimEvidence Create(Guid claimId, Guid sourceItemId, string? quote, string locator)
    {
        if (sourceItemId == Guid.Empty)
        {
            throw new DomainException("invalid-evidence", "La evidencia debe apuntar a una entrada de fuente.");
        }

        var cleanQuote = string.IsNullOrWhiteSpace(quote) ? null : quote.Trim();
        if (cleanQuote is { Length: > QuoteMaxLength })
        {
            cleanQuote = cleanQuote[..QuoteMaxLength];
        }

        var cleanLocator = (locator ?? string.Empty).Trim();
        return new ClaimEvidence(claimId, sourceItemId, cleanQuote, cleanLocator.Length > LocatorMaxLength ? cleanLocator[..LocatorMaxLength] : cleanLocator);
    }
}
