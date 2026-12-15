using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Library;

/// <summary>
/// Respuesta de un lector a una pregunta de aprendizaje. Solo cuenta la primera: sin reintentos para
/// «mejorar nota», porque no hay nota (docs/PRODUCT.md §9: sin puntuación competitiva).
/// </summary>
public sealed class QuestionAnswer
{
    private QuestionAnswer(Guid id, Guid userId, Guid questionId, int selectedOption, bool isCorrect, DateTimeOffset answeredAt)
    {
        Id = id;
        UserId = userId;
        QuestionId = questionId;
        SelectedOption = selectedOption;
        IsCorrect = isCorrect;
        AnsweredAt = answeredAt;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public Guid QuestionId { get; private set; }

    public int SelectedOption { get; private set; }

    public bool IsCorrect { get; private set; }

    public DateTimeOffset AnsweredAt { get; private set; }

    public static QuestionAnswer Answer(Guid id, Guid userId, ArticleQuestion question, int selectedOption, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (selectedOption < 0 || selectedOption >= question.Options.Count)
        {
            throw new DomainException("invalid-option", "La opción elegida no existe.");
        }

        return new QuestionAnswer(id, userId, question.Id, selectedOption, selectedOption == question.CorrectOption, now);
    }
}
