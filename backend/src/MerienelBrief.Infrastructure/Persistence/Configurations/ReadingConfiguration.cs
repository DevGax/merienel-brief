using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Editions;
using MerienelBrief.Domain.Library;
using MerienelBrief.Domain.Reading;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MerienelBrief.Infrastructure.Persistence.Configurations;

/// <summary>
/// La concurrencia del temporizador se resuelve con <c>SELECT … FOR UPDATE</c> sobre la fila de
/// <c>daily_usage</c> (ADR-023), por eso estas tablas no usan <c>xmin</c>.
/// </summary>
internal sealed class DailyUsageConfiguration : IEntityTypeConfiguration<DailyUsage>
{
    public void Configure(EntityTypeBuilder<DailyUsage> builder)
    {
        builder.ToTable("daily_usage", t => t.HasCheckConstraint(
            "ck_daily_usage_consumed", $"consumed_seconds BETWEEN 0 AND {ReadingPolicy.DailyLimitSeconds}"));
        builder.HasKey(u => new { u.UserId, u.UsageDate });
        builder.Ignore(u => u.RemainingSeconds);
        builder.Ignore(u => u.IsExhausted);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(u => u.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ReadingSessionConfiguration : IEntityTypeConfiguration<ReadingSession>
{
    public void Configure(EntityTypeBuilder<ReadingSession> builder)
    {
        builder.ToTable("reading_sessions", t => t.HasCheckConstraint("ck_reading_sessions_kind", EnumCheck.Sql<ReadingSessionKind>("kind")));
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.ClientInstanceId).HasMaxLength(ReadingSession.ClientInstanceIdMaxLength).IsRequired();
        builder.HasIndex(s => new { s.UserId, s.StartedAt }).IsDescending(false, true);
        builder.HasIndex(s => new { s.UserId, s.UsageDate });
        builder.HasOne<AppUser>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Article>().WithMany().HasForeignKey(s => s.ArticleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DailyEdition>().WithMany().HasForeignKey(s => s.EditionId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ReadingHistoryConfiguration : IEntityTypeConfiguration<ReadingHistoryEntry>
{
    public void Configure(EntityTypeBuilder<ReadingHistoryEntry> builder)
    {
        builder.ToTable("reading_history", t => t.HasCheckConstraint("ck_reading_history_total", "total_seconds >= 0"));
        builder.HasKey(h => new { h.UserId, h.ArticleId });
        builder.HasIndex(h => new { h.UserId, h.LastReadAt }).IsDescending(false, true);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(h => h.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Article>().WithMany().HasForeignKey(h => h.ArticleId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SavedArticleConfiguration : IEntityTypeConfiguration<SavedArticle>
{
    public void Configure(EntityTypeBuilder<SavedArticle> builder)
    {
        builder.ToTable("saved_articles");
        builder.HasKey(s => new { s.UserId, s.ArticleId });
        builder.HasIndex(s => new { s.UserId, s.SavedAt }).IsDescending(false, true);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Article>().WithMany().HasForeignKey(s => s.ArticleId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class QuestionAnswerConfiguration : IEntityTypeConfiguration<QuestionAnswer>
{
    public void Configure(EntityTypeBuilder<QuestionAnswer> builder)
    {
        builder.ToTable("user_question_answers");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasIndex(a => new { a.UserId, a.QuestionId }).IsUnique();
        builder.HasOne<AppUser>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ArticleQuestion>().WithMany().HasForeignKey(a => a.QuestionId).OnDelete(DeleteBehavior.Restrict);
    }
}
