using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MerienelBrief.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EditorialAdministration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_content_generation_runs_kind",
                schema: "app",
                table: "content_generation_runs");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "blocked_at",
                schema: "identity",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "blocked_reason",
                schema: "identity",
                table: "users",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "selection_rationale",
                schema: "app",
                table: "daily_editions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "editorial_settings",
                schema: "app",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    value = table.Column<string>(type: "jsonb", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_editorial_settings", x => x.key);
                    table.CheckConstraint("ck_editorial_settings_version", "version > 0");
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_content_generation_runs_kind",
                schema: "app",
                table: "content_generation_runs",
                sql: "kind IN ('Ingest', 'Cluster', 'Cleanup', 'Triage', 'Generate', 'Evaluate', 'PrepareEdition', 'PublishEdition')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "editorial_settings",
                schema: "app");

            migrationBuilder.DropCheckConstraint(
                name: "ck_content_generation_runs_kind",
                schema: "app",
                table: "content_generation_runs");

            migrationBuilder.DropColumn(
                name: "blocked_at",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "blocked_reason",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "selection_rationale",
                schema: "app",
                table: "daily_editions");

            migrationBuilder.AddCheckConstraint(
                name: "ck_content_generation_runs_kind",
                schema: "app",
                table: "content_generation_runs",
                sql: "kind IN ('Ingest', 'Cluster', 'Cleanup', 'Triage', 'Generate', 'Evaluate')");
        }
    }
}
