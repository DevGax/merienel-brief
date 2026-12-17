using MerienelBrief.Domain.AI;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Audit;
using MerienelBrief.Domain.Catalog;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Domain.Library;
using MerienelBrief.Domain.Quality;
using MerienelBrief.Domain.Reading;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Domain.Topics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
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

    DbSet<ContentSource> ContentSources { get; }

    DbSet<SourceItem> SourceItems { get; }

    DbSet<StoryCluster> StoryClusters { get; }

    DbSet<JobRun> JobRuns { get; }

    DbSet<TopicBacklogItem> TopicBacklog { get; }

    DbSet<QualityEvaluation> QualityEvaluations { get; }

    /// <summary>Solo lectura desde la aplicación: se escribe con <c>IAiUsageLedger</c>.</summary>
    DbSet<AiUsageRecord> AiUsageRecords { get; }

    DbSet<Domain.Settings.EditorialSetting> EditorialSettings { get; }

    /// <summary>Solo inserción (ver <c>AuditLog</c>).</summary>
    DbSet<AuditLog> AuditLogs { get; }

    /// <summary>Para descartar cambios pendientes tras un fallo parcial (ingesta).</summary>
    ChangeTracker ChangeTracker { get; }

    /// <summary>Transacciones y SQL explícito (bloqueo de fila del temporizador).</summary>
    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
