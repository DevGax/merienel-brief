using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MerienelBrief.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Búsqueda de texto completo en español (M8, ADR-030): configuración <c>app.es_unaccent</c> (raíces del
    /// español sin distinguir tildes) y columna generada <c>articles.search_vector</c> con índice GIN.
    /// La columna no está en el modelo de EF a propósito: se consulta solo con SQL (<c>SearchQueries</c>) y así
    /// no viaja con cada artículo cargado. Las migraciones siguientes no la tocan porque EF no la conoce.
    /// </summary>
    public partial class ArchiveAndSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // unaccent es una extensión «trusted» desde PostgreSQL 13: la puede crear el propietario de la base.
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS unaccent WITH SCHEMA app;");
            migrationBuilder.Sql("""
                CREATE TEXT SEARCH CONFIGURATION app.es_unaccent (COPY = pg_catalog.spanish);
                ALTER TEXT SEARCH CONFIGURATION app.es_unaccent
                    ALTER MAPPING FOR hword, hword_part, word WITH app.unaccent, spanish_stem;
                """);
            // to_tsvector(regconfig, text) es IMMUTABLE: se puede usar en una columna generada.
            migrationBuilder.Sql("""
                ALTER TABLE app.articles ADD COLUMN search_vector tsvector GENERATED ALWAYS AS (
                    setweight(to_tsvector('app.es_unaccent'::regconfig, coalesce(headline, '')), 'A') ||
                    setweight(to_tsvector('app.es_unaccent'::regconfig, coalesce(subheadline, '') || ' ' || coalesce(summary, '')), 'B') ||
                    setweight(to_tsvector('app.es_unaccent'::regconfig, coalesce(context, '') || ' ' || coalesce(body_markdown, '')), 'C')
                ) STORED;
                CREATE INDEX ix_articles_search_vector ON app.articles USING gin (search_vector);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX IF EXISTS app.ix_articles_search_vector;
                ALTER TABLE app.articles DROP COLUMN IF EXISTS search_vector;
                DROP TEXT SEARCH CONFIGURATION IF EXISTS app.es_unaccent;
                DROP EXTENSION IF EXISTS unaccent;
                """);
        }
    }
}
