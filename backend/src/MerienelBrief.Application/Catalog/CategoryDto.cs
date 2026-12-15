namespace MerienelBrief.Application.Catalog;

public sealed record CategoryDto(Guid Id, string Slug, string Name, string Description, int SortOrder, string AccentToken);
