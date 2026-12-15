using FluentValidation;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Reading;

namespace MerienelBrief.Api.Contracts;

public sealed record OpenSessionRequest(Guid ArticleId, string? ClientInstanceId);

/// <param name="Sequence">Monotónica por sesión; una repetida no cobra.</param>
/// <param name="TakeOver">«Leer aquí»: tomar el relevo de otra pestaña o dispositivo.</param>
/// <param name="ReachedEnd">El lector ha llegado al final del artículo.</param>
public sealed record HeartbeatRequest(long Sequence, bool TakeOver, bool ReachedEnd);

public sealed record AnswerRequest(int SelectedOption);

internal sealed class OpenSessionRequestValidator : AbstractValidator<OpenSessionRequest>
{
    public OpenSessionRequestValidator()
    {
        RuleFor(r => r.ArticleId).NotEmpty().WithMessage("Falta el artículo.");
        RuleFor(r => r.ClientInstanceId).MaximumLength(ReadingSession.ClientInstanceIdMaxLength)
            .WithMessage("El identificador de pestaña es demasiado largo.");
    }
}

internal sealed class HeartbeatRequestValidator : AbstractValidator<HeartbeatRequest>
{
    public HeartbeatRequestValidator() =>
        RuleFor(r => r.Sequence).GreaterThan(0).WithMessage("La secuencia empieza en 1.");
}

internal sealed class AnswerRequestValidator : AbstractValidator<AnswerRequest>
{
    public AnswerRequestValidator() =>
        RuleFor(r => r.SelectedOption).InclusiveBetween(0, ArticleQuestion.MaxOptions - 1).WithMessage("La opción elegida no existe.");
}
