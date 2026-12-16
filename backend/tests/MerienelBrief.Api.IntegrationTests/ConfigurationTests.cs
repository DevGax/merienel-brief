using MerienelBrief.Application.Common;

namespace MerienelBrief.Api.IntegrationTests;

public sealed class ConfigurationTests
{
    [Theory]
    [InlineData("Europe/Madrid", true)]
    [InlineData("America/Mexico_City", true)]
    [InlineData("Marte/Olympus", false)]
    public void Editorial_time_zone_must_be_a_known_iana_zone(string zone, bool valid)
    {
        var result = new EditorialOptionsValidator().Validate(null, new EditorialOptions { TimeZone = zone });

        Assert.Equal(valid, result.Succeeded);
    }
}
