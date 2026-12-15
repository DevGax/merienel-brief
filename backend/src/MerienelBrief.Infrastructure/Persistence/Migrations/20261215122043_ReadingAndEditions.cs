using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MerienelBrief.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReadingAndEditions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "articles",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    slug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    headline = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    subheadline = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    summary = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    body_markdown = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    context = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    key_facts = table.Column<string[]>(type: "text[]", nullable: false),
                    reading_time_seconds = table.Column<int>(type: "integer", nullable: false),
                    language = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    is_sample = table.Column<bool>(type: "boolean", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_articles", x => x.id);
                    table.CheckConstraint("ck_articles_kind", "kind IN ('News', 'Explainer', 'Brief')");
                    table.CheckConstraint("ck_articles_reading_time", "reading_time_seconds > 0");
                    table.CheckConstraint("ck_articles_sample_not_published", "NOT (is_sample AND status = 'Published')");
                    table.CheckConstraint("ck_articles_status", "status IN ('Discovered', 'Processing', 'PendingReview', 'Approved', 'Published', 'Rejected', 'Archived')");
                    table.ForeignKey(
                        name: "fk_articles_categories_category_id",
                        column: x => x.category_id,
                        principalSchema: "app",
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "daily_editions",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    edition_date = table.Column<DateOnly>(type: "date", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    editor_note = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_daily_editions", x => x.id);
                    table.CheckConstraint("ck_daily_editions_kind", "kind IN ('Full', 'Reduced', 'Fallback')");
                    table.CheckConstraint("ck_daily_editions_number", "number > 0");
                    table.CheckConstraint("ck_daily_editions_status", "status IN ('Draft', 'Ready', 'Published', 'Archived')");
                });

            migrationBuilder.CreateTable(
                name: "daily_usage",
                schema: "app",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usage_date = table.Column<DateOnly>(type: "date", nullable: false),
                    consumed_seconds = table.Column<int>(type: "integer", nullable: false),
                    last_credited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    active_session_id = table.Column<Guid>(type: "uuid", nullable: true),
                    exhausted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_daily_usage", x => new { x.user_id, x.usage_date });
                    table.CheckConstraint("ck_daily_usage_consumed", "consumed_seconds BETWEEN 0 AND 600");
                    table.ForeignKey(
                        name: "fk_daily_usage_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "article_questions",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    article_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    prompt = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    options = table.Column<string[]>(type: "text[]", nullable: false),
                    correct_option = table.Column<int>(type: "integer", nullable: false),
                    explanation = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_article_questions", x => x.id);
                    table.CheckConstraint("ck_article_questions_correct_option", "correct_option >= 0 AND correct_option < cardinality(options)");
                    table.ForeignKey(
                        name: "fk_article_questions_articles_article_id",
                        column: x => x.article_id,
                        principalSchema: "app",
                        principalTable: "articles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "article_sections",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    article_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    heading = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    body_markdown = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_article_sections", x => x.id);
                    table.ForeignKey(
                        name: "fk_article_sections_articles_article_id",
                        column: x => x.article_id,
                        principalSchema: "app",
                        principalTable: "articles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "article_sources",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    article_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    publisher = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    cited_title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    cited_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    accessed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_article_sources", x => x.id);
                    table.CheckConstraint("ck_article_sources_role", "role IN ('Primary', 'Corroborating', 'Background')");
                    table.ForeignKey(
                        name: "fk_article_sources_articles_article_id",
                        column: x => x.article_id,
                        principalSchema: "app",
                        principalTable: "articles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "editorial_reviews",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    article_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reviewer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    from_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    to_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_editorial_reviews", x => x.id);
                    table.CheckConstraint("ck_editorial_reviews_action", "action IN ('Process', 'SubmitForReview', 'Approve', 'Edit', 'Reject', 'RequestRegeneration', 'Publish', 'Archive')");
                    table.CheckConstraint("ck_editorial_reviews_from_status", "from_status IN ('Discovered', 'Processing', 'PendingReview', 'Approved', 'Published', 'Rejected', 'Archived')");
                    table.CheckConstraint("ck_editorial_reviews_to_status", "to_status IN ('Discovered', 'Processing', 'PendingReview', 'Approved', 'Published', 'Rejected', 'Archived')");
                    table.ForeignKey(
                        name: "fk_editorial_reviews_articles_article_id",
                        column: x => x.article_id,
                        principalSchema: "app",
                        principalTable: "articles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_editorial_reviews_asp_net_users_reviewer_id",
                        column: x => x.reviewer_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "reading_history",
                schema: "app",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    article_id = table.Column<Guid>(type: "uuid", nullable: false),
                    first_read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    total_seconds = table.Column<int>(type: "integer", nullable: false),
                    completed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reading_history", x => new { x.user_id, x.article_id });
                    table.CheckConstraint("ck_reading_history_total", "total_seconds >= 0");
                    table.ForeignKey(
                        name: "fk_reading_history_articles_article_id",
                        column: x => x.article_id,
                        principalSchema: "app",
                        principalTable: "articles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_reading_history_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "saved_articles",
                schema: "app",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    article_id = table.Column<Guid>(type: "uuid", nullable: false),
                    saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_saved_articles", x => new { x.user_id, x.article_id });
                    table.ForeignKey(
                        name: "fk_saved_articles_articles_article_id",
                        column: x => x.article_id,
                        principalSchema: "app",
                        principalTable: "articles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_saved_articles_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "daily_edition_articles",
                schema: "app",
                columns: table => new
                {
                    edition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    article_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    slot = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_daily_edition_articles", x => new { x.edition_id, x.article_id });
                    table.CheckConstraint("ck_daily_edition_articles_slot", "slot IN ('Lead', 'News', 'Explainer', 'Brief')");
                    table.ForeignKey(
                        name: "fk_daily_edition_articles_articles_article_id",
                        column: x => x.article_id,
                        principalSchema: "app",
                        principalTable: "articles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_daily_edition_articles_daily_editions_edition_id",
                        column: x => x.edition_id,
                        principalSchema: "app",
                        principalTable: "daily_editions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "reading_sessions",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    article_id = table.Column<Guid>(type: "uuid", nullable: false),
                    edition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    client_instance_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    usage_date = table.Column<DateOnly>(type: "date", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_heartbeat_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_sequence = table.Column<long>(type: "bigint", nullable: false),
                    credited_seconds = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reading_sessions", x => x.id);
                    table.CheckConstraint("ck_reading_sessions_kind", "kind IN ('DailyEdition', 'Archive')");
                    table.ForeignKey(
                        name: "fk_reading_sessions_articles_article_id",
                        column: x => x.article_id,
                        principalSchema: "app",
                        principalTable: "articles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_reading_sessions_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reading_sessions_daily_editions_edition_id",
                        column: x => x.edition_id,
                        principalSchema: "app",
                        principalTable: "daily_editions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "user_question_answers",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    selected_option = table.Column<int>(type: "integer", nullable: false),
                    is_correct = table.Column<bool>(type: "boolean", nullable: false),
                    answered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_question_answers", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_question_answers_article_questions_question_id",
                        column: x => x.question_id,
                        principalSchema: "app",
                        principalTable: "article_questions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_user_question_answers_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_article_questions_article_id_position",
                schema: "app",
                table: "article_questions",
                columns: new[] { "article_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_article_sections_article_id_position",
                schema: "app",
                table: "article_sections",
                columns: new[] { "article_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_article_sources_article_id_position",
                schema: "app",
                table: "article_sources",
                columns: new[] { "article_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_articles_category_id",
                schema: "app",
                table: "articles",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_articles_slug",
                schema: "app",
                table: "articles",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_articles_status_category_id",
                schema: "app",
                table: "articles",
                columns: new[] { "status", "category_id" });

            migrationBuilder.CreateIndex(
                name: "ix_daily_edition_articles_article_id",
                schema: "app",
                table: "daily_edition_articles",
                column: "article_id");

            migrationBuilder.CreateIndex(
                name: "ix_daily_edition_articles_edition_id_position",
                schema: "app",
                table: "daily_edition_articles",
                columns: new[] { "edition_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_daily_editions_edition_date",
                schema: "app",
                table: "daily_editions",
                column: "edition_date",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_daily_editions_number",
                schema: "app",
                table: "daily_editions",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_daily_editions_single_published",
                schema: "app",
                table: "daily_editions",
                column: "status",
                unique: true,
                filter: "status = 'Published'");

            migrationBuilder.CreateIndex(
                name: "ix_editorial_reviews_article_id_created_at",
                schema: "app",
                table: "editorial_reviews",
                columns: new[] { "article_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_editorial_reviews_reviewer_id",
                schema: "app",
                table: "editorial_reviews",
                column: "reviewer_id");

            migrationBuilder.CreateIndex(
                name: "ix_reading_history_article_id",
                schema: "app",
                table: "reading_history",
                column: "article_id");

            migrationBuilder.CreateIndex(
                name: "ix_reading_history_user_id_last_read_at",
                schema: "app",
                table: "reading_history",
                columns: new[] { "user_id", "last_read_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_reading_sessions_article_id",
                schema: "app",
                table: "reading_sessions",
                column: "article_id");

            migrationBuilder.CreateIndex(
                name: "ix_reading_sessions_edition_id",
                schema: "app",
                table: "reading_sessions",
                column: "edition_id");

            migrationBuilder.CreateIndex(
                name: "ix_reading_sessions_user_id_started_at",
                schema: "app",
                table: "reading_sessions",
                columns: new[] { "user_id", "started_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_reading_sessions_user_id_usage_date",
                schema: "app",
                table: "reading_sessions",
                columns: new[] { "user_id", "usage_date" });

            migrationBuilder.CreateIndex(
                name: "ix_saved_articles_article_id",
                schema: "app",
                table: "saved_articles",
                column: "article_id");

            migrationBuilder.CreateIndex(
                name: "ix_saved_articles_user_id_saved_at",
                schema: "app",
                table: "saved_articles",
                columns: new[] { "user_id", "saved_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_user_question_answers_question_id",
                schema: "app",
                table: "user_question_answers",
                column: "question_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_question_answers_user_id_question_id",
                schema: "app",
                table: "user_question_answers",
                columns: new[] { "user_id", "question_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "article_sections",
                schema: "app");

            migrationBuilder.DropTable(
                name: "article_sources",
                schema: "app");

            migrationBuilder.DropTable(
                name: "daily_edition_articles",
                schema: "app");

            migrationBuilder.DropTable(
                name: "daily_usage",
                schema: "app");

            migrationBuilder.DropTable(
                name: "editorial_reviews",
                schema: "app");

            migrationBuilder.DropTable(
                name: "reading_history",
                schema: "app");

            migrationBuilder.DropTable(
                name: "reading_sessions",
                schema: "app");

            migrationBuilder.DropTable(
                name: "saved_articles",
                schema: "app");

            migrationBuilder.DropTable(
                name: "user_question_answers",
                schema: "app");

            migrationBuilder.DropTable(
                name: "daily_editions",
                schema: "app");

            migrationBuilder.DropTable(
                name: "article_questions",
                schema: "app");

            migrationBuilder.DropTable(
                name: "articles",
                schema: "app");
        }
    }
}
