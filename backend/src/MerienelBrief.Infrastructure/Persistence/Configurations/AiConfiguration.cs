using MerienelBrief.Domain.AI;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Domain.Quality;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MerienelBrief.Infrastructure.Persistence.Configurations;

internal sealed class QualityEvaluationConfiguration : IEntityTypeConfiguration<QualityEvaluation>
{
    public void Configure(EntityTypeBuilder<QualityEvaluation> builder)
    {
        builder.ToTable("quality_evaluations", t =>
        {
            t.HasCheckConstraint("ck_quality_evaluations_evaluator", EnumCheck.Sql<Evaluator>("evaluator"));
            t.HasCheckConstraint("ck_quality_evaluations_decision", EnumCheck.Sql<QualityDecision>("decision"));
            t.HasCheckConstraint("ck_quality_evaluations_score", "overall_score BETWEEN 0 AND 1");
        });
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Evaluator).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Decision).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Scores).HasColumnType("jsonb").IsRequired();
        builder.Property(e => e.OverallScore).HasPrecision(5, 4);
        builder.Property(e => e.Reasons).IsRequired();
        builder.Property(e => e.PromptVersion).HasMaxLength(100).IsRequired();
        builder.HasIndex(e => new { e.ArticleId, e.CreatedAt });
        builder.HasOne<Article>().WithMany().HasForeignKey(e => e.ArticleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<JobRun>().WithMany().HasForeignKey(e => e.RunId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class AiUsageRecordConfiguration : IEntityTypeConfiguration<AiUsageRecord>
{
    public void Configure(EntityTypeBuilder<AiUsageRecord> builder)
    {
        builder.ToTable("ai_usage_records", t =>
        {
            t.HasCheckConstraint("ck_ai_usage_records_operation", EnumCheck.Sql<AiOperation>("operation"));
            t.HasCheckConstraint("ck_ai_usage_records_status", EnumCheck.Sql<AiOutcome>("status"));
            t.HasCheckConstraint("ck_ai_usage_records_cost", "estimated_cost_usd >= 0");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Provider).HasMaxLength(AiUsageRecord.TextMaxLength).IsRequired();
        builder.Property(r => r.Model).HasMaxLength(AiUsageRecord.TextMaxLength).IsRequired();
        builder.Property(r => r.Operation).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Outcome).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.EstimatedCostUsd).HasPrecision(12, 6);
        builder.Property(r => r.ErrorCode).HasMaxLength(AiUsageRecord.TextMaxLength).IsRequired();
        builder.Property(r => r.StopReason).HasMaxLength(AiUsageRecord.TextMaxLength).IsRequired();
        builder.Property(r => r.PromptVersion).HasMaxLength(AiUsageRecord.TextMaxLength).IsRequired();
        builder.HasIndex(r => r.CreatedAt);
        builder.HasIndex(r => r.RunId);

        // El registro de gasto sobrevive a la ejecución y al artículo (presupuesto y auditoría de costes).
        builder.HasOne<JobRun>().WithMany().HasForeignKey(r => r.RunId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Article>().WithMany().HasForeignKey(r => r.ArticleId).OnDelete(DeleteBehavior.SetNull);
    }
}
