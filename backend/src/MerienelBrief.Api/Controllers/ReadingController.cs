using MerienelBrief.Api.Auth;
using MerienelBrief.Application.Reading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MerienelBrief.Api.Controllers;

/// <summary>Estado del tiempo de lectura del día y pantalla de cierre.</summary>
[ApiController]
[Route("api/v1/reading")]
[Tags("Reading")]
[Authorize(Policy = AuthSetup.RequireReader)]
[NoStore]
public sealed class ReadingController(ReadingService reading) : ControllerBase
{
    [HttpGet("status")]
    [ProducesResponseType<ReadingStatusDto>(StatusCodes.Status200OK)]
    public Task<ReadingStatusDto> Status(CancellationToken cancellationToken) =>
        reading.GetStatusAsync(User.GetUserId(), cancellationToken);

    [HttpGet("closing-summary")]
    [ProducesResponseType<ClosingSummaryDto>(StatusCodes.Status200OK)]
    public Task<ClosingSummaryDto> ClosingSummary(CancellationToken cancellationToken) =>
        reading.GetClosingSummaryAsync(User.GetUserId(), cancellationToken);
}
