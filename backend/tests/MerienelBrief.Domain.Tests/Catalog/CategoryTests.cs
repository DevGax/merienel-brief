using MerienelBrief.Domain.Catalog;
using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Tests.Catalog;

public sealed class CategoryTests
{
    private static Category NewCategory() =>
        Category.Create(Guid.CreateVersion7(), "ciencia", "  Ciencia y descubrimientos ", "Hallazgos.", 5, "cat-ciencia");

    [Fact]
    public void Create_trims_text_and_starts_enabled()
    {
        var category = NewCategory();

        Assert.Equal("Ciencia y descubrimientos", category.Name);
        Assert.True(category.IsEnabled);
        Assert.Null(category.DeletedAt);
    }

    [Fact]
    public void Create_requires_an_id() =>
        Assert.Throws<DomainException>(() => Category.Create(Guid.Empty, "ciencia", "Ciencia", "", 1, "cat-ciencia"));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_requires_a_name(string name) =>
        Assert.Throws<DomainException>(() => Category.Create(Guid.CreateVersion7(), "ciencia", name, "", 1, "cat-ciencia"));

    [Fact]
    public void Create_rejects_negative_sort_order() =>
        Assert.Throws<DomainException>(() => Category.Create(Guid.CreateVersion7(), "ciencia", "Ciencia", "", -1, "cat-ciencia"));

    [Fact]
    public void Soft_delete_disables_and_cannot_be_reenabled()
    {
        var category = NewCategory();
        var at = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

        category.SoftDelete(at);

        Assert.False(category.IsEnabled);
        Assert.Equal(at, category.DeletedAt);
        Assert.Throws<DomainException>(category.Enable);
    }

    [Fact]
    public void Soft_delete_keeps_the_first_deletion_time()
    {
        var category = NewCategory();
        var first = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

        category.SoftDelete(first);
        category.SoftDelete(first.AddDays(1));

        Assert.Equal(first, category.DeletedAt);
    }

    [Fact]
    public void Disable_and_enable_toggle_visibility()
    {
        var category = NewCategory();

        category.Disable();
        Assert.False(category.IsEnabled);

        category.Enable();
        Assert.True(category.IsEnabled);
    }
}
