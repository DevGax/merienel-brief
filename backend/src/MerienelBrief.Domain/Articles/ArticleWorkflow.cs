using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Articles;

/// <summary>
/// Única vía para cambiar el estado de un artículo (CLAUDE.md). Valida la transición, aplica las puertas
/// que dependen del propio artículo y devuelve el registro que debe guardarse junto al cambio.
/// </summary>
public static class ArticleWorkflow
{
    private static readonly Dictionary<ArticleStatus, ArticleStatus[]> Allowed = new()
    {
        [ArticleStatus.Discovered] = [ArticleStatus.Processing, ArticleStatus.Rejected],
        [ArticleStatus.Processing] = [ArticleStatus.PendingReview, ArticleStatus.Rejected],
        [ArticleStatus.PendingReview] = [ArticleStatus.Approved, ArticleStatus.Rejected, ArticleStatus.Processing],
        [ArticleStatus.Approved] = [ArticleStatus.Published, ArticleStatus.PendingReview, ArticleStatus.Archived],
        [ArticleStatus.Published] = [ArticleStatus.Archived],
        [ArticleStatus.Rejected] = [ArticleStatus.Archived],
        [ArticleStatus.Archived] = [],
    };

    public static bool CanTransition(ArticleStatus from, ArticleStatus to) => Allowed[from].Contains(to);

    /// <exception cref="DomainException">Transición no permitida o el artículo no supera las puertas.</exception>
    public static EditorialReview Transition(
        Article article, ArticleStatus to, ReviewAction action, Guid? reviewerId, string? notes, DateTimeOffset now, Guid reviewId)
    {
        ArgumentNullException.ThrowIfNull(article);
        var from = article.Status;

        if (!CanTransition(from, to))
        {
            throw new DomainException("invalid-transition", $"Un artículo en estado {from} no puede pasar a {to}.");
        }

        if (to is ArticleStatus.Approved or ArticleStatus.Published)
        {
            EnsurePublishable(article);
        }

        article.MoveTo(to, now);
        return EditorialReview.Record(reviewId, article.Id, reviewerId, action, from, to, notes, now);
    }

    /// <summary>
    /// Registro de una corrección o verificación de un editor que no cambia el estado: queda en el mismo
    /// historial que las transiciones. Solo en artículos aún no publicados.
    /// </summary>
    public static EditorialReview RecordEdit(Article article, Guid reviewerId, string? notes, DateTimeOffset now, Guid reviewId)
    {
        ArgumentNullException.ThrowIfNull(article);
        if (article.Status is not (ArticleStatus.PendingReview or ArticleStatus.Approved))
        {
            throw new DomainException("article_locked", "Solo se corrigen artículos en revisión o aprobados.");
        }

        return EditorialReview.Record(reviewId, article.Id, reviewerId, ReviewAction.Edit, article.Status, article.Status, notes, now);
    }

    /// <summary>Puertas mínimas: fuentes trazables, afirmaciones clave respaldadas y nunca contenido de muestra en una edición.</summary>
    private static void EnsurePublishable(Article article)
    {
        if (article.IsSample)
        {
            throw new DomainException("sample-not-publishable", "El contenido de muestra no se publica en ediciones.");
        }

        if (article.Sources.Count == 0)
        {
            throw new DomainException("missing-sources", "Ningún artículo se aprueba ni publica sin fuentes trazables.");
        }

        if (article.Kind == ArticleKind.News && article.Sources.All(s => s.Role != SourceRole.Primary))
        {
            throw new DomainException("missing-primary-source", "Una pieza de actualidad necesita al menos una fuente primaria.");
        }

        // Trazabilidad: una afirmación clave sin pasaje que la respalde bloquea la aprobación.
        if (article.Claims.Any(c => c.Importance == ClaimImportance.Key && !c.IsBacked))
        {
            throw new DomainException("unbacked-key-claims", "Hay afirmaciones clave sin respaldo verificado en las fuentes.");
        }

        if (article.KeyFacts.Count == 0)
        {
            throw new DomainException("missing-key-facts", "El artículo necesita al menos un dato clave.");
        }
    }
}
