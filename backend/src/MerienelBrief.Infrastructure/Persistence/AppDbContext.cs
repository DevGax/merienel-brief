using MerienelBrief.Application.Abstractions;
using MerienelBrief.Domain.Accounts;
using MerienelBrief.Domain.Audit;
using MerienelBrief.Domain.AI;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Quality;
using MerienelBrief.Domain.Catalog;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Domain.Library;
using MerienelBrief.Domain.Reading;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Domain.Topics;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace MerienelBrief.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, AppRole, Guid>(options), IAppDbContext, IDataProtectionKeyContext
{
    public const string AppSchema = "app";
    public const string IdentitySchema = "identity";
    public const string QuartzSchema = "quartz";
    public const string QuartzTablePrefix = "QRTZ_";

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<UserPreferences> UserPreferences => Set<UserPreferences>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Article> Articles => Set<Article>();

    public DbSet<ArticleQuestion> ArticleQuestions => Set<ArticleQuestion>();

    public DbSet<EditorialReview> EditorialReviews => Set<EditorialReview>();

    public DbSet<DailyEdition> DailyEditions => Set<DailyEdition>();

    public DbSet<DailyUsage> DailyUsage => Set<DailyUsage>();

    public DbSet<ReadingSession> ReadingSessions => Set<ReadingSession>();

    public DbSet<ReadingHistoryEntry> ReadingHistory => Set<ReadingHistoryEntry>();

    public DbSet<SavedArticle> SavedArticles => Set<SavedArticle>();

    public DbSet<QuestionAnswer> QuestionAnswers => Set<QuestionAnswer>();

    public DbSet<ContentSource> ContentSources => Set<ContentSource>();

    public DbSet<SourceItem> SourceItems => Set<SourceItem>();

    public DbSet<StoryCluster> StoryClusters => Set<StoryCluster>();

    public DbSet<JobRun> JobRuns => Set<JobRun>();

    public DbSet<TopicBacklogItem> TopicBacklog => Set<TopicBacklogItem>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<QualityEvaluation> QualityEvaluations => Set<QualityEvaluation>();

    public DbSet<AiUsageRecord> AiUsageRecords => Set<AiUsageRecord>();

    public DbSet<Domain.Settings.EditorialSetting> EditorialSettings => Set<Domain.Settings.EditorialSetting>();

    /// <summary>Claves de Data Protection compartidas por todas las instancias (tokens de email y de restablecimiento).</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>
    /// Versión del esquema de Identity fijada explícitamente (riesgo anotado en M1): la v1 es la que ya
    /// está en la base de datos; la v3 añadiría passkeys, que no se usan. Fijarla aquí hace que el modelo
    /// sea el mismo en tiempo de diseño (migraciones) y en ejecución.
    /// </summary>
    protected override Version SchemaVersion => IdentitySchemaVersions.Version1;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasDefaultSchema(AppSchema);
        builder.HasPostgresExtension("pg_trgm");
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        ConfigureIdentity(builder);

        // Tablas del JobStore de Quartz en su propio esquema, creadas por migración (no al arrancar).
        builder.AddQuartzTables(Database.ProviderName, tables =>
        {
            tables.Schema = QuartzSchema;
            tables.TablePrefix = QuartzTablePrefix;
        });
    }

    private static void ConfigureIdentity(ModelBuilder builder)
    {
        builder.Entity<AppUser>(b =>
        {
            b.ToTable("users", IdentitySchema);
            b.Property(u => u.DisplayName).HasMaxLength(80);
            b.Property(u => u.TimeZone).HasMaxLength(64).IsRequired();
            b.Property(u => u.PendingTimeZone).HasMaxLength(64);
            b.Property(u => u.BlockedReason).HasMaxLength(500);
            b.Ignore(u => u.TimeZoneSchedule);
        });
        builder.Entity<AppRole>(b =>
        {
            b.ToTable("roles", IdentitySchema);
            b.HasData(SystemRoles.All.Select(r => new AppRole
            {
                Id = r.Id,
                Name = r.Name,
                NormalizedName = r.Name.ToUpperInvariant(),
                ConcurrencyStamp = r.Id.ToString("N"),
            }));
        });
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles", IdentitySchema);
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims", IdentitySchema);
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins", IdentitySchema);
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens", IdentitySchema);
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims", IdentitySchema);
        builder.Entity<DataProtectionKey>().ToTable("data_protection_keys", AppSchema);
    }
}
