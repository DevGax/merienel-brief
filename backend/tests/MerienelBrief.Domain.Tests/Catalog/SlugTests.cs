using MerienelBrief.Domain.Catalog;
using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Tests.Catalog;

public sealed class SlugTests
{
    [Theory]
    [InlineData("historia")]
    [InlineData("tecnologia-ia")]
    [InlineData("siglo-21")]
    public void Accepts_lowercase_ascii_with_single_hyphens(string value) =>
        Assert.Equal(value, Slug.Validate(value));

    [Theory]
    [InlineData("")]
    [InlineData("Historia")]
    [InlineData("tecnología")]
    [InlineData("-historia")]
    [InlineData("historia-")]
    [InlineData("doble--guion")]
    [InlineData("con espacio")]
    public void Rejects_invalid_values(string value)
    {
        var ex = Assert.Throws<DomainException>(() => Slug.Validate(value));
        Assert.Equal("invalid_slug", ex.Code);
    }

    [Fact]
    public void Rejects_values_longer_than_max_length() =>
        Assert.Throws<DomainException>(() => Slug.Validate(new string('a', Slug.MaxLength + 1)));
}
