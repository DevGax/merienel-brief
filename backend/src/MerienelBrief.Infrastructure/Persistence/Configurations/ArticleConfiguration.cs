using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Catalog;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Domain.Topics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MerienelBrief.Infrastructure.Persistence.Configurations;

internal sealed class ArticleConfiguration : IEntityTypeConfiguration<Article>
{
    public void Configure(EntityTypeBuilder<Article> builder)
    {
        builder.ToTable("articles", t =>
        {
            t.HasCheckConstraint("ck_articles_kind", EnumCheck.Sql<ArticleKind>("kind"));
            t.HasCheckConstraint("ck_articles_status", EnumCheck.Sql<ArticleStatus>("status"));
            t.HasCheckConstraint("ck_articles_reading_time", "reading_time_seconds > 0");
            // Ningún contenido de muestra llega a publicarse (refuerzo en BD de la regla del dominio).
            t.HasCheckConstraint("ck_articles_sample_not_published", "NOT (is_sample AND status = 'Published')");
        });
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Slug).HasMaxLength(Slug.MaxLength).IsRequired();
        builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Headline).HasMaxLength(Article.HeadlineMaxLength).IsRequired();
        builder.Property(a => a.Subheadline).HasMaxLength(Article.SubheadlineMaxLength).IsRequired();
        builder.Property(a => a.Summary).HasMaxLength(Article.SummaryMaxLength).IsRequired();
        builder.Property(a => a.BodyMarkdown).HasMaxLength(Article.BodyMaxLength).IsRequired();
        builder.Property(a => a.Context).HasMaxLength(Article.ContextMaxLength).IsRequired();
        builder.Property(a => a.KeyFacts).IsRequired();
        builder.Property(a => a.Language).HasMaxLength(8).IsRequired();
        builder.Property(a => a.PromptVersion).HasMaxLength(200).IsRequired();
        builder.Property(a => a.QualityScore).HasPrecision(5, 4);
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(a => a.Slug).IsUnique();
        // Como mucho un artículo por historia y por tema (CONTENT_PIPELINE §4, job 4).
        builder.HasIndex(a => a.ClusterId).IsUnique().HasFilter("cluster_id IS NOT NULL");
        builder.HasIndex(a => a.TopicId).IsUnique().HasFilter("topic_id IS NOT NULL");
        builder.HasOne<StoryCluster>().WithMany().HasForeignKey(a => a.ClusterId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<TopicBacklogItem>().WithMany().HasForeignKey(a => a.TopicId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(a => new { a.Status, a.CategoryId });
        builder.HasOne<Category>().WithMany().HasForeignKey(a => a.CategoryId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.Sections).WithOne().HasForeignKey(s => s.ArticleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(a => a.Sources).WithOne().HasForeignKey(s => s.ArticleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(a => a.Questions).WithOne().HasForeignKey(q => q.ArticleId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(a => a.Sections).HasField("_sections").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(a => a.Sources).HasField("_sources").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(a => a.Questions).HasField("_questions").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(a => a.Claims).WithOne().HasForeignKey(c => c.ArticleId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(a => a.Claims).HasField("_claims").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ArticleClaimConfiguration : IEntityTypeConfiguration<ArticleClaim>
{
    public void Configure(EntityTypeBuilder<ArticleClaim> builder)
    {
        builder.ToTable("article_claims", t =>
        {
            t.HasCheckConstraint("ck_article_claims_importance", EnumCheck.Sql<ClaimImportance>("importance"));
            t.HasCheckConstraint("ck_article_claims_support", EnumCheck.Sql<ClaimSupport>("support_status"));
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.ClaimText).HasMaxLength(ArticleClaim.TextMaxLength).IsRequired();
        builder.Property(c => c.Importance).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Support).HasColumnName("support_status").HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(c => new { c.ArticleId, c.Position }).IsUnique();
        builder.HasMany(c => c.Evidence).WithOne().HasForeignKey(e => e.ClaimId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Evidence).HasField("_evidence").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ClaimEvidenceConfiguration : IEntityTypeConfiguration<ClaimEvidence>
{
    public void Configure(EntityTypeBuilder<ClaimEvidence> builder)
    {
        builder.ToTable("claim_evidence");
        builder.HasKey(e => new { e.ClaimId, e.SourceItemId });
        builder.Property(e => e.QuoteSnippet).HasMaxLength(ClaimEvidence.QuoteMaxLength);
        builder.Property(e => e.Locator).HasMaxLength(ClaimEvidence.LocatorMaxLength).IsRequired();
        // Las entradas que respaldan un artículo se marcan «Used» y la limpieza no las purga; si se borran
        // a mano, la evidencia desaparece con ellas (Restrict lo impediría).
        builder.HasOne<SourceItem>().WithMany().HasForeignKey(e => e.SourceItemId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(e => e.SourceItemId);
    }
}

internal sealed class ArticleSectionConfiguration : IEntityTypeConfiguration<ArticleSection>
{
    public void Configure(EntityTypeBuilder<ArticleSection> builder)
    {
        builder.ToTable("article_sections");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Heading).HasMaxLength(ArticleSection.HeadingMaxLength).IsRequired();
        builder.Property(s => s.BodyMarkdown).HasMaxLength(Article.BodyMaxLength).IsRequired();
        builder.HasIndex(s => new { s.ArticleId, s.Position }).IsUnique();
    }
}

internal sealed class ArticleSourceConfiguration : IEntityTypeConfiguration<ArticleSource>
{
    public void Configure(EntityTypeBuilder<ArticleSource> builder)
    {
        builder.ToTable("article_sources", t => t.HasCheckConstraint("ck_article_sources_role", EnumCheck.Sql<SourceRole>("role")));
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Role).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Publisher).HasMaxLength(ArticleSource.PublisherMaxLength).IsRequired();
        builder.Property(s => s.CitedTitle).HasMaxLength(ArticleSource.TitleMaxLength).IsRequired();
        builder.Property(s => s.CitedUrl).HasMaxLength(ArticleSource.UrlMaxLength).IsRequired();
        builder.HasIndex(s => new { s.ArticleId, s.Position }).IsUnique();
        builder.HasOne<SourceItem>().WithMany().HasForeignKey(s => s.SourceItemId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class ArticleQuestionConfiguration : IEntityTypeConfiguration<ArticleQuestion>
{
    public void Configure(EntityTypeBuilder<ArticleQuestion> builder)
    {
        builder.ToTable("article_questions", t => t.HasCheckConstraint(
            "ck_article_questions_correct_option", "correct_option >= 0 AND correct_option < cardinality(options)"));
        builder.HasKey(q => q.Id);
        builder.Property(q => q.Id).ValueGeneratedNever();
        builder.Property(q => q.Prompt).HasMaxLength(ArticleQuestion.PromptMaxLength).IsRequired();
        builder.Property(q => q.Options).IsRequired();
        builder.Property(q => q.Explanation).HasMaxLength(ArticleQuestion.ExplanationMaxLength).IsRequired();
        builder.HasIndex(q => new { q.ArticleId, q.Position }).IsUnique();
    }
}

internal sealed class EditorialReviewConfiguration : IEntityTypeConfiguration<EditorialReview>
{
    public void Configure(EntityTypeBuilder<EditorialReview> builder)
    {
        builder.ToTable("editorial_reviews", t =>
        {
            t.HasCheckConstraint("ck_editorial_reviews_action", EnumCheck.Sql<ReviewAction>("action"));
            t.HasCheckConstraint("ck_editorial_reviews_from_status", EnumCheck.Sql<ArticleStatus>("from_status"));
            t.HasCheckConstraint("ck_editorial_reviews_to_status", EnumCheck.Sql<ArticleStatus>("to_status"));
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Action).HasConversion<string>().HasMaxLength(30);
        builder.Property(r => r.FromStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.ToStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Notes).HasMaxLength(EditorialReview.NotesMaxLength).IsRequired();
        builder.HasIndex(r => new { r.ArticleId, r.CreatedAt });
        builder.HasOne<Article>().WithMany().HasForeignKey(r => r.ArticleId).OnDelete(DeleteBehavior.Restrict);
        // El revisor puede borrar su cuenta: el registro se conserva sin autor (RGPD).
        builder.HasOne<Identity.AppUser>().WithMany().HasForeignKey(r => r.ReviewerId).OnDelete(DeleteBehavior.SetNull);
    }
}
