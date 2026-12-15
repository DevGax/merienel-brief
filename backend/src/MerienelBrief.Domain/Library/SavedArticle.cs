namespace MerienelBrief.Domain.Library;

/// <summary>Artículo guardado por el lector. Guardar no da acceso al cuerpo: sigue las reglas de lectura.</summary>
public sealed class SavedArticle
{
    public SavedArticle(Guid userId, Guid articleId, DateTimeOffset savedAt)
    {
        UserId = userId;
        ArticleId = articleId;
        SavedAt = savedAt;
    }

    public Guid UserId { get; private set; }

    public Guid ArticleId { get; private set; }

    public DateTimeOffset SavedAt { get; private set; }
}
