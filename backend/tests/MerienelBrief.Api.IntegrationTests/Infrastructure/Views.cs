namespace MerienelBrief.Api.IntegrationTests.Infrastructure;

/// <summary>Vistas de las respuestas JSON (los enums viajan como texto camelCase).</summary>
public sealed record ProfileView(
    Guid Id,
    string Email,
    string? DisplayName,
    string TimeZone,
    string? PendingTimeZone,
    DateTimeOffset? PendingTimeZoneEffectiveAt,
    DateTimeOffset? TimeZoneChangeAvailableAt,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt);

public sealed record PreferencesView(string Theme, int FontScalePercent, bool ReducedMotion, IReadOnlyList<Guid> PreferredCategoryIds);
