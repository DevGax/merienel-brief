using System.Globalization;
using MerienelBrief.Application.Abstractions;
using MerienelBrief.Application.Common;
using MerienelBrief.Application.Settings;
using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Reading;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Editions;

public sealed record ArchiveEditionItemDto(
    Guid Id, DateOnly EditionDate, int Number, EditionKind Kind, string Title, int Pieces, string? LeadHeadline, CategoryRefDto? LeadCategory);

public sealed record ArchiveEditionPageDto(IReadOnlyList<ArchiveEditionItemDto> Items, string? NextCursor, ArchiveReadingPolicy ReadingPolicy);

public sealed record ArchiveEditionDto(
    Guid Id,
    DateOnly EditionDate,
    int Number,
    EditionKind Kind,
    string Title,
    string EditorNote,
    DateTimeOffset PublishedAt,
    ArchiveReadingPolicy ReadingPolicy,
    IReadOnlyList<ArticleCardDto> Articles);

/// <summary>
/// Ediciones anteriores (docs/PRODUCT.md §5.3, ADR-005). Solo entran las que se publicaron y ya no están
/// vigentes: la edición de hoy no se puede leer por el archivo. Listados y tarjetas son libres; el cuerpo
/// de un artículo sigue la política del archivo.
/// </summary>
public sealed class ArchiveQueries(IAppDbContext db, EditionQueries editions, EditorialSettingsStore settings)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;

    /// <param name="cursor">Fecha (yyyy-MM-dd) de la última edición recibida; se devuelven las anteriores.</param>
    /// <exception cref="DomainException"><c>invalid-cursor</c> si el cursor no es una fecha.</exception>
    public async Task<ArchiveEditionPageDto> ListAsync(string? cursor, int? limit, CancellationToken cancellationToken)
    {
        var size = Math.Clamp(limit ?? DefaultPageSize, 1, MaxPageSize);
        DateOnly? before = null;
        if (!string.IsNullOrEmpty(cursor))
        {
            if (!DateOnly.TryParseExact(cursor, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                throw new DomainException("invalid-cursor", "El cursor no es válido.");
            }

            before = parsed;
        }

        var query = Archived();
        if (before is { } b)
        {
            query = query.Where(e => e.EditionDate < b);
        }

        var rows = await query
            .OrderByDescending(e => e.EditionDate)
            .Take(size + 1)
            .Select(e => new
            {
                e.Id,
                e.EditionDate,
                e.Number,
                e.Kind,
                e.Title,
                Pieces = e.Articles.Count,
                Lead = e.Articles.OrderBy(a => a.Position).Select(a => (Guid?)a.ArticleId).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var page = rows.Take(size).ToList();
        var leadIds = page.Where(r => r.Lead is not null).Select(r => r.Lead!.Value).ToList();
        var leads = await (
                from a in db.Articles.AsNoTracking()
                join c in db.Categories.AsNoTracking() on a.CategoryId equals c.Id
                where leadIds.Contains(a.Id)
                select new { a.Id, a.Headline, Category = new CategoryRefDto(c.Id, c.Slug, c.Name, c.AccentToken) })
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var items = page.Select(r =>
        {
            var lead = r.Lead is { } id && leads.TryGetValue(id, out var l) ? l : null;
            return new ArchiveEditionItemDto(r.Id, r.EditionDate, r.Number, r.Kind, r.Title, r.Pieces, lead?.Headline, lead?.Category);
        }).ToList();
        var next = rows.Count > size ? page[^1].EditionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
        return new ArchiveEditionPageDto(items, next, await PolicyAsync(cancellationToken));
    }

    /// <exception cref="NotFoundException">No hay una edición archivada en esa fecha.</exception>
    public async Task<ArchiveEditionDto> GetAsync(Guid userId, DateOnly date, CancellationToken cancellationToken)
    {
        var edition = await Archived().SingleOrDefaultAsync(e => e.EditionDate == date, cancellationToken)
            ?? throw new NotFoundException("edition-not-in-archive", "No hay ninguna edición archivada en esa fecha.");
        var cards = await editions.CardsAsync(userId, edition.Id, cancellationToken);
        return new ArchiveEditionDto(
            edition.Id, edition.EditionDate, edition.Number, edition.Kind, edition.Title, edition.EditorNote, edition.PublishedAt!.Value,
            await PolicyAsync(cancellationToken), cards);
    }

    /// <summary>Cuerpo de un artículo del archivo. Con la política compartida, solo si queda tiempo hoy.</summary>
    /// <exception cref="NotFoundException">El artículo no está en ninguna edición archivada.</exception>
    /// <exception cref="DomainException"><c>daily-limit-reached</c> con la política compartida y el tiempo agotado.</exception>
    public async Task<ArticleDto> GetArticleAsync(Guid userId, string slug, CancellationToken cancellationToken)
    {
        var match = await (
                from e in Archived()
                from ea in e.Articles
                join a in db.Articles.AsNoTracking() on ea.ArticleId equals a.Id
                where a.Slug == slug
                select new { e.Id, e.EditionDate, PublishedAt = e.PublishedAt!.Value, ArticleId = a.Id })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("article-not-in-archive", "El artículo no está en el archivo.");

        var metered = await PolicyAsync(cancellationToken) == ArchiveReadingPolicy.SharedDailyBudget;
        if (metered)
        {
            await editions.EnsureTimeLeftAsync(userId, cancellationToken);
        }

        var article = await editions.ArticleInEditionAsync(slug, [match.ArticleId], cancellationToken)
            ?? throw new NotFoundException("article-not-in-archive", "El artículo no está en el archivo.");
        return await editions.BuildArticleAsync(userId, match.Id, match.EditionDate, match.PublishedAt, article, metered, cancellationToken);
    }

    public async Task<ArchiveReadingPolicy> PolicyAsync(CancellationToken cancellationToken) =>
        (await settings.GetAsync(cancellationToken)).Values.Archive.ReadingPolicy;

    private IQueryable<DailyEdition> Archived() =>
        db.DailyEditions.AsNoTracking().Where(e => e.Status == EditionStatus.Archived && e.PublishedAt != null);
}
