using MerienelBrief.Api.Auth;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Application.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MerienelBrief.Api.Controllers;

/// <summary>Registro de fuentes con licencia (Admin). Toda escritura queda auditada.</summary>
[ApiController]
[Route("api/v1/admin/sources")]
[Tags("Admin")]
[Authorize(Policy = AuthSetup.RequireAdmin)]
[EnableRateLimiting(AuthSetup.AdminLimit)]
[NoStore]
public sealed class AdminSourcesController(AdminSourcesService sources) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SourceDto>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<SourceDto>> List(CancellationToken cancellationToken) => sources.ListAsync(cancellationToken);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<SourceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<SourceDto> Get(Guid id, CancellationToken cancellationToken) => sources.GetAsync(id, cancellationToken);

    /// <summary>Alta de una fuente: nace sin licencia verificada y deshabilitada.</summary>
    [HttpPost]
    [ProducesResponseType<SourceDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<SourceDto>> Create(CreateSourceRequest request, CancellationToken cancellationToken)
    {
        var created = await sources.CreateAsync(
            new CreateSourceCommand(request.Name, request.Connector, request.EndpointUrl, request.HomepageUrl, request.Language, request.UsageMode, request.ReliabilityTier, request.DefaultCategoryId, request.FetchIntervalMinutes),
            HttpContext.ToAuditActor(),
            cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>Registra la licencia leída en el aviso legal oficial (quién y cuándo quedan guardados).</summary>
    [HttpPost("{id:guid}/license")]
    [ProducesResponseType<SourceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<SourceDto> RecordLicense(Guid id, RecordLicenseRequest request, CancellationToken cancellationToken) =>
        sources.RecordLicenseAsync(id, new RecordLicenseCommand(request.LicenseType, request.LicenseUrl, request.Note), HttpContext.ToAuditActor(), cancellationToken);

    /// <summary>Habilitar exige licencia verificada (422 <c>license-not-verified</c>).</summary>
    [HttpPost("{id:guid}/enable")]
    [ProducesResponseType<SourceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<SourceDto> Enable(Guid id, CancellationToken cancellationToken) =>
        sources.EnableAsync(id, HttpContext.ToAuditActor(), cancellationToken);

    [HttpPost("{id:guid}/disable")]
    [ProducesResponseType<SourceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<SourceDto> Disable(Guid id, DisableSourceRequest request, CancellationToken cancellationToken) =>
        sources.DisableAsync(id, request.Reason, HttpContext.ToAuditActor(), cancellationToken);
}

/// <summary>Registro de ejecuciones del pipeline (<c>content_generation_runs</c>).</summary>
[ApiController]
[Route("api/v1/admin/runs")]
[Tags("Admin")]
[Authorize(Policy = AuthSetup.RequireEditor)]
[EnableRateLimiting(AuthSetup.AdminLimit)]
[NoStore]
public sealed class AdminRunsController(AdminPipelineService pipeline) : ControllerBase
{
    /// <param name="job">Filtra por job (<c>ingest</c>, <c>cluster</c>, <c>cleanup</c>).</param>
    /// <param name="cursor">Valor <c>nextCursor</c> de la página anterior.</param>
    /// <param name="limit">De 1 a 100 (por defecto 20).</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    [HttpGet]
    [ProducesResponseType<JobRunPage>(StatusCodes.Status200OK)]
    public Task<JobRunPage> List([FromQuery] string? job, [FromQuery] string? cursor, CancellationToken cancellationToken, [FromQuery] int limit = 20) =>
        pipeline.ListRunsAsync(job, cursor, limit, cancellationToken);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<JobRunDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<JobRunDto> Get(Guid id, CancellationToken cancellationToken) => pipeline.GetRunAsync(id, cancellationToken);
}

/// <summary>Disparo manual de jobs (Admin): idempotente con <c>Idempotency-Key</c> y auditado.</summary>
[ApiController]
[Route("api/v1/admin/jobs")]
[Tags("Admin")]
[Authorize(Policy = AuthSetup.RequireAdmin)]
[EnableRateLimiting(AuthSetup.AdminLimit)]
[NoStore]
public sealed class AdminJobsController(AdminPipelineService pipeline) : ControllerBase
{
    /// <summary>
    /// Encola una ejecución que hará un Worker. 202 si se encola; 200 con <c>accepted: false</c> si esa misma
    /// petición ya estaba encolada o hecha; 503 <c>scheduler-not-ready</c> si ningún Worker ha registrado el job.
    /// </summary>
    [HttpPost("{jobKey}/trigger")]
    [ProducesResponseType<TriggerResult>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<TriggerResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Trigger(string jobKey, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken cancellationToken)
    {
        var result = await pipeline.TriggerAsync(jobKey, idempotencyKey, HttpContext.ToAuditActor(), cancellationToken);
        return result.Accepted ? Accepted(result) : Ok(result);
    }
}

/// <summary>Auditoría (Admin, solo lectura).</summary>
[ApiController]
[Route("api/v1/admin/audit-logs")]
[Tags("Admin")]
[Authorize(Policy = AuthSetup.RequireAdmin)]
[EnableRateLimiting(AuthSetup.AdminLimit)]
[NoStore]
public sealed class AdminAuditLogsController(AuditLogQueries audit) : ControllerBase
{
    /// <param name="entityType">Filtra por tipo de entidad (p. ej. <c>content_source</c>).</param>
    /// <param name="cursor">Valor <c>nextCursor</c> de la página anterior.</param>
    /// <param name="limit">De 1 a 100 (por defecto 50).</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    [HttpGet]
    [ProducesResponseType<AuditLogPage>(StatusCodes.Status200OK)]
    public Task<AuditLogPage> List([FromQuery] string? entityType, [FromQuery] string? cursor, CancellationToken cancellationToken, [FromQuery] int limit = 50) =>
        audit.ListAsync(entityType, cursor, limit, cancellationToken);
}
