using LifeHub.Core.Closet;
using LifeHub.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Infrastructure.Closet;

public static class ClosetServices
{
    /// <summary>After AddMediaVault, which registers the photo storage, the "Photos" settings and the model's HTTP client.</summary>
    public static IServiceCollection AddCloset(this IServiceCollection services, LifeHubOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        // The demo and tests never call a model.
        if (options.UseFakeClients) services.AddSingleton<IClothingReader>(new FakeClothingReader());
        else services.AddSingleton<IClothingReader, OllamaClothingReader>();
        services.AddSingleton<ClosetSignal>();
        services.AddSingleton<ClosetService>();
        services.AddSingleton<ClosetSampleData>();
        services.AddSingleton<ClosetPhotoReader>();
        services.AddHostedService<ClosetPhotoReadingService>();
        services.AddHttpClient(WeatherForecast.ClientName, http =>
        {
            http.BaseAddress = new Uri(WeatherForecast.BaseUrl);
            http.Timeout = TimeSpan.FromSeconds(10);
            // The service asks every app to name itself. This names the app and nobody in particular.
            http.DefaultRequestHeaders.UserAgent.ParseAdd("LifeHub/1.0 (self-hosted)");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/geo+json");
        });
        services.AddSingleton<WeatherForecast>();
        services.AddSingleton<OutfitPlanner>();
        return services;
    }
}
