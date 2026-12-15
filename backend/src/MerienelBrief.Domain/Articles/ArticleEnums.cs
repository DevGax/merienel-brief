namespace MerienelBrief.Domain.Articles;

public enum ArticleKind
{
    /// <summary>Pieza de actualidad o con anclaje temporal.</summary>
    News,

    /// <summary>Pieza educativa.</summary>
    Explainer,

    /// <summary>«Dato del día», menos de un minuto.</summary>
    Brief,
}

public enum ArticleStatus
{
    Discovered,
    Processing,
    PendingReview,
    Approved,
    Published,
    Rejected,
    Archived,
}

public enum SourceRole
{
    Primary,
    Corroborating,
    Background,
}

/// <summary>Acción que motiva una transición de estado (queda registrada en <c>editorial_reviews</c>).</summary>
public enum ReviewAction
{
    Process,
    SubmitForReview,
    Approve,
    Edit,
    Reject,
    RequestRegeneration,
    Publish,
    Archive,
}
