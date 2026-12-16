using MerienelBrief.Domain.Sources;

namespace MerienelBrief.Infrastructure.Persistence.Seed;

/// <summary>
/// Fuentes iniciales (docs/CONTENT_PIPELINE.md §2). Las licencias se leyeron en el aviso legal oficial
/// de cada sitio (2026-12-15; Wikidata, 2026-12-16); la nota recoge lo que permite. Identificadores fijos para que la
/// migración sea determinista; a partir de aquí se gestionan desde administración.
/// </summary>
internal static class SourceSeed
{
    internal static readonly DateTimeOffset VerifiedAt = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);

    internal sealed record Item(
        Guid Id,
        string Name,
        SourceConnector Connector,
        string EndpointUrl,
        string HomepageUrl,
        string Language,
        LicenseType License,
        string LicenseUrl,
        string LicenseNote,
        UsageMode Usage,
        int Tier,
        int CategoryOrder,
        int IntervalMinutes,
        bool Enabled,
        string DisabledReason,
        DateTimeOffset? Verified = null)
    {
        /// <summary>Día en que se leyó el aviso legal; también fecha de alta de la fila sembrada.</summary>
        public DateTimeOffset VerifiedOn => Verified ?? VerifiedAt;
    }

    internal static readonly Item[] Items =
    [
        new(
            new Guid("0193c3a0-0000-7000-8000-000000000301"),
            "Comisión Europea — Sala de prensa",
            SourceConnector.Feed,
            "https://ec.europa.eu/commission/presscorner/api/rss?language=es",
            "https://ec.europa.eu/commission/presscorner/home/es",
            "es",
            LicenseType.CcBy40,
            "https://commission.europa.eu/legal-notice_en",
            "Contenido propiedad de la UE bajo CC BY 4.0 salvo indicación en contrario: reutilización permitida citando la fuente e indicando los cambios. Excluidos contenidos de terceros y logotipos.",
            UsageMode.SummaryOnly,
            1,
            2,
            60,
            true,
            string.Empty),
        new(
            new Guid("0193c3a0-0000-7000-8000-000000000302"),
            "Eurostat — Noticias",
            SourceConnector.Feed,
            "https://ec.europa.eu/eurostat/en/search?p_p_id=estatsearchportlet_WAR_estatsearchportlet&p_p_lifecycle=2&p_p_state=maximized&p_p_mode=view&p_p_resource_id=atom&_estatsearchportlet_WAR_estatsearchportlet_collection=CAT_EURNEW",
            "https://ec.europa.eu/eurostat/web/main/news",
            "en",
            LicenseType.CcBy40,
            "https://ec.europa.eu/eurostat/web/main/help/copyright-notice",
            "Contenido editorial de la UE bajo CC BY 4.0 (citar la fuente e indicar cambios); los datos estadísticos se pueden reutilizar, también con fines comerciales, citando la fuente. Excluido material de terceros y logotipos.",
            UsageMode.SummaryOnly,
            1,
            2,
            60,
            true,
            string.Empty),
        new(
            new Guid("0193c3a0-0000-7000-8000-000000000303"),
            "Wikipedia en español — Efemérides (API de Wikimedia)",
            SourceConnector.WikimediaOnThisDay,
            "https://api.wikimedia.org/feed/v1/wikipedia/es/onthisday/selected/{MM}/{DD}",
            "https://es.wikipedia.org",
            "es",
            LicenseType.Unverified,
            string.Empty,
            string.Empty,
            UsageMode.MetadataOnly,
            2,
            3,
            1440,
            false,
            "Sustituida por Wikidata (CC0) como origen de efemérides (ADR-027). El texto de Wikipedia es CC BY-SA 4.0: no se habilita sin verificación editorial."),
        new(
            new Guid("0193c3a0-0000-7000-8000-000000000304"),
            "Wikidata — Efemérides (consulta SPARQL oficial)",
            SourceConnector.WikidataOnThisDay,
            "https://query-next.wikidata.org/sparql",
            "https://www.wikidata.org",
            "es",
            LicenseType.Cc0,
            "https://www.wikidata.org/wiki/Wikidata:Copyright",
            "Los datos estructurados de Wikidata (espacios principal, Property, Lexeme y EntitySchema) están bajo CC0: sin restricciones de reutilización. Solo se guardan etiquetas, descripciones, fechas y enlaces; el texto de Wikipedia (CC BY-SA) no se lee.",
            UsageMode.FullTextAllowed,
            1,
            3,
            1440,
            true,
            string.Empty,
            new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero)),
    ];

    internal static Guid? CategoryIdFor(int order) => order == 0 ? null : CategorySeed.IdFor(order);
}
