namespace MerienelBrief.Domain.Articles;

/// <summary>
/// Registro inmutable de cada transición de estado de un artículo: responde a «¿por qué se publicó o
/// rechazó?». <see cref="ReviewerId"/> es <c>null</c> cuando la transición la hace el sistema.
/// </summary>
public sealed class EditorialReview
{
    public const int NotesMaxLength = 2_000;

    private EditorialReview(
        Guid id, Guid articleId, Guid? reviewerId, ReviewAction action, ArticleStatus fromStatus, ArticleStatus toStatus, string notes, DateTimeOffset createdAt)
    {
        Id = id;
        ArticleId = articleId;
        ReviewerId = reviewerId;
        Action = action;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        Notes = notes;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid ArticleId { get; private set; }

    public Guid? ReviewerId { get; private set; }

    public ReviewAction Action { get; private set; }

    public ArticleStatus FromStatus { get; private set; }

    public ArticleStatus ToStatus { get; private set; }

    public string Notes { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    internal static EditorialReview Record(
        Guid id, Guid articleId, Guid? reviewerId, ReviewAction action, ArticleStatus from, ArticleStatus to, string? notes, DateTimeOffset now) =>
        new(id, articleId, reviewerId, action, from, to, Common.Text.Optional(notes, NotesMaxLength, "review_notes"), now);
}
