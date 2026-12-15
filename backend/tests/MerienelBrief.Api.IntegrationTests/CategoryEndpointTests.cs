using System.Net;
using System.Net.Http.Json;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Application.Catalog;

namespace MerienelBrief.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class CategoryEndpointTests(PostgresApiFactory factory)
{
    [Fact]
    public async Task Lists_the_twelve_seeded_categories_in_editorial_order()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/api/v1/categories", UriKind.Relative), TestContext.Current.CancellationToken);
        var categories = await response.Content.ReadFromJsonAsync<List<CategoryDto>>(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(categories);
        var seeded = categories.Where(c => c.SortOrder <= 12).ToList();
        Assert.Equal(12, seeded.Count);
        Assert.Equal("actualidad", seeded[0].Slug);
        Assert.Equal("curiosidades", seeded[^1].Slug);
        Assert.Equal(seeded.OrderBy(c => c.SortOrder).Select(c => c.Slug), seeded.Select(c => c.Slug));
    }
}
