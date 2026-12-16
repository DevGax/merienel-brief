using MerienelBrief.Domain.Audit;
using MerienelBrief.Domain.Catalog;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Domain.Topics;
using MerienelBrief.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MerienelBrief.Infrastructure.Persistence.Configurations;

internal sealed class ContentSourceConfiguration : IEntityTypeConfiguration<ContentSource>
{
    public void Configure(EntityTypeBuilder<ContentSource> builder)
    {
        builder.ToTable("content_sources", t =>
        {
            t.HasCheckConstraint("ck_content_sources_connector", EnumCheck.Sql<SourceConnector>("connector"));
            t.HasCheckConstraint("ck_content_sources_license_type", EnumCheck.Sql<LicenseType>("license_type"));
            t.HasCheckConstraint("ck_content_sources_usage_mode", EnumCheck.Sql<UsageMode>("usage_mode"));
            t.HasCheckConstraint("ck_content_sources_reliability", "reliability_tier BETWEEN 1 AND 3");
            t.HasCheckConstraint("ck_content_sources_interval",
                $"fetch_interval_minutes BETWEEN {ContentSource.MinFetchIntervalMinutes} AND {ContentSource.MaxFetchIntervalMinutes}");

            // Regla de dominio en la base de datos: una fuente sin licencia verificada no se habilita.
            t.HasCheckConstraint("ck_content_sources_enabled_requires_license",
                "NOT is_enabled OR (license_type <> 'Unverified' AND license_verified_at IS NOT NULL)");
        });
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(ContentSource.NameMaxLength).IsRequired();
        builder.Property(s => s.Connector).HasConversion<string>().HasMaxLength(30);
        builder.Property(s => s.EndpointUrl).HasMaxLength(ContentSource.UrlMaxLength).IsRequired();
        builder.Property(s => s.HomepageUrl).HasMaxLength(ContentSource.UrlMaxLength).IsRequired();
        builder.Property(s => s.Language).HasMaxLength(8).IsRequired();
        builder.Property(s => s.LicenseType).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.LicenseUrl).HasMaxLength(ContentSource.UrlMaxLength).IsRequired();
        builder.Property(s => s.LicenseNote).HasMaxLength(ContentSource.NoteMaxLength).IsRequired();
        builder.Property(s => s.UsageMode).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.DisabledReason).HasMaxLength(ContentSource.NoteMaxLength).IsRequired();
        builder.Property(s => s.ETag).HasMaxLength(500);
        builder.Property(s => s.LastModified).HasMaxLength(100);
        builder.Property(s => s.LastError).HasMaxLength(ContentSource.ErrorMaxLength).IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();
        builder.Ignore(s => s.AllowsExcerpt);
        builder.Ignore(s => s.LicenseIsVerified);
        builder.HasIndex(s => s.EndpointUrl).IsUnique();
        builder.HasOne<Category>().WithMany().HasForeignKey(s => s.DefaultCategoryId).OnDelete(DeleteBehavior.SetNull);

        builder.HasData(SourceSeed.Items.Select(i => new
        {
            i.Id,
            i.Name,
            i.Connector,
            i.EndpointUrl,
            i.HomepageUrl,
            i.Language,
            LicenseType = i.License,
            i.LicenseUrl,
            i.LicenseNote,
            LicenseVerifiedAt = i.License == LicenseType.Unverified ? (DateTimeOffset?)null : i.VerifiedOn,
            UsageMode = i.Usage,
            ReliabilityTier = i.Tier,
            DefaultCategoryId = SourceSeed.CategoryIdFor(i.CategoryOrder),
            FetchIntervalMinutes = i.IntervalMinutes,
            IsEnabled = i.Enabled,
            i.DisabledReason,
            ConsecutiveFailures = 0,
            LastError = string.Empty,
            CreatedAt = i.VerifiedOn,
            UpdatedAt = i.VerifiedOn,
        }));
    }
}

