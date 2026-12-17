using MerienelBrief.Api.Auth;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Application.Admin;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MerienelBrief.Api.Controllers;

/// <summary>Mesa de revisión de artículos (Editor). Cada decisión pasa por el flujo editorial y se audita.</summary>
[ApiController]
[Route("api/v1/admin/articles")]
[Tags("Admin")]
[Authorize(Policy = AuthSetup.RequireEditor)]
[EnableRateLimiting(AuthSetup.AdminLimit)]
[NoStore]
public sealed class AdminArticlesController(AdminArticlesService articles) : ControllerBase
{
    /// <param name="status">Filtra por estado (p. ej. <c>pendingReview</c>).</param>
    /// <param name="cursor">Valor <c>nextCursor</c> de la página anterior.</param>
    /// <param name="limit">De 1 a 100 (por defecto 30).</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    [HttpGet]
    [ProducesResponseType<AdminArticlePage>(StatusCodes.Status200OK)]
    public Task<AdminArticlePage> List([FromQuery] ArticleStatus? status, [FromQuery] string? cursor, CancellationToken cancellationToken, [FromQuery] int limit = 30) =>
        articles.ListAsync(status, cursor, limit, cancellationToken);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<AdminArticleDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<AdminArticleDetail> Get(Guid id, CancellationToken cancellationToken) => articles.GetAsync(id, cancellationToken);

