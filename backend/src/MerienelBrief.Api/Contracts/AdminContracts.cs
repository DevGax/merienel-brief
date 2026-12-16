using FluentValidation;
using MerienelBrief.Domain.Sources;

namespace MerienelBrief.Api.Contracts;

public sealed record CreateSourceRequest(
    string Name,
    SourceConnector Connector,
    string EndpointUrl,
    string HomepageUrl,
    string Language,
    UsageMode UsageMode,
    int ReliabilityTier,
    Guid? DefaultCategoryId,
    int FetchIntervalMinutes);

/// <param name="Note">Qué permite la licencia, tal como se leyó en el aviso legal.</param>
public sealed record RecordLicenseRequest(LicenseType LicenseType, string LicenseUrl, string Note);

public sealed record DisableSourceRequest(string Reason);

internal sealed class CreateSourceRequestValidator : AbstractValidator<CreateSourceRequest>
{
    public CreateSourceRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(ContentSource.NameMaxLength).WithMessage("Indica un nombre de hasta 120 caracteres.");
        RuleFor(r => r.Connector).IsInEnum().WithMessage("Conector desconocido.");
        RuleFor(r => r.EndpointUrl).NotEmpty().MaximumLength(ContentSource.UrlMaxLength).WithMessage("Indica la URL del feed o de la API.");
        RuleFor(r => r.HomepageUrl).NotEmpty().MaximumLength(ContentSource.UrlMaxLength).WithMessage("Indica la web de la fuente.");
        RuleFor(r => r.Language).NotEmpty().MaximumLength(8).WithMessage("Indica el idioma (p. ej. «es»).");
        RuleFor(r => r.UsageMode).IsInEnum().WithMessage("Modo de uso desconocido.");
        RuleFor(r => r.ReliabilityTier).InclusiveBetween(1, 3).WithMessage("La fiabilidad va de 1 a 3.");
        RuleFor(r => r.FetchIntervalMinutes)
            .InclusiveBetween(ContentSource.MinFetchIntervalMinutes, ContentSource.MaxFetchIntervalMinutes)
            .WithMessage($"El intervalo va de {ContentSource.MinFetchIntervalMinutes} a {ContentSource.MaxFetchIntervalMinutes} minutos.");
    }
}

internal sealed class RecordLicenseRequestValidator : AbstractValidator<RecordLicenseRequest>
{
    public RecordLicenseRequestValidator()
    {
        RuleFor(r => r.LicenseType).IsInEnum().NotEqual(LicenseType.Unverified).WithMessage("Indica la licencia verificada.");
        RuleFor(r => r.LicenseUrl).NotEmpty().MaximumLength(ContentSource.UrlMaxLength).WithMessage("Indica la URL del aviso legal.");
        RuleFor(r => r.Note).NotEmpty().MaximumLength(ContentSource.NoteMaxLength).WithMessage("Resume qué permite la licencia.");
    }
}

internal sealed class DisableSourceRequestValidator : AbstractValidator<DisableSourceRequest>
{
    public DisableSourceRequestValidator() =>
        RuleFor(r => r.Reason).NotEmpty().MaximumLength(ContentSource.NoteMaxLength).WithMessage("Indica el motivo.");
}
