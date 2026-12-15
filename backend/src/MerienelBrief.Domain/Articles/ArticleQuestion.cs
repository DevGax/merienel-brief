using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Articles;

/// <summary>Pregunta de aprendizaje de opción múltiple, opcional y sin puntuación.</summary>
public sealed class ArticleQuestion
{
    public const int PromptMaxLength = 300;
    public const int OptionMaxLength = 200;
    public const int ExplanationMaxLength = 600;
    public const int MinOptions = 2;
    public const int MaxOptions = 5;

    /// <summary>Materialización desde la base de datos.</summary>
    private ArticleQuestion()
    {
        Prompt = Explanation = string.Empty;
        Options = [];
    }

    private ArticleQuestion(Guid id, int position, string prompt, List<string> options, int correctOption, string explanation)
    {
        Id = id;
        Position = position;
        Prompt = prompt;
        Options = options;
        CorrectOption = correctOption;
        Explanation = explanation;
    }

    public Guid Id { get; private set; }

    public Guid ArticleId { get; private set; }

    public int Position { get; private set; }

    public string Prompt { get; private set; }

    public IReadOnlyList<string> Options { get; private set; }

    public int CorrectOption { get; private set; }

    public string Explanation { get; private set; }

    internal static ArticleQuestion Create(Guid id, int position, string prompt, IReadOnlyList<string> options, int correctOption, string explanation)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Count is < MinOptions or > MaxOptions)
        {
            throw new DomainException("invalid_question", $"Una pregunta necesita entre {MinOptions} y {MaxOptions} opciones.");
        }

        var cleaned = options.Select(o => Text.Require(o, OptionMaxLength, "question_option")).ToList();
        if (cleaned.Distinct(StringComparer.OrdinalIgnoreCase).Count() != cleaned.Count)
        {
            throw new DomainException("invalid_question", "Las opciones de una pregunta no pueden repetirse.");
        }

        if (correctOption < 0 || correctOption >= cleaned.Count)
        {
            throw new DomainException("invalid_question", "La respuesta correcta debe ser una de las opciones.");
        }

        return new ArticleQuestion(
            id,
            position,
            Text.Require(prompt, PromptMaxLength, "question_prompt"),
            cleaned,
            correctOption,
            Text.Require(explanation, ExplanationMaxLength, "question_explanation"));
    }
}
