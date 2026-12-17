using MerienelBrief.Application.Abstractions;
using MerienelBrief.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Editions;

/// <summary>Resultado de búsqueda: titular y resumen, nunca el cuerpo.</summary>
public sealed record SearchResultDto(
    Guid ArticleId,
    string Slug,
    string Headline,
    string Summary,
    CategoryRefDto Category,
    int ReadingTimeSeconds,
    DateOnly EditionDate,
    bool InCurrentEdition);

public sealed record SearchResponseDto(string Query, IReadOnlyList<SearchResultDto> Results);

/// <summary>
/// Búsqueda de texto completo en español (raíces y sin distinguir tildes) sobre lo publicado: la edición
/// vigente y el archivo. Usa la columna generada <c>articles.search_vector</c> (migración
/// <c>ArchiveAndSearch</c>), que EF no mapea para no cargarla con cada artículo.
/// </summary>
public sealed class SearchQueries(IAppDbContext db)
{
    public const int MinQueryLength = 2;
    public const int MaxQueryLength = 200;
    public const int DefaultLimit = 20;
    public const int MaxLimit = 50;

    /// <exception cref="DomainException"><c>invalid-query</c> si la consulta es demasiado corta o larga.</exception>
    public async Task<SearchResponseDto> SearchAsync(string? query, string? categorySlug, int? limit, CancellationToken cancellationToken)
    {
        var q = (query ?? string.Empty).Trim();
        if (q.Length is < MinQueryLength or > MaxQueryLength)
        {
            throw new DomainException("invalid-query", $"Escribe entre {MinQueryLength} y {MaxQueryLength} caracteres.");
        }

        var size = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        Guid? categoryId = null;
        if (!string.IsNullOrWhiteSpace(categorySlug))
        {
            categoryId = await db.Categories.AsNoTracking().Where(c => c.Slug == categorySlug).Select(c => (Guid?)c.Id).SingleOrDefaultAsync(cancellationToken);
            if (categoryId is null)
            {
                return new SearchResponseDto(q, []);
            }
        }

        // Una consulta sin términos útiles (solo palabras vacías) da una tsquery vacía: sin resultados.
        var hits = await (categoryId is { } cat
                ? db.Database.SqlQuery<SearchHit>($"""
                    SELECT a.id, e.edition_date, (e.status = 'Published') AS current, ts_rank_cd(a.search_vector, q.query) AS rank
                    FROM app.articles a
                    JOIN app.daily_edition_articles ea ON ea.article_id = a.id
                    JOIN app.daily_editions e ON e.id = ea.edition_id AND e.published_at IS NOT NULL AND e.status IN ('Published', 'Archived')
                    CROSS JOIN websearch_to_tsquery('app.es_unaccent', {q}) AS q(query)
                    WHERE a.search_vector @@ q.query AND a.deleted_at IS NULL AND a.category_id = {cat}
                    ORDER BY rank DESC, e.edition_date DESC, a.id
                    LIMIT {size}
                    """)
                : db.Database.SqlQuery<SearchHit>($"""
                    SELECT a.id, e.edition_date, (e.status = 'Published') AS current, ts_rank_cd(a.search_vector, q.query) AS rank
                    FROM app.articles a
                    JOIN app.daily_edition_articles ea ON ea.article_id = a.id
                    JOIN app.daily_editions e ON e.id = ea.edition_id AND e.published_at IS NOT NULL AND e.status IN ('Published', 'Archived')
                    CROSS JOIN websearch_to_tsquery('app.es_unaccent', {q}) AS q(query)
                    WHERE a.search_vector @@ q.query AND a.deleted_at IS NULL
                    ORDER BY rank DESC, e.edition_date DESC, a.id
                    LIMIT {size}
                    """))
            .ToListAsync(cancellationToken);

        var ids = hits.Select(h => h.Id).ToList();
        var articles = await (
                from a in db.Articles.AsNoTracking()
                join c in db.Categories.AsNoTracking() on a.CategoryId equals c.Id
                where ids.Contains(a.Id)
                select new { a.Id, a.Slug, a.Headline, a.Summary, a.ReadingTimeSeconds, Category = new CategoryRefDto(c.Id, c.Slug, c.Name, c.AccentToken) })
            .ToDictionaryAsync(a => a.Id, cancellationToken);

        var results = hits
            .Where(h => articles.ContainsKey(h.Id))
            .Select(h =>
            {
                var a = articles[h.Id];
                return new SearchResultDto(a.Id, a.Slug, a.Headline, a.Summary, a.Category, a.ReadingTimeSeconds, h.EditionDate, h.Current);
            })
            .ToList();
        return new SearchResponseDto(q, results);
    }

    private sealed class SearchHit
    {
        public Guid Id { get; set; }

        public DateOnly EditionDate { get; set; }

        public bool Current { get; set; }

        public float Rank { get; set; }
    }
}
