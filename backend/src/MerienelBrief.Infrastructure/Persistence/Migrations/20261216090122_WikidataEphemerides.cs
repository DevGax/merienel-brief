using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MerienelBrief.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WikidataEphemerides : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_content_sources_connector",
                schema: "app",
                table: "content_sources");

            migrationBuilder.UpdateData(
                schema: "app",
                table: "content_sources",
                keyColumn: "id",
                keyValue: new Guid("0193c3a0-0000-7000-8000-000000000303"),
                column: "disabled_reason",
                value: "Sustituida por Wikidata (CC0) como origen de efemérides (ADR-027). El texto de Wikipedia es CC BY-SA 4.0: no se habilita sin verificación editorial.");

            migrationBuilder.InsertData(
                schema: "app",
                table: "content_sources",
                columns: new[] { "id", "connector", "consecutive_failures", "created_at", "default_category_id", "disabled_reason", "e_tag", "endpoint_url", "fetch_interval_minutes", "homepage_url", "is_enabled", "language", "last_error", "last_fetched_at", "last_modified", "last_succeeded_at", "license_note", "license_type", "license_url", "license_verified_at", "license_verified_by", "name", "next_fetch_at", "reliability_tier", "updated_at", "usage_mode" },
                values: new object[] { new Guid("0193c3a0-0000-7000-8000-000000000304"), "WikidataOnThisDay", 0, new DateTimeOffset(new DateTime(2026, 12, 16, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new Guid("0193c3a0-0000-7000-8000-000000000203"), "", null, "https://query-next.wikidata.org/sparql", 1440, "https://www.wikidata.org", true, "es", "", null, null, null, "Los datos estructurados de Wikidata (espacios principal, Property, Lexeme y EntitySchema) están bajo CC0: sin restricciones de reutilización. Solo se guardan etiquetas, descripciones, fechas y enlaces; el texto de Wikipedia (CC BY-SA) no se lee.", "Cc0", "https://www.wikidata.org/wiki/Wikidata:Copyright", new DateTimeOffset(new DateTime(2026, 12, 16, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Wikidata — Efemérides (consulta SPARQL oficial)", null, 1, new DateTimeOffset(new DateTime(2026, 12, 16, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "FullTextAllowed" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_content_sources_connector",
                schema: "app",
                table: "content_sources",
                sql: "connector IN ('Feed', 'WikimediaOnThisDay', 'WikidataOnThisDay')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_content_sources_connector",
                schema: "app",
                table: "content_sources");

            migrationBuilder.DeleteData(
                schema: "app",
                table: "content_sources",
                keyColumn: "id",
                keyValue: new Guid("0193c3a0-0000-7000-8000-000000000304"));

            migrationBuilder.UpdateData(
                schema: "app",
                table: "content_sources",
                keyColumn: "id",
                keyValue: new Guid("0193c3a0-0000-7000-8000-000000000303"),
                column: "disabled_reason",
                value: "Pendiente de verificación editorial de licencia (texto CC BY-SA 4.0; datos de Wikidata CC0).");

            migrationBuilder.AddCheckConstraint(
                name: "ck_content_sources_connector",
                schema: "app",
                table: "content_sources",
                sql: "connector IN ('Feed', 'WikimediaOnThisDay')");
        }
    }
}
