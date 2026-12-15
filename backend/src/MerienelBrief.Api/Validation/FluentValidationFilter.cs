using FluentValidation;
using MerienelBrief.Api.Auth;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MerienelBrief.Api.Validation;

/// <summary>Valida con FluentValidation (ADR-008) cada argumento de acción que tenga validador y responde 400 ValidationProblem.</summary>
internal sealed class FluentValidationFilter(IServiceProvider services) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var argument in context.ActionArguments.Values.OfType<object>())
        {
            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (services.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var result = await validator.ValidateAsync(new ValidationContext<object>(argument), context.HttpContext.RequestAborted);
            foreach (var group in result.Errors.GroupBy(e => JsonName(e.PropertyName)))
            {
                errors[group.Key] = [.. group.Select(e => e.ErrorMessage).Distinct()];
            }
        }

        if (errors.Count > 0)
        {
            context.Result = Problems.Validation(errors);
            return;
        }

        await next();
    }

    private static string JsonName(string property) =>
        string.IsNullOrEmpty(property) ? property : char.ToLowerInvariant(property[0]) + property[1..];
}
