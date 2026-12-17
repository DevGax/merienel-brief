using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Settings;

namespace MerienelBrief.Domain.Tests.Settings;

public sealed class EditorialSettingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Each_update_increments_the_version()
    {
        var setting = EditorialSetting.Create("editorial", "{}", Now, null);
        var admin = Guid.CreateVersion7();

        setting.Update("""{"a":1}""", 1, Now.AddMinutes(1), admin);

        Assert.Equal(2, setting.Version);
        Assert.Equal(admin, setting.UpdatedBy);
        Assert.Equal("""{"a":1}""", setting.ValueJson);
    }

    [Fact]
    public void An_update_based_on_a_stale_version_is_rejected()
    {
        var setting = EditorialSetting.Create("editorial", "{}", Now, null);
        setting.Update("""{"a":1}""", 1, Now, null);

        var ex = Assert.Throws<DomainException>(() => setting.Update("""{"a":2}""", 1, Now, null));

        Assert.Equal("settings-version-conflict", ex.Code);
        Assert.Equal("""{"a":1}""", setting.ValueJson);
    }
}
