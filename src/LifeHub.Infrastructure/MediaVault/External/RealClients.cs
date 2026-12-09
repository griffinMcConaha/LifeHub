using System.Net.Http.Headers;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Storage;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.MediaVault.External;

public static class RealClients
{
    private const string MusicBrainz = "musicbrainz";
    private const string Discogs = "discogs";
    private const string Images = "cover-images";

    private static SocketsHttpHandler Pooled() => new() { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };

    /// <summary>Registers the HTTP clients for MusicBrainz, the Cover Art Archive and Discogs.</summary>
    public static IServiceCollection AddRealMetadataClients(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMemoryCache();
        services.Configure<MusicBrainzOptions>(configuration.GetSection(MusicBrainzOptions.SectionName));
        services.Configure<DiscogsOptions>(configuration.GetSection(DiscogsOptions.SectionName));

        services.AddKeyedSingleton(MusicBrainz, (sp, _) => new RateGate(TimeSpan.FromSeconds(1.05), sp.GetRequiredService<TimeProvider>()));
        services.AddKeyedSingleton(Discogs, (sp, _) => new RateGate(TimeSpan.FromSeconds(1.05), sp.GetRequiredService<TimeProvider>()));

        services.AddHttpClient(MusicBrainz, (sp, http) =>
            {
                http.BaseAddress = new Uri(MusicBrainzClient.BaseUrl);
                http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent.For(sp.GetRequiredService<IOptions<MusicBrainzOptions>>().Value.ContactEmail));
                http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .ConfigurePrimaryHttpMessageHandler(Pooled)
            .AddResilience()
            // MusicBrainz: one request a second.
            .AddHttpMessageHandler(sp => new HostRateLimiter(sp.GetRequiredKeyedService<RateGate>(MusicBrainz)));

        services.AddHttpClient(Discogs, (sp, http) =>
            {
                http.BaseAddress = new Uri(DiscogsClient.BaseUrl);
                http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent.For(null));
                http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.discogs.v2.discogs+json"));
                var token = sp.GetRequiredService<IOptions<DiscogsOptions>>().Value.Token;
                if (!string.IsNullOrWhiteSpace(token))
                    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Discogs", "token=" + token.Trim());
            })
            .ConfigurePrimaryHttpMessageHandler(Pooled)
            .AddResilience()
            // Discogs: 60 a minute with a token.
            .AddHttpMessageHandler(sp => new HostRateLimiter(sp.GetRequiredKeyedService<RateGate>(Discogs)));

        services.AddHttpClient(Images, http =>
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent.For(null));
                http.Timeout = TimeSpan.FromSeconds(30);
            })
            // Redirects are followed by hand so every hop's host is checked.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
            // Adding a record waits for its cover, so one quick retry; a missing cover isn't worth a long wait.
            .AddResilience(retries: 1, delay: TimeSpan.FromMilliseconds(500), total: TimeSpan.FromSeconds(25));

        // The library services are singletons, so the clients are too. Each holds one HttpClient
        // whose pooled connections are recycled every few minutes (DNS changes are picked up).
        services.AddSingleton<IMusicBrainzClient>(sp => new MusicBrainzClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(MusicBrainz), sp.GetRequiredService<IMemoryCache>()));
        services.AddSingleton<IDiscogsClient>(sp => new DiscogsClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(Discogs), sp.GetRequiredService<IMemoryCache>(), sp.GetRequiredService<IOptions<DiscogsOptions>>()));
        services.AddSingleton<IImageFetcher>(sp => new HttpImageFetcher(sp.GetRequiredService<IHttpClientFactory>().CreateClient(Images)));

        return services;
    }

    /// <summary>Retries 429 / 5xx / timeouts with exponential backoff, honouring Retry-After.</summary>
    private static IHttpClientBuilder AddResilience(this IHttpClientBuilder builder, int retries = 3, TimeSpan? delay = null, TimeSpan? total = null)
    {
        builder.AddStandardResilienceHandler(o =>
        {
            o.Retry.MaxRetryAttempts = retries;
            o.Retry.Delay = delay ?? TimeSpan.FromSeconds(2);
            o.Retry.UseJitter = true;
            o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(12);
            o.TotalRequestTimeout.Timeout = total ?? TimeSpan.FromSeconds(60);
            o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
        });
        return builder;
    }
}
