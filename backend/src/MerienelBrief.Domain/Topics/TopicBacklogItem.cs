using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Sources;

namespace MerienelBrief.Domain.Topics;

public enum TopicOrigin
{
    AiProposal,
    Editor,
    Ephemeris,
    NewsContext,
}

public enum TopicStatus
{
    Proposed,
    Accepted,
    InProgress,
    Used,
    Discarded,
}

/// <summary>
/// Tema candidato para la línea retrospectiva y de curiosidades (ADR-013). Una efeméride se propone
/// con su fecha (mes y día) y las URL de referencia; el texto de la fuente no se reutiliza.
/// La huella evita proponer dos veces el mismo tema.
/// </summary>
public sealed class TopicBacklogItem : AuditableEntity
{
    public const int TitleMaxLength = 300;
    public const int SummaryMaxLength = 2000;
    public const int MaxReferences = 10;

    private TopicBacklogItem(Guid id)
        : base(id)
    {
    }

    public TopicOrigin Origin { get; private set; }

    public TopicStatus Status { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string Summary { get; private set; } = string.Empty;

    public Guid? CategoryId { get; private set; }

    /// <summary>Fecha del calendario a la que se asocia (efemérides): mes y día, sin año.</summary>
    public int? AnniversaryMonth { get; private set; }

    public int? AnniversaryDay { get; private set; }

    /// <summary>Año del hecho histórico, si se conoce (negativo antes de Cristo).</summary>
    public int? EventYear { get; private set; }

    public string TopicFingerprint { get; private set; } = string.Empty;

    public string[] ReferenceUrls { get; private set; } = [];

    public Guid? SourceItemId { get; private set; }

    public DateTimeOffset? LastUsedAt { get; private set; }

    public static TopicBacklogItem ProposeEphemeris(
        Guid id,
        string title,
        int month,
        int day,
        int? eventYear,
        IEnumerable<string> referenceUrls,
        Guid? categoryId,
        Guid? sourceItemId)
    {
        if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(2024, month))
        {
            throw new DomainException("invalid-anniversary", "Fecha de efeméride no válida.");
        }

        var cleanTitle = Text.Require(title, TitleMaxLength, "title");
        var urls = (referenceUrls ?? [])
            .Select(SourceText.CanonicalUrl)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Take(MaxReferences)
            .ToArray();
        if (urls.Length == 0)
        {
            throw new DomainException("references-required", "Un tema necesita al menos una URL de referencia trazable.");
        }

        return new TopicBacklogItem(id)
        {
            Origin = TopicOrigin.Ephemeris,
            Status = TopicStatus.Proposed,
            Title = cleanTitle,
            AnniversaryMonth = month,
            AnniversaryDay = day,
            EventYear = eventYear,
            CategoryId = categoryId,
            ReferenceUrls = urls,
            SourceItemId = sourceItemId,
            TopicFingerprint = Fingerprint(cleanTitle, month, day, eventYear),
        };
    }

    /// <summary>Huella estable: fecha + año + titular normalizado.</summary>
    public static string Fingerprint(string title, int month, int day, int? year) =>
        SourceText.ContentHash($"{month:D2}-{day:D2} {year} {title}");
}
