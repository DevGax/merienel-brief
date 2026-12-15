using Microsoft.AspNetCore.Mvc;

namespace MerienelBrief.Api.Auth;

/// <summary>ProblemDetails con <c>type</c> estable (docs/API.md, Convenciones).</summary>
internal static class Problems
{
    public const string TypeBase = "https://merienel-brief/problems/";

    public static ProblemDetails Create(int status, string code, string title, string? detail = null) =>
        new() { Status = status, Type = TypeBase + code, Title = title, Detail = detail };

    public static ObjectResult Validation(IDictionary<string, string[]> errors) =>
        new(new ValidationProblemDetails(errors)
        {
            Type = TypeBase + "validation",
            Title = "Hay datos que corregir",
            Status = StatusCodes.Status400BadRequest,
        })
        { StatusCode = StatusCodes.Status400BadRequest, ContentTypes = { "application/problem+json" } };

    public static ObjectResult Result(int status, string code, string title, string? detail = null) =>
        new(Create(status, code, title, detail)) { StatusCode = status, ContentTypes = { "application/problem+json" } };
}
