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
    private const string OpenLibrary = "openlibrary";
    private const string Tmdb = "tmdb";
    private const string SpotifyApi = "spotify-api";
    private const string SpotifyAccounts = "spotify-accounts";
    private const string Steam = "steam";
    private const string UpcItemDb = "upcitemdb";

    private static SocketsHttpHandler Pooled() => new() { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };

    /// <summary>Registers the HTTP clients for MusicBrainz, the Cover Art Archive and Discogs.</summary>
    public static IServiceCollection AddRealMetadataClients(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMemoryCache();
        services.Configure<MusicBrainzOptions>(configuration.GetSection(MusicBrainzOptions.SectionName));
        services.Configure<DiscogsOptions>(configuration.GetSection(DiscogsOptions.SectionName));
        services.Configure<TmdbOptions>(configuration.GetSection(TmdbOptions.SectionName));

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

        services.AddHttpClient(OpenLibrary, (sp, http) =>
            {
                http.BaseAddress = new Uri(OpenLibraryClient.BaseUrl);
                // Open Library asks clients to identify themselves, like MusicBrainz.
                http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent.For(sp.GetRequiredService<IOptions<MusicBrainzOptions>>().Value.ContactEmail));
                http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .ConfigurePrimaryHttpMessageHandler(Pooled)
            .AddResilience();

        services.AddHttpClient(Tmdb, (sp, http) =>
            {
                http.BaseAddress = new Uri(TmdbClient.BaseUrl);
                http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent.For(null));
                http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .ConfigurePrimaryHttpMessageHandler(Pooled)
            .AddResilience();

        services.AddHttpClient(UpcItemDb, http =>
            {
                http.BaseAddress = new Uri(UpcItemDbClient.BaseUrl);
                http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent.For(null));
                http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .ConfigurePrimaryHttpMessageHandler(Pooled)
            // The free tier is about 100 lookups a day: one retry at most, never a burst.
            .AddResilience(retries: 1, total: TimeSpan.FromSeconds(30));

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
        services.AddSingleton<IMetadataSource>(sp => new OpenLibraryClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(OpenLibrary), sp.GetRequiredService<IMemoryCache>()));
        services.AddSingleton<IMetadataSource>(sp => new TmdbClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(Tmdb), sp.GetRequiredService<IMemoryCache>(), sp.GetRequiredService<IOptions<TmdbOptions>>()));
        services.AddSingleton<IMetadataSource>(sp => new UpcItemDbClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(UpcItemDb), sp.GetRequiredService<IMemoryCache>()));
        services.AddSingleton<IImageFetcher>(sp => new HttpImageFetcher(sp.GetRequiredService<IHttpClientFactory>().CreateClient(Images)));

        // Spotify and Steam (decision 041). Unconfigured, they report IsConfigured = false and are never called.
        services.Configure<SpotifyOptions>(configuration.GetSection(SpotifyOptions.SectionName));
        services.Configure<SteamOptions>(configuration.GetSection(SteamOptions.SectionName));
        services.AddHttpClient(SpotifyApi, http => http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent.For(null)))
            .ConfigurePrimaryHttpMessageHandler(Pooled)
            .AddResilience();
        // The token endpoint is never retried: a code can be exchanged only once.
        services.AddHttpClient(SpotifyAccounts, http =>
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent.For(null));
                http.Timeout = TimeSpan.FromSeconds(20);
            })
            .ConfigurePrimaryHttpMessageHandler(Pooled);
        services.AddHttpClient(Steam, http =>
            {
                http.BaseAddress = new Uri(SteamClient.BaseUrl);
                http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent.For(null));
            })
            .ConfigurePrimaryHttpMessageHandler(Pooled)
            .AddResilience();
        services.AddSingleton<Core.MediaVault.Streaming.ISpotifyClient>(sp => new SpotifyClient(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(SpotifyApi), sp.GetRequiredService<IHttpClientFactory>().CreateClient(SpotifyAccounts),
            sp.GetRequiredService<IOptions<SpotifyOptions>>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<Core.MediaVault.Streaming.ISteamClient>(sp => new SteamClient(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(Steam), sp.GetRequiredService<IOptions<SteamOptions>>()));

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
