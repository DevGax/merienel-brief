using MerienelBrief.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Catalog;

public sealed class CategoryQueries(IAppDbContext db)
{
    /// <summary>Categorías visibles para lectores: habilitadas, no eliminadas, en orden editorial.</summary>
    public async Task<IReadOnlyList<CategoryDto>> ListEnabledAsync(CancellationToken cancellationToken)
    {
        return await db.Categories
            .AsNoTracking()
            .Where(c => c.IsEnabled && c.DeletedAt == null)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .Select(c => new CategoryDto(c.Id, c.Slug, c.Name, c.Description, c.SortOrder, c.AccentToken))
            .ToListAsync(cancellationToken);
    }
}
