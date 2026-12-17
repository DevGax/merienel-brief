using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Editions;

public enum EditionStatus
{
    Draft,
    Ready,
    Published,
    Archived,
}

public enum EditionKind
{
    Full,
    Reduced,
    Fallback,
}

public enum EditionSlot
{
    Lead,
    News,
    Explainer,
    Brief,
}

/// <summary>
/// Edición diaria compartida: la misma para todos los lectores. Solo puede haber una publicada a la vez
/// (índice único parcial en BD); publicar una nueva archiva la anterior (<c>EditionPublisher</c>).
/// </summary>
public sealed class DailyEdition : AuditableEntity
{
    public const int TitleMaxLength = 160;
    public const int EditorNoteMaxLength = 600;

    private readonly List<DailyEditionArticle> _articles = [];

    private DailyEdition(Guid id, DateOnly editionDate, int number, EditionKind kind, string title, string editorNote)
        : base(id)
    {
        EditionDate = editionDate;
        Number = number;
        Kind = kind;
        Title = title;
        EditorNote = editorNote;
        Status = EditionStatus.Draft;
    }

    /// <summary>Fecha editorial (zona horaria editorial).</summary>
    public DateOnly EditionDate { get; private set; }

    /// <summary>Número correlativo de la edición («Edición nº 128»).</summary>
    public int Number { get; private set; }

    public EditionStatus Status { get; private set; }

    public EditionKind Kind { get; private set; }

    public string Title { get; private set; }

    public string EditorNote { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    /// <summary>Por qué se eligió cada pieza y por qué se dejaron fuera las demás (JSON; vacío si se compuso a mano).</summary>
    public string? SelectionRationale { get; private set; }

    public IReadOnlyList<DailyEditionArticle> Articles => _articles;

    public static DailyEdition CreateDraft(Guid id, DateOnly editionDate, int number, EditionKind kind, string title, string? editorNote)
    {
        if (id == Guid.Empty)
        {
            throw new DomainException("invalid_id", "La edición necesita un identificador.");
        }

        if (number <= 0)
        {
            throw new DomainException("invalid_edition_number", "El número de edición debe ser positivo.");
        }

        return new DailyEdition(
            id, editionDate, number, kind, Text.Require(title, TitleMaxLength, "edition_title"), Text.Optional(editorNote, EditorNoteMaxLength, "editor_note"));
    }

    /// <summary>Añade una pieza aprobada al final de la edición.</summary>
    public void AddArticle(Article article, EditionSlot slot)
    {
        ArgumentNullException.ThrowIfNull(article);
        if (Status != EditionStatus.Draft)
        {
            throw new DomainException("edition_locked", "Solo se componen ediciones en borrador.");
        }

        if (article.Status is not (ArticleStatus.Approved or ArticleStatus.Published) || article.IsSample || article.DeletedAt is not null)
        {
            throw new DomainException("article_not_eligible", "Solo entran en una edición artículos aprobados que no sean de muestra.");
        }

        if (_articles.Any(a => a.ArticleId == article.Id))
        {
            throw new DomainException("duplicate_article", "El artículo ya está en la edición.");
        }

        if (slot == EditionSlot.Lead && _articles.Any(a => a.Slot == EditionSlot.Lead))
        {
            throw new DomainException("duplicate_lead", "Una edición tiene una única pieza principal.");
        }

        _articles.Add(new DailyEditionArticle(Id, article.Id, _articles.Count + 1, slot));
    }

    public void RecordRationale(string? rationaleJson) => SelectionRationale = string.IsNullOrWhiteSpace(rationaleJson) ? null : rationaleJson;

    /// <summary>
    /// Vuelve a componer una edición aún no publicada: la deja en borrador, sin piezas, con el tipo y la
    /// nota indicados. Quien llama guarda antes de añadir las nuevas (la clave es edición + artículo).
    /// </summary>
    public void ResetComposition(EditionKind kind, string? editorNote)
    {
        if (Status is not (EditionStatus.Draft or EditionStatus.Ready))
        {
            throw new DomainException("edition_locked", "Una edición publicada o archivada no se recompone.");
        }

        _articles.Clear();
        Kind = kind;
        EditorNote = Text.Optional(editorNote, EditorNoteMaxLength, "editor_note");
        SelectionRationale = null;
        Status = EditionStatus.Draft;
    }

    public void MarkReady()
    {
        if (Status != EditionStatus.Draft)
        {
            throw new DomainException("invalid-transition", "Solo una edición en borrador pasa a lista.");
        }

        if (_articles.Count == 0)
        {
            throw new DomainException("empty_edition", "Una edición necesita al menos una pieza.");
        }

        Status = EditionStatus.Ready;
    }

    /// <summary>Publica la edición. Los artículos se publican aparte, con <see cref="ArticleWorkflow"/>.</summary>
    public void Publish(DateTimeOffset now)
    {
        if (Status != EditionStatus.Ready)
        {
            throw new DomainException("invalid-transition", "Solo se publica una edición lista.");
        }

        Status = EditionStatus.Published;
        PublishedAt = now;
    }

    public void Archive(DateTimeOffset now)
    {
        if (Status != EditionStatus.Published)
        {
            throw new DomainException("invalid-transition", "Solo se archiva la edición publicada.");
        }

        Status = EditionStatus.Archived;
        ArchivedAt = now;
    }
}

public sealed class DailyEditionArticle
{
    internal DailyEditionArticle(Guid editionId, Guid articleId, int position, EditionSlot slot)
    {
        EditionId = editionId;
        ArticleId = articleId;
        Position = position;
        Slot = slot;
    }

    public Guid EditionId { get; private set; }

    public Guid ArticleId { get; private set; }

    public int Position { get; private set; }

    public EditionSlot Slot { get; private set; }
}
