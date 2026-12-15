using MerienelBrief.Application.Catalog;

namespace MerienelBrief.Api.Endpoints;

internal static class CategoryEndpoints
{
    public static RouteGroupBuilder MapCategoryEndpoints(this RouteGroupBuilder group)
    {
        // Público en M1 para verificar el stack extremo a extremo; en M3 se aplicará deny-by-default
        // y se decidirá explícitamente qué endpoints quedan anónimos (la landing necesita las categorías).
        group.MapGet("/categories", async (CategoryQueries queries, CancellationToken ct) =>
                TypedResults.Ok(await queries.ListEnabledAsync(ct)))
            .WithName("ListCategories")
            .WithTags("Catalog");

        return group;
    }
}