    /// <summary>Aprobar, rechazar (con nota), devolver a revisión o archivar (con nota). Aprobar aplica las puertas de publicación.</summary>
    [HttpPost("{id:guid}/review")]
    [ProducesResponseType<AdminArticleDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<AdminArticleDetail> Review(Guid id, ReviewArticleRequest request, CancellationToken cancellationToken) =>
        articles.DecideAsync(id, request.Decision, request.Notes, HttpContext.ToAuditActor(), cancellationToken);

    /// <summary>Corrección del texto (en revisión o aprobado); queda en el historial con antes y después.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<AdminArticleDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<AdminArticleDetail> Edit(Guid id, EditArticleRequest request, CancellationToken cancellationToken) =>
        articles.EditAsync(
            id,
            new EditArticleCommand(request.Headline, request.Subheadline, request.Summary, request.BodyMarkdown, request.Context, request.KeyFacts, request.Notes),
            HttpContext.ToAuditActor(),
            cancellationToken);

    /// <summary>Verificación humana de una afirmación contra una de las fuentes del artículo.</summary>
    [HttpPost("{id:guid}/claims/{claimId:guid}/verify")]
    [ProducesResponseType<AdminArticleDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<AdminArticleDetail> VerifyClaim(Guid id, Guid claimId, VerifyClaimRequest request, CancellationToken cancellationToken) =>
        articles.VerifyClaimAsync(id, claimId, new VerifyClaimCommand(request.Support, request.SourceItemId, request.Quote, request.Notes), HttpContext.ToAuditActor(), cancellationToken);
}

/// <summary>Ediciones (Editor): preparar, componer a mano y publicar la de hoy.</summary>
[ApiController]
[Route("api/v1/admin/editions")]
[Tags("Admin")]
[Authorize(Policy = AuthSetup.RequireEditor)]
[EnableRateLimiting(AuthSetup.AdminLimit)]
[NoStore]
public sealed class AdminEditionsController(AdminEditionsService editions) : ControllerBase
{
    /// <param name="cursor">Fecha (<c>yyyy-MM-dd</c>) de la última edición vista.</param>
    /// <param name="limit">De 1 a 60 (por defecto 20).</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    [HttpGet]
    [ProducesResponseType<AdminEditionPage>(StatusCodes.Status200OK)]
    public Task<AdminEditionPage> List([FromQuery] string? cursor, CancellationToken cancellationToken, [FromQuery] int limit = 20) =>
        editions.ListAsync(cursor, limit, cancellationToken);

    /// <summary>Edición de un día (puede no existir aún) y los aprobados disponibles para componerla.</summary>
    [HttpGet("{date}")]
    [ProducesResponseType<AdminEditionDetail>(StatusCodes.Status200OK)]
    public Task<AdminEditionDetail> Get(DateOnly date, CancellationToken cancellationToken) => editions.GetAsync(date, cancellationToken);

    /// <summary>Composición automática y explicada; si ya había una edición sin publicar, se recompone.</summary>
    [HttpPost("{date}/prepare")]
    [ProducesResponseType<AdminPreparationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<AdminPreparationDto> Prepare(DateOnly date, CancellationToken cancellationToken) =>
        editions.PrepareAsync(date, HttpContext.ToAuditActor(), cancellationToken);

    /// <summary>Composición manual: piezas en orden, la primera es la principal.</summary>
    [HttpPut("{date}/articles")]
    [ProducesResponseType<AdminEditionDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<AdminEditionDetail> Compose(DateOnly date, ComposeEditionRequest request, CancellationToken cancellationToken) =>
        editions.ComposeAsync(date, request.Pieces, request.EditorNote, HttpContext.ToAuditActor(), cancellationToken);

    /// <summary>Publica la edición de hoy (una reducida exige <c>confirmReduced</c>). Repetirla no duplica nada.</summary>
    [HttpPost("{date}/publish")]
    [ProducesResponseType<AdminPublishResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<AdminPublishResult> Publish(DateOnly date, PublishEditionRequest request, CancellationToken cancellationToken) =>
        editions.PublishAsync(date, request.ConfirmReduced, HttpContext.ToAuditActor(), cancellationToken);
}

/// <summary>Resumen de la mesa de redacción y estado de la IA (Editor).</summary>
[ApiController]
[Route("api/v1/admin")]
[Tags("Admin")]
[Authorize(Policy = AuthSetup.RequireEditor)]
[EnableRateLimiting(AuthSetup.AdminLimit)]
[NoStore]
public sealed class AdminOverviewController(AdminOverviewService overview) : ControllerBase
{
    [HttpGet("overview")]
    [ProducesResponseType<AdminOverviewDto>(StatusCodes.Status200OK)]
    public Task<AdminOverviewDto> Overview(CancellationToken cancellationToken) => overview.GetAsync(cancellationToken);

    [HttpGet("ai/status")]
    [ProducesResponseType<AiStatusDto>(StatusCodes.Status200OK)]
    public Task<AiStatusDto> AiStatus(CancellationToken cancellationToken) => overview.AiStatusAsync(cancellationToken);
}

/// <summary>Ajustes editoriales (Admin): versionados y auditados.</summary>
[ApiController]
[Route("api/v1/admin/settings")]
[Tags("Admin")]
[Authorize(Policy = AuthSetup.RequireAdmin)]
[EnableRateLimiting(AuthSetup.AdminLimit)]
[NoStore]
public sealed class AdminSettingsController(AdminSettingsService settings) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<AdminSettingsDto>(StatusCodes.Status200OK)]
    public Task<AdminSettingsDto> Get(CancellationToken cancellationToken) => settings.GetAsync(cancellationToken);

    /// <summary>Guarda los ajustes. 409 si otro Admin los cambió después de leerlos; 422 si son incoherentes.</summary>
    [HttpPut]
    [ProducesResponseType<AdminSettingsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<AdminSettingsDto> Update(UpdateSettingsRequest request, CancellationToken cancellationToken) =>
        settings.UpdateAsync(request.Values, request.Version, HttpContext.ToAuditActor(), cancellationToken);
}

/// <summary>Usuarios (Admin): rol y bloqueo. Nadie se cambia ni se bloquea a sí mismo.</summary>
[ApiController]
[Route("api/v1/admin/users")]
[Tags("Admin")]
[Authorize(Policy = AuthSetup.RequireAdmin)]
[EnableRateLimiting(AuthSetup.AdminLimit)]
[NoStore]
public sealed class AdminUsersController(AdminUsersService users) : ControllerBase
{
    /// <param name="query">Parte del correo.</param>
    /// <param name="cursor">Valor <c>nextCursor</c> de la página anterior.</param>
    /// <param name="limit">De 1 a 100 (por defecto 30).</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    [HttpGet]
    [ProducesResponseType<AdminUserPage>(StatusCodes.Status200OK)]
    public Task<AdminUserPage> List([FromQuery] string? query, [FromQuery] string? cursor, CancellationToken cancellationToken, [FromQuery] int limit = 30) =>
        users.ListAsync(query, cursor, limit, cancellationToken);

    [HttpPut("{id:guid}/role")]
    [ProducesResponseType<AdminUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<AdminUserDto> SetRole(Guid id, SetRoleRequest request, CancellationToken cancellationToken) =>
        users.SetRoleAsync(id, request.Role, HttpContext.ToAuditActor(), cancellationToken);

    /// <summary>Bloquea la cuenta y cierra todas sus sesiones (el token en curso caduca en ≤ 10 min).</summary>
    [HttpPost("{id:guid}/block")]
    [ProducesResponseType<AdminUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<AdminUserDto> Block(Guid id, BlockUserRequest request, CancellationToken cancellationToken) =>
        users.BlockAsync(id, request.Reason, HttpContext.ToAuditActor(), cancellationToken);

    [HttpPost("{id:guid}/unblock")]
    [ProducesResponseType<AdminUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<AdminUserDto> Unblock(Guid id, CancellationToken cancellationToken) =>
        users.UnblockAsync(id, HttpContext.ToAuditActor(), cancellationToken);

    /// <summary>Quita el segundo factor de otra cuenta (dispositivo perdido) y cierra todas sus sesiones.</summary>
    [HttpPost("{id:guid}/mfa/reset")]
    [ProducesResponseType<AdminUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<AdminUserDto> ResetMfa(Guid id, CancellationToken cancellationToken) =>
        users.ResetMfaAsync(id, HttpContext.ToAuditActor(), cancellationToken);
}