internal sealed class SourceItemConfiguration : IEntityTypeConfiguration<SourceItem>
{
    public void Configure(EntityTypeBuilder<SourceItem> builder)
    {
        builder.ToTable("source_items", t => t.HasCheckConstraint("ck_source_items_status", EnumCheck.Sql<SourceItemStatus>("status")));
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.ExternalId).HasMaxLength(SourceItem.ExternalIdMaxLength).IsRequired();
        builder.Property(i => i.CanonicalUrl).HasMaxLength(ContentSource.UrlMaxLength).IsRequired();
        builder.Property(i => i.Title).HasMaxLength(SourceItem.TitleMaxLength + 1).IsRequired();
        builder.Property(i => i.Excerpt).HasMaxLength(SourceItem.ExcerptMaxLength + 1);
        builder.Property(i => i.Author).HasMaxLength(SourceItem.AuthorMaxLength + 1);
        builder.Property(i => i.Language).HasMaxLength(8).IsRequired();
        builder.Property(i => i.ContentHash).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(i => i.Metadata).HasColumnType("jsonb");
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.DiscardReason).HasMaxLength(500).IsRequired();
        builder.HasIndex(i => new { i.SourceId, i.ExternalId }).IsUnique();
        // No es única: dos efemérides distintas pueden citar la misma página (ADR-025). Los feeds deduplican por URL en la aplicación.
        builder.HasIndex(i => i.CanonicalUrl);
        builder.HasIndex(i => new { i.Status, i.PublishedAt });
        builder.HasIndex(i => i.ContentHash);
        builder.HasIndex(i => i.FetchedAt);
        builder.HasOne<ContentSource>().WithMany().HasForeignKey(i => i.SourceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoryCluster>().WithMany().HasForeignKey(i => i.ClusterId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class StoryClusterConfiguration : IEntityTypeConfiguration<StoryCluster>
{
    public void Configure(EntityTypeBuilder<StoryCluster> builder)
    {
        builder.ToTable("story_clusters", t =>
        {
            t.HasCheckConstraint("ck_story_clusters_status", EnumCheck.Sql<StoryClusterStatus>("status"));
            t.HasCheckConstraint("ck_story_clusters_item_count", "item_count >= 0");
            t.HasCheckConstraint("ck_story_clusters_triage_status", EnumCheck.Sql<TriageStatus>("triage_status"));
            t.HasCheckConstraint("ck_story_clusters_relevance", "relevance IS NULL OR relevance BETWEEN 0 AND 1");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.TopicLabel).HasMaxLength(StoryCluster.TopicMaxLength + 1).IsRequired();
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.TriageStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.TriageReason).HasMaxLength(TriageVerdict.ReasonMaxLength).IsRequired();
        builder.Property(c => c.TriagePromptVersion).HasMaxLength(100).IsRequired();
        builder.HasIndex(c => new { c.Status, c.LastSeenAt });
        builder.HasIndex(c => new { c.TriageStatus, c.Relevance });
        builder.HasOne<Category>().WithMany().HasForeignKey(c => c.CategoryId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class JobRunConfiguration : IEntityTypeConfiguration<JobRun>
{
    public void Configure(EntityTypeBuilder<JobRun> builder)
    {
        builder.ToTable("content_generation_runs", t =>
        {
            t.HasCheckConstraint("ck_content_generation_runs_kind", EnumCheck.Sql<JobKind>("kind"));
            t.HasCheckConstraint("ck_content_generation_runs_trigger", EnumCheck.Sql<JobTrigger>("trigger"));
            t.HasCheckConstraint("ck_content_generation_runs_status", EnumCheck.Sql<JobRunStatus>("status"));
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(30);
        builder.Property(r => r.Trigger).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(r => r.IdempotencyKey).HasMaxLength(JobRun.KeyMaxLength).IsRequired();
        builder.Property(r => r.ErrorSummary).HasMaxLength(JobRun.ErrorMaxLength).IsRequired();
        builder.Property(r => r.Details).HasColumnType("jsonb");

        // Idempotencia: el mismo disparo (tipo + clave) solo se registra y procesa una vez en todo el clúster.
        builder.HasIndex(r => new { r.Kind, r.IdempotencyKey }).IsUnique();
        builder.HasIndex(r => r.StartedAt).IsDescending();
    }
}

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).UseIdentityAlwaysColumn();
        builder.Property(a => a.ActorRole).HasMaxLength(30).IsRequired();
        builder.Property(a => a.Action).HasMaxLength(AuditLog.ActionMaxLength).IsRequired();
        builder.Property(a => a.EntityType).HasMaxLength(AuditLog.EntityTypeMaxLength).IsRequired();
        builder.Property(a => a.EntityId).HasMaxLength(AuditLog.EntityIdMaxLength).IsRequired();
        builder.Property(a => a.Before).HasColumnType("jsonb");
        builder.Property(a => a.After).HasColumnType("jsonb");
        builder.Property(a => a.Ip).HasMaxLength(64);
        builder.Property(a => a.CorrelationId).HasMaxLength(100);
        builder.HasIndex(a => a.OccurredAt).IsDescending();
        builder.HasIndex(a => new { a.EntityType, a.EntityId });
        builder.HasIndex(a => a.ActorId);
    }
}

internal sealed class TopicBacklogConfiguration : IEntityTypeConfiguration<TopicBacklogItem>
{
    public void Configure(EntityTypeBuilder<TopicBacklogItem> builder)
    {
        builder.ToTable("topic_backlog", t =>
        {
            t.HasCheckConstraint("ck_topic_backlog_origin", EnumCheck.Sql<TopicOrigin>("origin"));
            t.HasCheckConstraint("ck_topic_backlog_status", EnumCheck.Sql<TopicStatus>("status"));
            t.HasCheckConstraint("ck_topic_backlog_anniversary",
                "(anniversary_month IS NULL AND anniversary_day IS NULL) OR (anniversary_month BETWEEN 1 AND 12 AND anniversary_day BETWEEN 1 AND 31)");
            t.HasCheckConstraint("ck_topic_backlog_references", "cardinality(reference_urls) >= 1");
            t.HasCheckConstraint("ck_topic_backlog_relevance", "relevance IS NULL OR relevance BETWEEN 0 AND 1");
        });
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Origin).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Title).HasMaxLength(TopicBacklogItem.TitleMaxLength).IsRequired();
        builder.Property(t => t.Summary).HasMaxLength(TopicBacklogItem.SummaryMaxLength).IsRequired();
        builder.Property(t => t.TopicFingerprint).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(t => t.ReferenceUrls).IsRequired();
        builder.Property(t => t.TriageReason).HasMaxLength(TriageVerdict.ReasonMaxLength).IsRequired();
        builder.Property(t => t.TriagePromptVersion).HasMaxLength(100).IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasIndex(t => t.TopicFingerprint).IsUnique();
        builder.HasIndex(t => new { t.Status, t.AnniversaryMonth, t.AnniversaryDay });

        // Búsqueda de temas parecidos por similitud de titular (pg_trgm), para no repetir temas.
        builder.HasIndex(t => t.Title).HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasOne<Category>().WithMany().HasForeignKey(t => t.CategoryId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<SourceItem>().WithMany().HasForeignKey(t => t.SourceItemId).OnDelete(DeleteBehavior.SetNull);
    }
}
