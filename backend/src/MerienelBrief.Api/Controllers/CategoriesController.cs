using MerienelBrief.Application.Catalog;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MerienelBrief.Api.Controllers;

/// <summary>Categorías editoriales visibles para los lectores.</summary>
[ApiController]
[Route("api/v1/categories")]
[Produces("application/json")]
[Tags("Catalog")]
public sealed class CategoriesController(CategoryQueries queries) : ControllerBase
{
    // Público de forma explícita: la landing muestra las categorías (deny-by-default, ADR-021).
    [AllowAnonymous]
    [HttpGet(Name = "ListCategories")]
    [ProducesResponseType<IReadOnlyList<CategoryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> List(CancellationToken cancellationToken) =>
        Ok(await queries.ListEnabledAsync(cancellationToken));
}
