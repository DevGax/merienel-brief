using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Editions;

namespace MerienelBrief.Application.Editions;

public sealed record CategoryRefDto(Guid Id, string Slug, string Name, string AccentToken);

/// <summary>Tarjeta de portada: nunca incluye el cuerpo.</summary>
public sealed record ArticleCardDto(
    Guid Id,
    string Slug,
    ArticleKind Kind,
    EditionSlot Slot,
    int Position,
    string Headline,
    string Subheadline,
    string Summary,
    int ReadingTimeSeconds,
    CategoryRefDto Category,
    bool Read,
    bool Saved);

public sealed record EditionDto(
    Guid Id, DateOnly EditionDate, int Number, EditionKind Kind, string Title, string EditorNote, DateTimeOffset PublishedAt, IReadOnlyList<ArticleCardDto> Articles);

public sealed record SectionDto(int Position, string Heading, string BodyMarkdown);

public sealed record SourceDto(int Position, SourceRole Role, string Publisher, string Title, string Url, DateTimeOffset AccessedAt);

/// <summary>Pregunta sin la respuesta correcta; solo se revela tras responder.</summary>
public sealed record QuestionDto(Guid Id, int Position, string Prompt, IReadOnlyList<string> Options, AnswerResultDto? Answer);

public sealed record AnswerResultDto(int SelectedOption, bool IsCorrect, int CorrectOption, string Explanation);

/// <param name="Metered">Si leerlo consume de los diez minutos del día (siempre en la edición vigente; en el archivo, según la política).</param>
public sealed record ArticleDto(
    Guid Id,
    Guid EditionId,
    DateOnly EditionDate,
    bool Metered,
    string Slug,
    ArticleKind Kind,
    string Headline,
    string Subheadline,
    string Summary,
    string BodyMarkdown,
    string Context,
    IReadOnlyList<string> KeyFacts,
    int ReadingTimeSeconds,
    DateTimeOffset PublishedAt,
    CategoryRefDto Category,
    IReadOnlyList<SectionDto> Sections,
    IReadOnlyList<SourceDto> Sources,
    IReadOnlyList<QuestionDto> Questions,
    bool Saved,
    ArticleCardDto? Next);
