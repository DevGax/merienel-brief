using MerienelBrief.Domain.Catalog;
using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Articles;

/// <summary>
/// Artículo editorial. Su estado solo cambia a través de <see cref="ArticleWorkflow"/>, que valida la
/// transición, aplica las puertas de calidad y deja constancia en <see cref="EditorialReview"/>.
/// </summary>
public sealed class Article : AuditableEntity
{
    public const int HeadlineMaxLength = 160;
    public const int SubheadlineMaxLength = 300;
    public const int SummaryMaxLength = 600;
    public const int BodyMaxLength = 20_000;
    public const int ContextMaxLength = 2_000;
    public const int KeyFactMaxLength = 280;
    public const int MaxKeyFacts = 5;

    /// <summary>Velocidad de lectura para estimar el tiempo de cada pieza (palabras por minuto).</summary>
    public const int WordsPerMinute = 200;

    private readonly List<ArticleSection> _sections = [];
    private readonly List<ArticleSource> _sources = [];
    private readonly List<ArticleQuestion> _questions = [];
    private readonly List<ArticleClaim> _claims = [];

    /// <summary>Materialización desde la base de datos.</summary>
    private Article()
        : base(Guid.Empty)
    {
        Slug = Headline = Subheadline = Summary = BodyMarkdown = Context = Language = string.Empty;
        KeyFacts = [];
    }

    private Article(
        Guid id, string slug, ArticleKind kind, Guid categoryId, string headline, string subheadline, string summary,
        string bodyMarkdown, string context, List<string> keyFacts, bool isSample)
        : base(id)
    {
        Slug = slug;
        Kind = kind;
        CategoryId = categoryId;
        Headline = headline;
        Subheadline = subheadline;
        Summary = summary;
        BodyMarkdown = bodyMarkdown;
        Context = context;
        KeyFacts = keyFacts;
        IsSample = isSample;
        Status = ArticleStatus.Discovered;
        Language = "es";
    }

    public string Slug { get; private set; }

    public ArticleKind Kind { get; private set; }

    public Guid CategoryId { get; private set; }

    public ArticleStatus Status { get; private set; }

    public string Headline { get; private set; }

    public string Subheadline { get; private set; }

    public string Summary { get; private set; }

    /// <summary>Entradilla y cuerpo inicial (Markdown restringido: párrafos, negrita y cursiva).</summary>
    public string BodyMarkdown { get; private set; }

    /// <summary>Cuadro «Contexto». Vacío si la pieza no lo necesita.</summary>
    public string Context { get; private set; }

    /// <summary>Datos clave: alimentan «Lo que hoy has aprendido» en el cierre, sin generar nada en el momento.</summary>
    public IReadOnlyList<string> KeyFacts { get; private set; }

    public int ReadingTimeSeconds { get; private set; }

    public string Language { get; private set; }

