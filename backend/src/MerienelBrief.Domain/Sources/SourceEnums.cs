namespace MerienelBrief.Domain.Sources;

/// <summary>Cómo se lee una fuente: siempre RSS/Atom o una API oficial, nunca scraping (CONTENT_PIPELINE §2.3).</summary>
public enum SourceConnector
{
    /// <summary>RSS 2.0 o Atom 1.0.</summary>
    Feed,

    /// <summary>API REST oficial de Wikimedia «tal día como hoy» (efemérides seleccionadas).</summary>
    WikimediaOnThisDay,

    /// <summary>
    /// Servicio de consultas SPARQL oficial de Wikidata (datos CC0): hechos y nacimientos con fecha
    /// exacta en calendario gregoriano para el día pedido (ADR-027).
    /// </summary>
    WikidataOnThisDay,
}

public static class SourceConnectorExtensions
{
    /// <summary>Conectores de efemérides: se leen por fecha y proponen temas al backlog.</summary>
    public static bool IsEphemeris(this SourceConnector connector) =>
        connector is SourceConnector.WikimediaOnThisDay or SourceConnector.WikidataOnThisDay;
}

/// <summary>Licencia de la fuente, verificada en su aviso legal oficial.</summary>
public enum LicenseType
{
    Unverified,
    CcBy40,
    CcBySa40,
    Cc0,
    PublicDomain,
    OpenGovernment,
    Contracted,
    MetadataOnly,
}

/// <summary>Qué permite guardar la licencia.</summary>
public enum UsageMode
{
    FullTextAllowed,
    SummaryOnly,
    MetadataOnly,
}

public enum SourceItemStatus
{
    New,
    Clustered,
    Used,
    Discarded,
}

public enum StoryClusterStatus
{
    Open,
    Closed,
}
