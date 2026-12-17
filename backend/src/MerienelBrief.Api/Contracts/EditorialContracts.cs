using FluentValidation;
using MerienelBrief.Application.Admin;
using MerienelBrief.Application.Settings;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Editions;

namespace MerienelBrief.Api.Contracts;

/// <param name="Notes">Obligatoria para rechazar o archivar.</param>
public sealed record ReviewArticleRequest(ReviewDecision Decision, string? Notes);

public sealed record EditArticleRequest(string Headline, string Subheadline, string Summary, string BodyMarkdown, string? Context, IReadOnlyList<string> KeyFacts, string? Notes);

/// <param name="SourceItemId">Entrada de fuente del artículo donde el editor ha comprobado la afirmación.</param>
/// <param name="Quote">Pasaje literal del extracto (opcional; solo si la licencia permite citas).</param>
public sealed record VerifyClaimRequest(ClaimSupport Support, Guid? SourceItemId, string? Quote, string Notes);

public sealed record ComposeEditionRequest(IReadOnlyList<EditionPieceCommand> Pieces, string? EditorNote);

/// <param name="ConfirmReduced">Obligatorio en una edición reducida: publicar menos piezas es una decisión explícita.</param>
public sealed record PublishEditionRequest(bool ConfirmReduced);

/// <param name="Version">Versión leída con GET; si otro Admin guardó entre medias, 409.</param>
public sealed record UpdateSettingsRequest(EditorialSettingsValues Values, int Version);

public sealed record SetRoleRequest(string Role);

public sealed record BlockUserRequest(string Reason);

internal sealed class ReviewArticleRequestValidator : AbstractValidator<ReviewArticleRequest>
{
    public ReviewArticleRequestValidator()
    {
        RuleFor(r => r.Decision).IsInEnum().WithMessage("Decisión desconocida.");
        RuleFor(r => r.Notes).MaximumLength(EditorialReview.NotesMaxLength).WithMessage("La nota admite hasta 2000 caracteres.");
        RuleFor(r => r.Notes).NotEmpty().When(r => r.Decision is ReviewDecision.Reject or ReviewDecision.Archive)
            .WithMessage("Explica el motivo: rechazar o archivar exige una nota.");
    }
}

internal sealed class EditArticleRequestValidator : AbstractValidator<EditArticleRequest>
{
    public EditArticleRequestValidator()
    {
        RuleFor(r => r.Headline).NotEmpty().MaximumLength(Article.HeadlineMaxLength).WithMessage("Titular obligatorio, hasta 160 caracteres.");
        RuleFor(r => r.Subheadline).MaximumLength(Article.SubheadlineMaxLength).WithMessage("Subtítulo de hasta 300 caracteres.");
        RuleFor(r => r.Summary).NotEmpty().MaximumLength(Article.SummaryMaxLength).WithMessage("Resumen obligatorio, hasta 600 caracteres.");
        RuleFor(r => r.BodyMarkdown).NotEmpty().MaximumLength(Article.BodyMaxLength).WithMessage("Cuerpo obligatorio, hasta 20 000 caracteres.");
        RuleFor(r => r.Context).MaximumLength(Article.ContextMaxLength).WithMessage("Contexto de hasta 2000 caracteres.");
        RuleFor(r => r.KeyFacts).NotNull().Must(f => f is { Count: > 0 and <= Article.MaxKeyFacts }).WithMessage("De 1 a 5 datos clave.");
        RuleForEach(r => r.KeyFacts).NotEmpty().MaximumLength(Article.KeyFactMaxLength).WithMessage("Cada dato clave, hasta 280 caracteres.");
        RuleFor(r => r.Notes).MaximumLength(EditorialReview.NotesMaxLength).WithMessage("La nota admite hasta 2000 caracteres.");
    }
}

internal sealed class VerifyClaimRequestValidator : AbstractValidator<VerifyClaimRequest>
{
    public VerifyClaimRequestValidator()
    {
        RuleFor(r => r.Support).IsInEnum().NotEqual(ClaimSupport.Pending).WithMessage("Indica el resultado de la verificación.");
        RuleFor(r => r.SourceItemId).NotEmpty().When(r => r.Support is ClaimSupport.Supported or ClaimSupport.Partial)
            .WithMessage("Indica en qué fuente lo has comprobado.");
        RuleFor(r => r.Quote).MaximumLength(ClaimEvidence.QuoteMaxLength).WithMessage("La cita admite hasta 300 caracteres.");
        RuleFor(r => r.Notes).NotEmpty().MaximumLength(1_000).WithMessage("Explica cómo lo has comprobado (hasta 1000 caracteres).");
    }
}

internal sealed class ComposeEditionRequestValidator : AbstractValidator<ComposeEditionRequest>
{
    public ComposeEditionRequestValidator()
    {
        RuleFor(r => r.Pieces).NotEmpty().Must(p => p.Count <= CompositionRules.AbsoluteMaxPieces).WithMessage("De 1 a 10 piezas.");
        RuleFor(r => r.Pieces).Must(p => p.Select(x => x.ArticleId).Distinct().Count() == p.Count).When(r => r.Pieces is not null)
            .WithMessage("Una pieza aparece dos veces.");
        RuleForEach(r => r.Pieces).ChildRules(p =>
        {
            p.RuleFor(x => x.ArticleId).NotEmpty().WithMessage("Falta el artículo.");
            p.RuleFor(x => x.Slot).IsInEnum().WithMessage("Hueco desconocido.");
        });
        RuleFor(r => r.EditorNote).MaximumLength(DailyEdition.EditorNoteMaxLength).WithMessage("La nota admite hasta 600 caracteres.");
    }
}

internal sealed class UpdateSettingsRequestValidator : AbstractValidator<UpdateSettingsRequest>
{
    public UpdateSettingsRequestValidator()
    {
        RuleFor(r => r.Values).NotNull().WithMessage("Faltan los ajustes.");
        RuleFor(r => r.Values.Composition).NotNull().When(r => r.Values is not null).WithMessage("Falta la composición.");
        RuleFor(r => r.Values.Quality).NotNull().When(r => r.Values is not null).WithMessage("Faltan los umbrales de calidad.");
        RuleFor(r => r.Values.Budget).NotNull().When(r => r.Values is not null).WithMessage("Falta el presupuesto.");
        RuleFor(r => r.Values.Generation).NotNull().When(r => r.Values is not null).WithMessage("Falta la generación.");
        RuleFor(r => r.Values.Archive).NotNull().When(r => r.Values is not null).WithMessage("Falta la política del archivo.");
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0).WithMessage("Versión no válida.");
    }
}

internal sealed class SetRoleRequestValidator : AbstractValidator<SetRoleRequest>
{
    public SetRoleRequestValidator() =>
        RuleFor(r => r.Role).NotEmpty().Must(r => r is "Reader" or "Editor" or "Admin").WithMessage("Rol: Reader, Editor o Admin.");
}

internal sealed class BlockUserRequestValidator : AbstractValidator<BlockUserRequest>
{
    public BlockUserRequestValidator() =>
        RuleFor(r => r.Reason).NotEmpty().MaximumLength(500).WithMessage("Indica el motivo (hasta 500 caracteres).");
}
