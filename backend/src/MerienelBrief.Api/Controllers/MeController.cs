using System.Text.Json;
using MerienelBrief.Api.Auth;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Api.Controllers;

/// <summary>Perfil, preferencias, exportación y borrado de la cuenta del usuario autenticado.</summary>
[ApiController]
[Route("api/v1/me")]
[Tags("Me")]
[NoStore]
public sealed class MeController(AccountService accounts) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ProfileDto>(StatusCodes.Status200OK)]
    public async Task<ProfileDto> Get() => await accounts.GetProfileAsync(User.GetUserId());

    /// <summary>Actualiza nombre y/o zona horaria (el cambio de zona entra en vigor al día siguiente; uno cada 7 días).</summary>
    [HttpPatch]
    [ProducesResponseType<ProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ProfileDto> Update(UpdateProfileRequest request) =>
        await accounts.UpdateProfileAsync(User.GetUserId(), new UpdateProfileCommand(request.DisplayName, request.TimeZone));

    [HttpGet("preferences")]
    [ProducesResponseType<PreferencesDto>(StatusCodes.Status200OK)]
    public async Task<PreferencesDto> GetPreferences(CancellationToken cancellationToken) =>
        await accounts.GetPreferencesAsync(User.GetUserId(), cancellationToken);

    [HttpPut("preferences")]
    [ProducesResponseType<PreferencesDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<PreferencesDto> UpdatePreferences(PreferencesRequest request, CancellationToken cancellationToken) =>
        await accounts.UpdatePreferencesAsync(
            User.GetUserId(),
            new PreferencesDto(request.Theme, request.FontScalePercent, request.ReducedMotion, request.PreferredCategoryIds),
            cancellationToken);

    /// <summary>Descarga de los datos personales (RGPD).</summary>
    [HttpGet("export")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Export([FromServices] IOptions<JsonOptions> json, CancellationToken cancellationToken)
    {
        var export = await accounts.ExportAsync(User.GetUserId(), cancellationToken);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(export, json.Value.JsonSerializerOptions);
        return File(bytes, "application/json", $"merienel-brief-datos-{export.ExportedAt:yyyy-MM-dd}.json");
    }

    /// <summary>Borra la cuenta y todos sus datos. Exige la contraseña actual.</summary>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Delete(DeleteAccountRequest request)
    {
        if (!await accounts.DeleteAccountAsync(User.GetUserId(), request.Password))
        {
            return Problems.Result(StatusCodes.Status400BadRequest, "wrong-password", "La contraseña no es correcta");
        }

        RefreshCookie.Clear(Response);
        return NoContent();
    }
}
