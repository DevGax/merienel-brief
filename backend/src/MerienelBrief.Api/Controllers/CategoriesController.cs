using MerienelBrief.Application.Catalog;
using Microsoft.AspNetCore.Mvc;

namespace MerienelBrief.Api.Controllers;

/// <summary>Categorías editoriales visibles para los lectores.</summary>
[ApiController]
[Route("api/v1/categories")]
[Produces("application/json")]
[Tags("Catalog")]
public sealed class CategoriesController(CategoryQueries queries) : ControllerBase
{
    // Anónimo en M1 para verificar el stack extremo a extremo; en M3 se aplicará deny-by-default
    // y se marcará explícitamente como público (la landing necesita las categorías).
    [HttpGet(Name = "ListCategories")]
    [ProducesResponseType<IReadOnlyList<CategoryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> List(CancellationToken cancellationToken) =>
        Ok(await queries.ListEnabledAsync(cancellationToken));
}
