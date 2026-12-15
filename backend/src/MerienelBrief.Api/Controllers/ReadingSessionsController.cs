using MerienelBrief.Api.Auth;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Application.Reading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MerienelBrief.Api.Controllers;

/// <summary>
/// Protocolo del temporizador (docs/ARCHITECTURE.md §6.3). El cliente solo informa de actividad: el
/// servidor decide cuánto tiempo cobrar con su propio reloj.
/// </summary>
[ApiController]
[Route("api/v1/reading-sessions")]
[Tags("Reading")]
[Authorize(Policy = AuthSetup.RequireReader)]
[EnableRateLimiting(AuthSetup.ReadingLimit)]
[NoStore]
public sealed class ReadingSessionsController(ReadingService reading) : ControllerBase
{
    /// <summary>Abre una sesión sobre un artículo de la edición vigente. No cobra tiempo.</summary>
    [HttpPost]
    [ProducesResponseType<OpenedSessionDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Open(OpenSessionRequest request, CancellationToken cancellationToken)
    {
        var opened = await reading.OpenAsync(User.GetUserId(), request.ArticleId, request.ClientInstanceId, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, opened);
    }

    /// <summary>Latido de actividad. Idempotente por <c>sequence</c>.</summary>
    [HttpPost("{id:guid}/heartbeats")]
    [ProducesResponseType<ReadingStatusDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ReadingStatusDto> Heartbeat(Guid id, HeartbeatRequest request, CancellationToken cancellationToken) =>
        reading.HeartbeatAsync(User.GetUserId(), id, request.Sequence, request.TakeOver, request.ReachedEnd, cancellationToken);

    /// <summary>Pausa: el cliente la envía al ocultarse la pestaña, perder el foco, quedar inactivo o salir del artículo.</summary>
    [HttpPost("{id:guid}/pause")]
    [ProducesResponseType<ReadingStatusDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ReadingStatusDto> Pause(Guid id, CancellationToken cancellationToken) =>
        reading.PauseAsync(User.GetUserId(), id, cancellationToken);
}
