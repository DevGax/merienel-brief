using MerienelBrief.Application.Admin;
using MerienelBrief.Application.Catalog;
using MerienelBrief.Application.Common;
using MerienelBrief.Application.Editions;
using MerienelBrief.Application.Library;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Application.Reading;
using Microsoft.Extensions.DependencyInjection;

namespace MerienelBrief.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<CategoryQueries>();
        services.AddScoped<ReadingClock>();
        services.AddScoped<EditionQueries>();
        services.AddScoped<ArchiveQueries>();
        services.AddScoped<SearchQueries>();
        services.AddScoped<ReadingService>();
        services.AddScoped<LibraryService>();
        services.AddScoped<EditionPublisher>();
        services.AddScoped<EditionPreparationService>();
        services.AddScoped<EditionScheduleService>();
        services.AddScoped<Settings.EditorialSettingsStore>();
        services.AddScoped<Auditor>();
        services.AddScoped<JobRunLedger>();
        services.AddScoped<IngestionService>();
        services.AddScoped<ClusteringService>();
        services.AddScoped<CleanupService>();
        services.AddScoped<TriageService>();
        services.AddScoped<GenerationService>();
        services.AddScoped<EvaluationService>();
        services.AddScoped<PipelineRunner>();
        services.AddScoped<AdminSourcesService>();
        services.AddScoped<AdminPipelineService>();
        services.AddScoped<AuditLogQueries>();
        services.AddScoped<AdminArticlesService>();
        services.AddScoped<AdminEditionsService>();
        services.AddScoped<AdminSettingsService>();
        services.AddScoped<AdminOverviewService>();
        return services;
    }
}
