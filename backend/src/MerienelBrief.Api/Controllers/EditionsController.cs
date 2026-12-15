using MerienelBrief.Api.Auth;
using MerienelBrief.Application.Editions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MerienelBrief.Api.Controllers;

/// <summary>Edición vigente: la misma para todos los lectores.</summary>
[ApiController]
[Route("api/v1/editions")]
[Tags("Editions")]
[Authorize(Policy = AuthSetup.RequireReader)]
[NoStore]
public sealed class EditionsController(EditionQueries editions) : ControllerBase
{
    /// <summary>Portada: metadatos y tarjetas (sin cuerpos).</summary>
    [HttpGet("current")]
    [ProducesResponseType<EditionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<EditionDto> Current(CancellationToken cancellationToken) =>
        editions.GetCurrentAsync(User.GetUserId(), cancellationToken);

    /// <summary>Cuerpo completo de un artículo. 403 <c>daily-limit-reached</c> si no queda tiempo hoy.</summary>
    [HttpGet("current/articles/{slug}")]
    [ProducesResponseType<ArticleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ArticleDto> Article(string slug, CancellationToken cancellationToken) =>
        editions.GetCurrentArticleAsync(User.GetUserId(), slug, cancellationToken);
}
