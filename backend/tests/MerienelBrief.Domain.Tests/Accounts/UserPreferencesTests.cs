using MerienelBrief.Domain.Accounts;
using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Tests.Accounts;

public sealed class UserPreferencesTests
{
    private static readonly Guid User = Guid.CreateVersion7();

    [Fact]
    public void Defaults_follow_the_system_theme_at_normal_size()
    {
        var prefs = UserPreferences.CreateDefault(User);

        Assert.Equal(ThemePreference.System, prefs.Theme);
        Assert.Equal(100, prefs.FontScalePercent);
        Assert.False(prefs.ReducedMotion);
        Assert.Empty(prefs.PreferredCategories);
    }

    [Fact]
    public void Update_replaces_preferred_categories_without_duplicates()
    {
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();
        var c = Guid.CreateVersion7();
        var prefs = UserPreferences.CreateDefault(User);

        prefs.Update(ThemePreference.Dark, 115, true, [a, b, b]);
        prefs.Update(ThemePreference.Dark, 115, true, [b, c]);

        Assert.Equal(ThemePreference.Dark, prefs.Theme);
        Assert.Equal(new HashSet<Guid> { b, c }, prefs.PreferredCategories.Select(p => p.CategoryId).ToHashSet());
        Assert.Equal(2, prefs.PreferredCategories.Count);
    }

    [Theory]
    [InlineData(89)]
    [InlineData(151)]
    public void Rejects_font_scale_out_of_range(int scale)
    {
        var ex = Assert.Throws<DomainException>(() => UserPreferences.CreateDefault(User).Update(ThemePreference.System, scale, false, []));
        Assert.Equal("invalid-font-scale", ex.Code);
    }

    [Fact]
    public void Rejects_undefined_theme()
    {
        var ex = Assert.Throws<DomainException>(() => UserPreferences.CreateDefault(User).Update((ThemePreference)7, 100, false, []));
        Assert.Equal("invalid-theme", ex.Code);
    }
}
