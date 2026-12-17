using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Editions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MerienelBrief.Infrastructure.Persistence.Configurations;

internal sealed class DailyEditionConfiguration : IEntityTypeConfiguration<DailyEdition>
{
    public void Configure(EntityTypeBuilder<DailyEdition> builder)
    {
        builder.ToTable("daily_editions", t =>
        {
            t.HasCheckConstraint("ck_daily_editions_status", EnumCheck.Sql<EditionStatus>("status"));
            t.HasCheckConstraint("ck_daily_editions_kind", EnumCheck.Sql<EditionKind>("kind"));
            t.HasCheckConstraint("ck_daily_editions_number", "number > 0");
        });
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Title).HasMaxLength(DailyEdition.TitleMaxLength).IsRequired();
        builder.Property(e => e.EditorNote).HasMaxLength(DailyEdition.EditorNoteMaxLength).IsRequired();
        builder.Property(e => e.SelectionRationale).HasColumnType("jsonb");
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(e => e.EditionDate).IsUnique();
        builder.HasIndex(e => e.Number).IsUnique();
        // Solo una edición vigente: dos publicaciones simultáneas no pueden coexistir.
        builder.HasIndex(e => e.Status).IsUnique().HasFilter("status = 'Published'").HasDatabaseName("ux_daily_editions_single_published");

        builder.HasMany(e => e.Articles).WithOne().HasForeignKey(a => a.EditionId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Articles).HasField("_articles").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class DailyEditionArticleConfiguration : IEntityTypeConfiguration<DailyEditionArticle>
{
    public void Configure(EntityTypeBuilder<DailyEditionArticle> builder)
    {
        builder.ToTable("daily_edition_articles", t => t.HasCheckConstraint("ck_daily_edition_articles_slot", EnumCheck.Sql<EditionSlot>("slot")));
        builder.HasKey(a => new { a.EditionId, a.ArticleId });
        builder.Property(a => a.Slot).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(a => new { a.EditionId, a.Position }).IsUnique();
        builder.HasIndex(a => a.ArticleId);
        builder.HasOne<Article>().WithMany().HasForeignKey(a => a.ArticleId).OnDelete(DeleteBehavior.Restrict);
    }
}
