using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Catalog;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Library;
using MerienelBrief.Domain.Reading;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace MerienelBrief.Application.Abstractions;

/// <summary>
/// Puerto de persistencia. EF Core ya es unidad de trabajo y repositorio (ADR-003):
/// los servicios de aplicación consultan los DbSet directamente.
/// </summary>
public interface IAppDbContext
{
    DbSet<Category> Categories { get; }

    DbSet<Article> Articles { get; }

    DbSet<ArticleQuestion> ArticleQuestions { get; }

    DbSet<EditorialReview> EditorialReviews { get; }

    DbSet<DailyEdition> DailyEditions { get; }

    DbSet<DailyUsage> DailyUsage { get; }

    DbSet<ReadingSession> ReadingSessions { get; }

    DbSet<ReadingHistoryEntry> ReadingHistory { get; }

    DbSet<SavedArticle> SavedArticles { get; }

    DbSet<QuestionAnswer> QuestionAnswers { get; }

    /// <summary>Transacciones y SQL explícito (bloqueo de fila del temporizador).</summary>
    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
