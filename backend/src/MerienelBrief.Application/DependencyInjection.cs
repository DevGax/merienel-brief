using MerienelBrief.Application.Catalog;
using Microsoft.Extensions.DependencyInjection;

namespace MerienelBrief.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<CategoryQueries>();
        return services;
    }
}
