using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Sources;

/// <summary>
/// Fuente de contenido. La licencia es un dato del sistema: una fuente sin licencia verificada no se
/// habilita (CONTENT_PIPELINE §1). La ingesta respeta su intervalo, retrocede ante fallos y la
/// deshabilita sola tras <see cref="MaxConsecutiveFailures"/> fallos seguidos.
/// </summary>
public sealed class ContentSource : AuditableEntity
{
    public const int NameMaxLength = 120;
    public const int UrlMaxLength = 2048;
    public const int NoteMaxLength = 1000;
    public const int ErrorMaxLength = 500;
    public const int MaxConsecutiveFailures = 5;
    public const int MinFetchIntervalMinutes = 15;
    public const int MaxFetchIntervalMinutes = 1440;
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromHours(24);

    private ContentSource(Guid id)
        : base(id)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public SourceConnector Connector { get; private set; }

    /// <summary>
    /// URL del feed o de la API. En <see cref="SourceConnector.WikimediaOnThisDay"/> lleva <c>{MM}</c> y <c>{DD}</c>;
    /// en <see cref="SourceConnector.WikidataOnThisDay"/> es el endpoint SPARQL y la consulta la construye el conector.
    /// </summary>
    public string EndpointUrl { get; private set; } = string.Empty;

    public string HomepageUrl { get; private set; } = string.Empty;

    public string Language { get; private set; } = "es";

    public LicenseType LicenseType { get; private set; }

    public string LicenseUrl { get; private set; } = string.Empty;

    public DateTimeOffset? LicenseVerifiedAt { get; private set; }

    /// <summary>Quién verificó la licencia; nulo en las fuentes iniciales, verificadas al diseñar el producto.</summary>
    public Guid? LicenseVerifiedBy { get; private set; }

    public string LicenseNote { get; private set; } = string.Empty;

    public UsageMode UsageMode { get; private set; }

    /// <summary>1 = máxima fiabilidad (institucional), 3 = la más baja.</summary>
    public int ReliabilityTier { get; private set; }

    public Guid? DefaultCategoryId { get; private set; }

    public int FetchIntervalMinutes { get; private set; }

    public bool IsEnabled { get; private set; }

    public string DisabledReason { get; private set; } = string.Empty;

    public DateTimeOffset? LastFetchedAt { get; private set; }

    public DateTimeOffset? LastSucceededAt { get; private set; }

    public DateTimeOffset? NextFetchAt { get; private set; }

    public string? ETag { get; private set; }

    public string? LastModified { get; private set; }

    public int ConsecutiveFailures { get; private set; }

    public string LastError { get; private set; } = string.Empty;

    public bool AllowsExcerpt => UsageMode != UsageMode.MetadataOnly;

    public bool LicenseIsVerified => LicenseType != LicenseType.Unverified && LicenseVerifiedAt is not null;

    public static ContentSource Create(
        Guid id,
        string name,
        SourceConnector connector,
        string endpointUrl,
        string homepageUrl,
        string language,
        UsageMode usageMode,
        int reliabilityTier,
        Guid? defaultCategoryId,
        int fetchIntervalMinutes)
    {
        if (reliabilityTier is < 1 or > 3)
        {
            throw new DomainException("invalid-reliability-tier", "La fiabilidad va de 1 a 3.");
        }

        if (fetchIntervalMinutes is < MinFetchIntervalMinutes or > MaxFetchIntervalMinutes)
        {
            throw new DomainException("invalid-fetch-interval", $"El intervalo va de {MinFetchIntervalMinutes} a {MaxFetchIntervalMinutes} minutos.");
        }

        var endpoint = HttpsUrl(endpointUrl, "endpoint_url");
        if (connector == SourceConnector.WikimediaOnThisDay && !(endpoint.Contains("{MM}", StringComparison.Ordinal) && endpoint.Contains("{DD}", StringComparison.Ordinal)))
        {
            throw new DomainException("invalid_endpoint_url", "La URL de efemérides debe llevar {MM} y {DD}.");
        }

        if (connector == SourceConnector.WikidataOnThisDay && (endpoint.Contains('?', StringComparison.Ordinal) || endpoint.Contains('{', StringComparison.Ordinal)))
        {
            throw new DomainException("invalid_endpoint_url", "El endpoint SPARQL de Wikidata va sin consulta: la construye el conector.");
        }

        return new ContentSource(id)
        {
            Name = Text.Require(name, NameMaxLength, "name"),
            Connector = connector,
            EndpointUrl = endpoint,
            HomepageUrl = HttpsUrl(homepageUrl, "homepage_url"),
            Language = Text.Require(language, 8, "language").ToLowerInvariant(),
            LicenseType = LicenseType.Unverified,
            UsageMode = usageMode,
            ReliabilityTier = reliabilityTier,
            DefaultCategoryId = defaultCategoryId,
            FetchIntervalMinutes = fetchIntervalMinutes,
        };
    }

