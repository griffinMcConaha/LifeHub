using LifeHub.Infrastructure.Insights.Delivery;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Infrastructure.Insights;

public static class InsightsServices
{
    public static IServiceCollection AddInsights(this IServiceCollection services, IConfiguration configuration, bool demo)
    {
        services.AddSingleton<ReminderService>();
        services.AddSingleton<InsightService>();

        services.Configure<ReminderDeliveryOptions>(configuration.GetSection(ReminderDeliveryOptions.SectionName));
        services.AddHttpClient(NtfyChannel.ClientName, http => http.Timeout = TimeSpan.FromSeconds(15));
        services.AddSingleton<IReminderChannel, NtfyChannel>();
        services.AddSingleton<IReminderChannel, EmailChannel>();
        services.AddSingleton<ReminderDispatcher>();
        // The public demo never sends anything anywhere.
        if (!demo) services.AddHostedService<ReminderDispatchService>();
        return services;
    }
}
