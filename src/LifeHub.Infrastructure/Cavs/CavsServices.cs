using LifeHub.Infrastructure.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Infrastructure.Cavs;

public static class CavsServices
{
    public static IServiceCollection AddCavs(this IServiceCollection services, IConfiguration configuration, LifeHubOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        services.Configure<CavsOptions>(configuration.GetSection(CavsOptions.SectionName));
        if (options.UseFakeClients)
        {
            services.AddSingleton<INbaSchedule, FakeNbaSchedule>();
        }
        else
        {
            services.AddHttpClient(NbaScheduleClient.ClientName, http =>
            {
                http.Timeout = TimeSpan.FromMinutes(1);
                http.DefaultRequestHeaders.UserAgent.ParseAdd("LifeHub/1.0 (self-hosted)");
                http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            });
            services.AddSingleton<INbaSchedule, NbaScheduleClient>();
        }
        services.AddSingleton<CavsService>();
        services.AddSingleton<CavsSampleData>();
        services.AddHostedService<CavsSyncService>();
        return services;
    }
}