    /// <summary>Registra la licencia tras leer el aviso legal oficial. Verificarla no habilita la fuente.</summary>
    public void RecordLicense(LicenseType licenseType, string licenseUrl, string note, Guid? verifiedBy, DateTimeOffset now)
    {
        if (licenseType == LicenseType.Unverified)
        {
            throw new DomainException("license-required", "Indica la licencia verificada.");
        }

        LicenseType = licenseType;
        LicenseUrl = HttpsUrl(licenseUrl, "license_url");
        LicenseNote = Text.Require(note, NoteMaxLength, "license_note");
        LicenseVerifiedBy = verifiedBy;
        LicenseVerifiedAt = now;
    }

    public void Enable(DateTimeOffset now)
    {
        if (!LicenseIsVerified)
        {
            throw new DomainException("license-not-verified", "Una fuente sin licencia verificada no se puede habilitar.");
        }

        IsEnabled = true;
        DisabledReason = string.Empty;
        ConsecutiveFailures = 0;
        LastError = string.Empty;
        NextFetchAt = now;
    }

    public void Disable(string reason)
    {
        IsEnabled = false;
        DisabledReason = Text.Require(reason, NoteMaxLength, "reason");
    }

    public bool IsDue(DateTimeOffset now) => IsEnabled && (NextFetchAt is null || NextFetchAt <= now);

    /// <summary>Respuesta válida (también 304): reinicia los fallos y programa la siguiente lectura.</summary>
    public void RecordSuccess(DateTimeOffset now, string? etag, string? lastModified)
    {
        LastFetchedAt = now;
        LastSucceededAt = now;
        ConsecutiveFailures = 0;
        LastError = string.Empty;
        ETag = etag ?? ETag;
        LastModified = lastModified ?? LastModified;
        NextFetchAt = now.AddMinutes(FetchIntervalMinutes);
    }

    /// <summary>
    /// Fallo de lectura: retroceso exponencial (intervalo × 2^fallos, máx. 24 h). Devuelve <c>true</c>
    /// si este fallo deshabilita la fuente.
    /// </summary>
    public bool RecordFailure(DateTimeOffset now, string error)
    {
        LastFetchedAt = now;
        ConsecutiveFailures++;
        var message = string.IsNullOrWhiteSpace(error) ? "Error desconocido" : error.Trim();
        LastError = message.Length > ErrorMaxLength ? message[..ErrorMaxLength] : message;

        var backoff = TimeSpan.FromMinutes(FetchIntervalMinutes * Math.Pow(2, Math.Min(ConsecutiveFailures, 10)));
        NextFetchAt = now + (backoff > MaxBackoff ? MaxBackoff : backoff);

        if (ConsecutiveFailures < MaxConsecutiveFailures || !IsEnabled)
        {
            return false;
        }

        IsEnabled = false;
        DisabledReason = $"Deshabilitada automáticamente tras {ConsecutiveFailures} fallos seguidos: {LastError}";
        if (DisabledReason.Length > NoteMaxLength)
        {
            DisabledReason = DisabledReason[..NoteMaxLength];
        }

        return true;
    }

    /// <summary>URL efectiva para una fecha (efemérides) o la del feed tal cual.</summary>
    public string EndpointFor(DateOnly date) =>
        EndpointUrl
            .Replace("{MM}", date.Month.ToString("D2", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{DD}", date.Day.ToString("D2", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);

    private static string HttpsUrl(string? value, string code)
    {
        var url = Text.Require(value, UrlMaxLength, code);
        if (!Uri.TryCreate(url.Replace("{MM}", "01", StringComparison.Ordinal).Replace("{DD}", "01", StringComparison.Ordinal), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new DomainException("invalid_" + code, "La URL debe ser https y no puede llevar credenciales.");
        }

        return url;
    }
}
