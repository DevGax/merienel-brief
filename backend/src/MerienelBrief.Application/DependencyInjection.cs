using MerienelBrief.Application.Catalog;
using MerienelBrief.Application.Editions;
using MerienelBrief.Application.Library;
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
        services.AddScoped<ReadingService>();
        services.AddScoped<LibraryService>();
        services.AddScoped<EditionPublisher>();
        return services;
    }
}