    /// <summary>Contenido de muestra para páginas públicas: nunca entra en una edición.</summary>
    public bool IsSample { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>Historia de la que nace la pieza (como mucho un artículo por historia).</summary>
    public Guid? ClusterId { get; private set; }

    /// <summary>Tema del backlog del que nace la pieza (como mucho un artículo por tema).</summary>
    public Guid? TopicId { get; private set; }

    /// <summary>Versión de los prompts que generaron el texto; vacía en artículos escritos a mano.</summary>
    public string PromptVersion { get; private set; } = string.Empty;

    /// <summary>Tema sensible según el triaje: siempre pasa por revisión humana.</summary>
    public bool IsSensitive { get; private set; }

    /// <summary>Puntuación de calidad de la última evaluación (0–1).</summary>
    public decimal? QualityScore { get; private set; }

    public IReadOnlyList<ArticleClaim> Claims => _claims;

    public IReadOnlyList<ArticleSection> Sections => _sections;

    public IReadOnlyList<ArticleSource> Sources => _sources;

    public IReadOnlyList<ArticleQuestion> Questions => _questions;

    public static Article Create(
        Guid id, string slug, ArticleKind kind, Guid categoryId, string headline, string subheadline, string summary,
        string bodyMarkdown, string? context, IReadOnlyList<string> keyFacts, bool isSample = false)
    {
        if (id == Guid.Empty || categoryId == Guid.Empty)
        {
            throw new DomainException("invalid_id", "El artículo necesita identificador y categoría.");
        }

        ArgumentNullException.ThrowIfNull(keyFacts);
        if (keyFacts.Count > MaxKeyFacts)
        {
            throw new DomainException("invalid_key_facts", $"Un artículo tiene como máximo {MaxKeyFacts} datos clave.");
        }

        var article = new Article(
            id,
            Catalog.Slug.Validate(slug),
            kind,
            categoryId,
            Text.Require(headline, HeadlineMaxLength, "headline"),
            Text.Optional(subheadline, SubheadlineMaxLength, "subheadline"),
            Text.Require(summary, SummaryMaxLength, "summary"),
            Text.Require(bodyMarkdown, BodyMaxLength, "body"),
            Text.Optional(context, ContextMaxLength, "context"),
            keyFacts.Select(f => Text.Require(f, KeyFactMaxLength, "key_fact")).ToList(),
            isSample);
        article.RecalculateReadingTime();
        return article;
    }

    /// <summary>Corrección de un editor: mismo control de longitudes que al crear; el tiempo de lectura se recalcula.</summary>
    public void Edit(string headline, string subheadline, string summary, string bodyMarkdown, string? context, IReadOnlyList<string> keyFacts)
    {
        EnsureEditable();
        ArgumentNullException.ThrowIfNull(keyFacts);
        if (keyFacts.Count is 0 or > MaxKeyFacts)
        {
            throw new DomainException("invalid_key_facts", $"Un artículo tiene de 1 a {MaxKeyFacts} datos clave.");
        }

        Headline = Text.Require(headline, HeadlineMaxLength, "headline");
        Subheadline = Text.Optional(subheadline, SubheadlineMaxLength, "subheadline");
        Summary = Text.Require(summary, SummaryMaxLength, "summary");
        BodyMarkdown = Text.Require(bodyMarkdown, BodyMaxLength, "body");
        Context = Text.Optional(context, ContextMaxLength, "context");
        KeyFacts = keyFacts.Select(f => Text.Require(f, KeyFactMaxLength, "key_fact")).ToList();
        RecalculateReadingTime();
    }

    public void AddSection(Guid id, string heading, string bodyMarkdown)
    {
        EnsureEditable();
        _sections.Add(ArticleSection.Create(id, _sections.Count + 1, heading, bodyMarkdown));
        RecalculateReadingTime();
    }

    public void AddSource(Guid id, SourceRole role, string publisher, string citedTitle, string citedUrl, DateTimeOffset accessedAt, Guid? sourceItemId = null)
    {
        EnsureEditable();
        if (_sources.Any(s => string.Equals(s.CitedUrl, citedUrl, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainException("duplicate_source", "Esa fuente ya está citada en el artículo.");
        }

        _sources.Add(ArticleSource.Create(id, _sources.Count + 1, role, publisher, citedTitle, citedUrl, accessedAt, sourceItemId));
    }

    public ArticleClaim AddClaim(Guid id, string claimText, ClaimImportance importance)
    {
        EnsureEditable();
        var claim = ArticleClaim.Create(id, _claims.Count + 1, claimText, importance);
        _claims.Add(claim);
        return claim;
    }

    /// <summary>Origen de una pieza generada por el pipeline (una historia o un tema, nunca ambos).</summary>
    public void RecordGeneration(Guid? clusterId, Guid? topicId, string promptVersion, bool isSensitive)
    {
        EnsureEditable();
        if (clusterId is null == topicId is null)
        {
            throw new DomainException("invalid-origin", "Una pieza generada nace de una historia o de un tema.");
        }

        ClusterId = clusterId;
        TopicId = topicId;
        PromptVersion = Text.Require(promptVersion, 100, "prompt_version");
        IsSensitive = isSensitive;
    }

    public void RecordQualityScore(decimal score)
    {
        if (score is < 0 or > 1)
        {
            throw new DomainException("invalid-quality-score", "La puntuación va de 0 a 1.");
        }

        QualityScore = decimal.Round(score, 4);
    }

    public void AddQuestion(Guid id, string prompt, IReadOnlyList<string> options, int correctOption, string explanation)
    {
        EnsureEditable();
        _questions.Add(ArticleQuestion.Create(id, _questions.Count + 1, prompt, options, correctOption, explanation));
    }

    /// <summary>Solo <see cref="ArticleWorkflow"/> cambia el estado.</summary>
    internal void MoveTo(ArticleStatus status, DateTimeOffset now)
    {
        Status = status;
        if (status == ArticleStatus.Published)
        {
            PublishedAt ??= now;
        }
    }

    private void EnsureEditable()
    {
        if (Status is ArticleStatus.Published or ArticleStatus.Archived)
        {
            throw new DomainException("article_locked", "Un artículo publicado o archivado no se modifica así.");
        }
    }

    private void RecalculateReadingTime()
    {
        var words = CountWords(Headline) + CountWords(Subheadline) + CountWords(BodyMarkdown) + CountWords(Context)
            + _sections.Sum(s => CountWords(s.Heading) + CountWords(s.BodyMarkdown));
        ReadingTimeSeconds = Math.Max(30, (int)Math.Ceiling(words * 60.0 / WordsPerMinute));
    }

    private static int CountWords(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;
}
