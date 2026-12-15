using FluentValidation;
using MerienelBrief.Api.Auth;
using MerienelBrief.Api.Configuration;
using MerienelBrief.Api.Validation;
using MerienelBrief.Api.Infrastructure;
using MerienelBrief.Application;
using MerienelBrief.Infrastructure;
using MerienelBrief.Infrastructure.Identity;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Serilog;

namespace MerienelBrief.Api;

internal static class ApiSetup
{
    public static WebApplicationBuilder AddMerienelApi(this WebApplicationBuilder builder)
    {
        builder.Services.AddSerilog((services, logger) => logger
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext());

        builder.Services.AddOptions<EditorialOptions>()
            .Bind(builder.Configuration.GetSection(EditorialOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<EditorialOptions>, EditorialOptionsValidator>();

        builder.Services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = ctx =>
                ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier);
        builder.Services.AddExceptionHandler<DomainExceptionHandler>();

        builder.Services.AddControllers(options => options.Filters.Add<FluentValidationFilter>())
            .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase)));
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase)));
        builder.Services.AddValidatorsFromAssemblyContaining<Program>(includeInternalTypes: true);
        builder.Services.AddOpenApi("v1");

        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddAccounts(builder.Configuration);
        builder.Services.AddMerienelAuth(builder.Configuration);

        builder.Services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

        return builder;
    }

    public static WebApplication UseMerienelApi(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseSerilogRequestLogging();

        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi().AllowAnonymous();
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/openapi/v1.json", "MERIENEL BRIEF API v1");
                options.RoutePrefix = "swagger";
            });
        }

        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();

        app.MapControllers();

        // Rutas inexistentes: 404 ProblemDetails también para anónimos. Sin esto, la política por defecto
        // respondería 401 y permitiría distinguir qué rutas existen.
        app.MapFallback(() => Results.Problem(statusCode: StatusCodes.Status404NotFound, type: "https://merienel-brief/problems/not-found", title: "No encontrado"))
            .AllowAnonymous()
            .ExcludeFromDescription();

        return app;
    }
}
