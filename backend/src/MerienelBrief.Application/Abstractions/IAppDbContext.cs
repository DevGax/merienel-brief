using MerienelBrief.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Abstractions;

/// <summary>
/// Puerto de persistencia. EF Core ya es unidad de trabajo y repositorio (ADR-003):
/// los servicios de aplicación consultan los DbSet directamente.
/// </summary>
public interface IAppDbContext
{
    DbSet<Category> Categories { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
