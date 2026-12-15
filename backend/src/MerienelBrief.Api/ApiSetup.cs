using MerienelBrief.Api.Configuration;
using MerienelBrief.Api.Endpoints;
using MerienelBrief.Api.Infrastructure;
using MerienelBrief.Application;
using MerienelBrief.Infrastructure;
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

        builder.Services.AddOpenApi("v1");

        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration);

        builder.Services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

        return builder;
    }

    public static WebApplication UseMerienelApi(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseSerilogRequestLogging();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/openapi/v1.json", "MERIENEL BRIEF API v1");
                options.RoutePrefix = "swagger";
            });
        }

        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

        var v1 = app.MapGroup("/api/v1");
        v1.MapCategoryEndpoints();

        return app;
    }
}
