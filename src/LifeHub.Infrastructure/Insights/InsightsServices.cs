using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Infrastructure.Insights;

public static class InsightsServices
{
    public static IServiceCollection AddInsights(this IServiceCollection services)
    {
        services.AddSingleton<ReminderService>();
        return services;
    }
}
