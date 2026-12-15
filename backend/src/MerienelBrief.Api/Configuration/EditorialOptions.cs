using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Api.Configuration;

public sealed class EditorialOptions
{
    public const string SectionName = "Editorial";

    /// <summary>Zona horaria editorial (IANA). Decide la fecha de cada edición y la zona por defecto de los usuarios.</summary>
    [Required]
    public string TimeZone { get; set; } = "Europe/Madrid";
}

internal sealed class EditorialOptionsValidator : IValidateOptions<EditorialOptions>
{
    public ValidateOptionsResult Validate(string? name, EditorialOptions options) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(options.TimeZone, out _)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"Editorial:TimeZone '{options.TimeZone}' no es una zona horaria IANA conocida.");
}
