using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Infrastructure.Options;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.MediaVault.PriceWatch;

public static class PriceWatchServices
{
    /// <summary>The wishlist price watch (decision 075). Its sources stay off until their keys are set.</summary>
    public static IServiceCollection AddPriceWatch(this IServiceCollection services, IConfiguration configuration, LifeHubOptions options)
    {
        services.Configure<ItadOptions>(configuration.GetSection(ItadOptions.SectionName));
        services.Configure<EbayOptions>(configuration.GetSection(EbayOptions.SectionName));
        services.AddHttpClient(ItadSource.ClientName, http =>
        {
            http.BaseAddress = new Uri(ItadSource.BaseUrl);
            http.Timeout = TimeSpan.FromSeconds(20);
            http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent.For(null));
        });
        services.AddHttpClient(EbaySource.ClientName, http =>
        {
            http.BaseAddress = new Uri(EbaySource.BaseUrl);
            http.Timeout = TimeSpan.FromSeconds(20);
            http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent.For(null));
        });

        // IsThereAnyDeal and eBay stay off without their keys, which the demo never has.
        services.AddSingleton<IPriceWatchSource, DiscogsWatchSource>();
        services.AddSingleton<IPriceWatchSource>(sp => new ItadSource(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(ItadSource.ClientName), sp.GetRequiredService<IMemoryCache>(), sp.GetRequiredService<IOptions<ItadOptions>>()));
        services.AddSingleton<IPriceWatchSource>(sp => new EbaySource(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(EbaySource.ClientName), sp.GetRequiredService<IOptions<EbayOptions>>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<PriceWatchService>();
        // Every 6 hours on a real server; the demo's sample prices don't move.
        if (!options.UseFakeClients) services.AddHostedService<PriceWatchCheckService>();
        return services;
    }
}
