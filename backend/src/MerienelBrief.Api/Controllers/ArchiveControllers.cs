using System.Globalization;
using MerienelBrief.Api.Auth;
using MerienelBrief.Application.Editions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MerienelBrief.Api.Controllers;

/// <summary>Ediciones anteriores. Listados y tarjetas son libres; el cuerpo sigue la política del archivo (ADR-005).</summary>
[ApiController]
[Route("api/v1/archive")]
[Tags("Archive")]
[Authorize(Policy = AuthSetup.RequireReader)]
[NoStore]
public sealed class ArchiveController(ArchiveQueries archive) : ControllerBase
{
    /// <summary>Ediciones archivadas, de la más reciente a la más antigua.</summary>
    [HttpGet("editions")]
    [ProducesResponseType<ArchiveEditionPageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ArchiveEditionPageDto> Editions([FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        archive.ListAsync(cursor, limit, cancellationToken);

    /// <summary>Tarjetas de una edición archivada (sin cuerpos).</summary>
    [HttpGet("editions/{date}")]
    [ProducesResponseType<ArchiveEditionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ArchiveEditionDto> Edition(string date, CancellationToken cancellationToken) =>
        DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? archive.GetAsync(User.GetUserId(), parsed, cancellationToken)
            : throw new Application.Common.NotFoundException("edition-not-in-archive", "No hay ninguna edición archivada en esa fecha.");

    /// <summary>Cuerpo de un artículo del archivo. 403 <c>daily-limit-reached</c> si consume del día y no queda tiempo.</summary>
    [HttpGet("articles/{slug}")]
    [ProducesResponseType<ArticleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ArticleDto> Article(string slug, CancellationToken cancellationToken) =>
        archive.GetArticleAsync(User.GetUserId(), slug, cancellationToken);
}

/// <summary>Búsqueda en la edición vigente y el archivo: devuelve titulares y resúmenes.</summary>
[ApiController]
[Route("api/v1/search")]
[Tags("Archive")]
[Authorize(Policy = AuthSetup.RequireReader)]
[EnableRateLimiting(AuthSetup.SearchLimit)]
[NoStore]
public sealed class SearchController(SearchQueries search) : ControllerBase
{
    /// <param name="q">Texto a buscar (2–200 caracteres; admite "frase exacta", OR y -excluir).</param>
    /// <param name="category">Slug de una categoría (opcional).</param>
    /// <param name="limit">Resultados (1–50, 20 por defecto).</param>
    [HttpGet]
    [ProducesResponseType<SearchResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<SearchResponseDto> Search([FromQuery] string? q, [FromQuery] string? category, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        search.SearchAsync(q, category, limit, cancellationToken);
}
