using MerienelBrief.Domain.Reading;

namespace MerienelBrief.Application.Reading;

public sealed record ReadingStatusDto(
    int RemainingSeconds, int ConsumedSeconds, ReadingState State, DateOnly UsageDate, DateTimeOffset ResetsAt, DateTimeOffset ServerTime);

public sealed record OpenedSessionDto(Guid SessionId, int HeartbeatIntervalSeconds, int InactivityThresholdSeconds, ReadingStatusDto Status);

public sealed record ClosingArticleDto(Guid Id, string Slug, string Headline, string CategoryName, string CategoryAccentToken, int ReadSeconds, bool Completed);

public sealed record LearnedFactDto(string Fact, string ArticleHeadline);

public sealed record ClosingAnswerDto(string Prompt, string SelectedOption, string CorrectOption, bool IsCorrect, string Explanation);

public sealed record ClosingSummaryDto(
    ReadingStatusDto Status, IReadOnlyList<ClosingArticleDto> Articles, IReadOnlyList<LearnedFactDto> Learned, IReadOnlyList<ClosingAnswerDto> Answers);
