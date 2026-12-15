using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Accounts;

public enum ThemePreference
{
    System = 0,
    Light = 1,
    Dark = 2,
}

/// <summary>
/// Preferencias de lectura de un usuario. Solo filtran o adaptan la vista: nunca cambian
/// la edición publicada, que es la misma para todos (CLAUDE.md).
/// </summary>
public sealed class UserPreferences
{
    public const int MinFontScalePercent = 90;
    public const int MaxFontScalePercent = 150;

    private readonly List<UserPreferredCategory> _preferredCategories = [];

    private UserPreferences(Guid userId) => UserId = userId;

    public Guid UserId { get; private set; }

    public ThemePreference Theme { get; private set; }

    public int FontScalePercent { get; private set; } = 100;

    public bool ReducedMotion { get; private set; }

    public IReadOnlyCollection<UserPreferredCategory> PreferredCategories => _preferredCategories;

    public static UserPreferences CreateDefault(Guid userId) => new(userId);

    public void Update(ThemePreference theme, int fontScalePercent, bool reducedMotion, IEnumerable<Guid> preferredCategoryIds)
    {
        ArgumentNullException.ThrowIfNull(preferredCategoryIds);

        if (!Enum.IsDefined(theme))
        {
            throw new DomainException("invalid-theme", "Tema no válido.");
        }

        if (fontScalePercent is < MinFontScalePercent or > MaxFontScalePercent)
        {
            throw new DomainException(
                "invalid-font-scale",
                $"El tamaño de letra debe estar entre el {MinFontScalePercent} % y el {MaxFontScalePercent} %.");
        }

        Theme = theme;
        FontScalePercent = fontScalePercent;
        ReducedMotion = reducedMotion;

        var wanted = preferredCategoryIds.ToHashSet();
        _preferredCategories.RemoveAll(c => !wanted.Contains(c.CategoryId));
        foreach (var id in wanted.Where(id => _preferredCategories.TrueForAll(c => c.CategoryId != id)))
        {
            _preferredCategories.Add(new UserPreferredCategory(UserId, id));
        }
    }
}

/// <summary>Categoría favorita de un usuario (filtro de vista).</summary>
public sealed class UserPreferredCategory(Guid userId, Guid categoryId)
{
    public Guid UserId { get; private set; } = userId;

    public Guid CategoryId { get; private set; } = categoryId;
}
