using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MerienelBrief.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AiGenerationPipeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_content_generation_runs_kind",
                schema: "app",
                table: "content_generation_runs");

            migrationBuilder.AddColumn<double>(
                name: "relevance",
                schema: "app",
                table: "topic_backlog",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sensitive",
                schema: "app",
                table: "topic_backlog",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "triage_prompt_version",
                schema: "app",
                table: "topic_backlog",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "triage_reason",
                schema: "app",
                table: "topic_backlog",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<double>(
                name: "relevance",
                schema: "app",
                table: "story_clusters",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sensitive",
                schema: "app",
                table: "story_clusters",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "triage_prompt_version",
                schema: "app",
                table: "story_clusters",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "triage_reason",
                schema: "app",
                table: "story_clusters",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "triage_status",
                schema: "app",
                table: "story_clusters",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Pending");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "triaged_at",
                schema: "app",
                table: "story_clusters",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cluster_id",
                schema: "app",
                table: "articles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_sensitive",
                schema: "app",
                table: "articles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "prompt_version",
                schema: "app",
                table: "articles",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "quality_score",
                schema: "app",
                table: "articles",
                type: "numeric(5,4)",
                precision: 5,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "topic_id",
                schema: "app",
                table: "articles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "source_item_id",
                schema: "app",
                table: "article_sources",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ai_usage_records",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: true),
                    article_id = table.Column<Guid>(type: "uuid", nullable: true),
                    provider = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    operation = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    input_tokens = table.Column<long>(type: "bigint", nullable: false),
                    output_tokens = table.Column<long>(type: "bigint", nullable: false),
                    cache_read_tokens = table.Column<long>(type: "bigint", nullable: false),
                    cache_write_tokens = table.Column<long>(type: "bigint", nullable: false),
                    estimated_cost_usd = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: false),
                    latency_ms = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    stop_reason = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    prompt_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ai_usage_records", x => x.id);
                    table.CheckConstraint("ck_ai_usage_records_cost", "estimated_cost_usd >= 0");
                    table.CheckConstraint("ck_ai_usage_records_operation", "operation IN ('Triage', 'ExtractFacts', 'Draft', 'VerifyClaims', 'Evaluate')");
                    table.CheckConstraint("ck_ai_usage_records_status", "status IN ('Succeeded', 'Refused', 'InvalidOutput', 'Truncated', 'RateLimited', 'Transient', 'BudgetExceeded', 'Fatal')");
                    table.ForeignKey(
                        name: "fk_ai_usage_records_articles_article_id",
                        column: x => x.article_id,
                        principalSchema: "app",
                        principalTable: "articles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_ai_usage_records_job_runs_run_id",
                        column: x => x.run_id,
                        principalSchema: "app",
                        principalTable: "content_generation_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "article_claims",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    article_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    claim_text = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    importance = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    support_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_article_claims", x => x.id);
                    table.CheckConstraint("ck_article_claims_importance", "importance IN ('Key', 'Supporting')");
                    table.CheckConstraint("ck_article_claims_support", "support_status IN ('Pending', 'Supported', 'Partial', 'Unsupported', 'Contradicted')");
                    table.ForeignKey(
                        name: "fk_article_claims_articles_article_id",
                        column: x => x.article_id,
                        principalSchema: "app",
                        principalTable: "articles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "quality_evaluations",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    article_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: true),
                    evaluator = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    scores = table.Column<string>(type: "jsonb", nullable: false),
                    overall_score = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    decision = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reasons = table.Column<string[]>(type: "text[]", nullable: false),
                    prompt_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quality_evaluations", x => x.id);
                    table.CheckConstraint("ck_quality_evaluations_decision", "decision IN ('AutoPublishable', 'NeedsReview', 'Reject')");
                    table.CheckConstraint("ck_quality_evaluations_evaluator", "evaluator IN ('Rules', 'Ai', 'Human')");
                    table.CheckConstraint("ck_quality_evaluations_score", "overall_score BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "fk_quality_evaluations_articles_article_id",
                        column: x => x.article_id,
                        principalSchema: "app",
                        principalTable: "articles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_quality_evaluations_content_generation_runs_run_id",
                        column: x => x.run_id,
                        principalSchema: "app",
                        principalTable: "content_generation_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "claim_evidence",
                schema: "app",
                columns: table => new
                {
                    claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_snippet = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    locator = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_claim_evidence", x => new { x.claim_id, x.source_item_id });
                    table.ForeignKey(
                        name: "fk_claim_evidence_article_claims_claim_id",
                        column: x => x.claim_id,
                        principalSchema: "app",
                        principalTable: "article_claims",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_claim_evidence_source_items_source_item_id",
                        column: x => x.source_item_id,
                        principalSchema: "app",
                        principalTable: "source_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_topic_backlog_relevance",
                schema: "app",
                table: "topic_backlog",
                sql: "relevance IS NULL OR relevance BETWEEN 0 AND 1");

            migrationBuilder.CreateIndex(
                name: "ix_story_clusters_triage_status_relevance",
                schema: "app",
                table: "story_clusters",
                columns: new[] { "triage_status", "relevance" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_story_clusters_relevance",
                schema: "app",
                table: "story_clusters",
                sql: "relevance IS NULL OR relevance BETWEEN 0 AND 1");

            migrationBuilder.AddCheckConstraint(
                name: "ck_story_clusters_triage_status",
                schema: "app",
                table: "story_clusters",
                sql: "triage_status IN ('Pending', 'Selected', 'Discarded', 'Used')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_content_generation_runs_kind",
                schema: "app",
                table: "content_generation_runs",
                sql: "kind IN ('Ingest', 'Cluster', 'Cleanup', 'Triage', 'Generate', 'Evaluate')");

            migrationBuilder.CreateIndex(
                name: "ix_articles_cluster_id",
                schema: "app",
                table: "articles",
                column: "cluster_id",
                unique: true,
                filter: "cluster_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_articles_topic_id",
                schema: "app",
                table: "articles",
                column: "topic_id",
                unique: true,
                filter: "topic_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_article_sources_source_item_id",
                schema: "app",
                table: "article_sources",
                column: "source_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_ai_usage_records_article_id",
                schema: "app",
                table: "ai_usage_records",
                column: "article_id");

            migrationBuilder.CreateIndex(
                name: "ix_ai_usage_records_created_at",
                schema: "app",
                table: "ai_usage_records",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_ai_usage_records_run_id",
                schema: "app",
                table: "ai_usage_records",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "ix_article_claims_article_id_position",
                schema: "app",
                table: "article_claims",
                columns: new[] { "article_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_claim_evidence_source_item_id",
                schema: "app",
                table: "claim_evidence",
                column: "source_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_quality_evaluations_article_id_created_at",
                schema: "app",
                table: "quality_evaluations",
                columns: new[] { "article_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_quality_evaluations_run_id",
                schema: "app",
                table: "quality_evaluations",
                column: "run_id");

            migrationBuilder.AddForeignKey(
                name: "fk_article_sources_source_items_source_item_id",
                schema: "app",
                table: "article_sources",
                column: "source_item_id",
                principalSchema: "app",
                principalTable: "source_items",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_articles_story_clusters_cluster_id",
                schema: "app",
                table: "articles",
                column: "cluster_id",
                principalSchema: "app",
                principalTable: "story_clusters",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_articles_topic_backlog_topic_id",
                schema: "app",
                table: "articles",
                column: "topic_id",
                principalSchema: "app",
                principalTable: "topic_backlog",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_article_sources_source_items_source_item_id",
                schema: "app",
                table: "article_sources");

            migrationBuilder.DropForeignKey(
                name: "fk_articles_story_clusters_cluster_id",
                schema: "app",
                table: "articles");

            migrationBuilder.DropForeignKey(
                name: "fk_articles_topic_backlog_topic_id",
                schema: "app",
                table: "articles");

            migrationBuilder.DropTable(
                name: "ai_usage_records",
                schema: "app");

            migrationBuilder.DropTable(
                name: "claim_evidence",
                schema: "app");

            migrationBuilder.DropTable(
                name: "quality_evaluations",
                schema: "app");

            migrationBuilder.DropTable(
                name: "article_claims",
                schema: "app");

            migrationBuilder.DropCheckConstraint(
                name: "ck_topic_backlog_relevance",
                schema: "app",
                table: "topic_backlog");

            migrationBuilder.DropIndex(
                name: "ix_story_clusters_triage_status_relevance",
                schema: "app",
                table: "story_clusters");

            migrationBuilder.DropCheckConstraint(
                name: "ck_story_clusters_relevance",
                schema: "app",
                table: "story_clusters");

            migrationBuilder.DropCheckConstraint(
                name: "ck_story_clusters_triage_status",
                schema: "app",
                table: "story_clusters");

            migrationBuilder.DropCheckConstraint(
                name: "ck_content_generation_runs_kind",
                schema: "app",
                table: "content_generation_runs");

            migrationBuilder.DropIndex(
                name: "ix_articles_cluster_id",
                schema: "app",
                table: "articles");

            migrationBuilder.DropIndex(
                name: "ix_articles_topic_id",
                schema: "app",
                table: "articles");

            migrationBuilder.DropIndex(
                name: "ix_article_sources_source_item_id",
                schema: "app",
                table: "article_sources");

            migrationBuilder.DropColumn(
                name: "relevance",
                schema: "app",
                table: "topic_backlog");

            migrationBuilder.DropColumn(
                name: "sensitive",
                schema: "app",
                table: "topic_backlog");

            migrationBuilder.DropColumn(
                name: "triage_prompt_version",
                schema: "app",
                table: "topic_backlog");

            migrationBuilder.DropColumn(
                name: "triage_reason",
                schema: "app",
                table: "topic_backlog");

            migrationBuilder.DropColumn(
                name: "relevance",
                schema: "app",
                table: "story_clusters");

            migrationBuilder.DropColumn(
                name: "sensitive",
                schema: "app",
                table: "story_clusters");

            migrationBuilder.DropColumn(
                name: "triage_prompt_version",
                schema: "app",
                table: "story_clusters");

            migrationBuilder.DropColumn(
                name: "triage_reason",
                schema: "app",
                table: "story_clusters");

            migrationBuilder.DropColumn(
                name: "triage_status",
                schema: "app",
                table: "story_clusters");

            migrationBuilder.DropColumn(
                name: "triaged_at",
                schema: "app",
                table: "story_clusters");

            migrationBuilder.DropColumn(
                name: "cluster_id",
                schema: "app",
                table: "articles");

            migrationBuilder.DropColumn(
                name: "is_sensitive",
                schema: "app",
                table: "articles");

            migrationBuilder.DropColumn(
                name: "prompt_version",
                schema: "app",
                table: "articles");

            migrationBuilder.DropColumn(
                name: "quality_score",
                schema: "app",
                table: "articles");

            migrationBuilder.DropColumn(
                name: "topic_id",
                schema: "app",
                table: "articles");

            migrationBuilder.DropColumn(
                name: "source_item_id",
                schema: "app",
                table: "article_sources");

            migrationBuilder.AddCheckConstraint(
                name: "ck_content_generation_runs_kind",
                schema: "app",
                table: "content_generation_runs",
                sql: "kind IN ('Ingest', 'Cluster', 'Cleanup')");
        }
    }
}
