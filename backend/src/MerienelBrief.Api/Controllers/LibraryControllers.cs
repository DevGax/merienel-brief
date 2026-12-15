using MerienelBrief.Api.Auth;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Application.Editions;
using MerienelBrief.Application.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MerienelBrief.Api.Controllers;

/// <summary>Historial de lectura: titulares y resúmenes, siempre consultables.</summary>
[ApiController]
[Route("api/v1/me/history")]
[Tags("Library")]
[Authorize(Policy = AuthSetup.RequireReader)]
[NoStore]
public sealed class HistoryController(LibraryService library) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<LibraryItemDto>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<LibraryItemDto>> List(CancellationToken cancellationToken) =>
        library.HistoryAsync(User.GetUserId(), cancellationToken);
}

/// <summary>Artículos guardados. Guardar no da acceso al cuerpo: sigue las reglas de lectura.</summary>
[ApiController]
[Route("api/v1/me/saved")]
[Tags("Library")]
[Authorize(Policy = AuthSetup.RequireReader)]
[NoStore]
public sealed class SavedArticlesController(LibraryService library) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<LibraryItemDto>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<LibraryItemDto>> List(CancellationToken cancellationToken) =>
        library.SavedAsync(User.GetUserId(), cancellationToken);

    [HttpPut("{articleId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Save(Guid articleId, CancellationToken cancellationToken)
    {
        await library.SaveAsync(User.GetUserId(), articleId, cancellationToken);
        return NoContent();
    }

    [HttpDelete("{articleId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(Guid articleId, CancellationToken cancellationToken)
    {
        await library.RemoveSavedAsync(User.GetUserId(), articleId, cancellationToken);
        return NoContent();
    }
}

/// <summary>Preguntas de aprendizaje: sin puntuación; solo cuenta la primera respuesta.</summary>
[ApiController]
[Route("api/v1/articles/{articleId:guid}/questions")]
[Tags("Library")]
[Authorize(Policy = AuthSetup.RequireReader)]
[NoStore]
public sealed class QuestionsController(LibraryService library) : ControllerBase
{
    [HttpPost("{questionId:guid}/answer")]
    [ProducesResponseType<AnswerResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<AnswerResultDto> Answer(Guid articleId, Guid questionId, AnswerRequest request, CancellationToken cancellationToken) =>
        library.AnswerAsync(User.GetUserId(), articleId, questionId, request.SelectedOption, cancellationToken);
}
