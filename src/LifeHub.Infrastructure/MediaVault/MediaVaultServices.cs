using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.MediaVault.External.Fakes;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.MediaVault.Seed;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Infrastructure.MediaVault.Lookup;
using LifeHub.Infrastructure.MediaVault.Photos;
using LifeHub.Infrastructure.MediaVault.PriceWatch;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Infrastructure.MediaVault.Storage;
using LifeHub.Infrastructure.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Infrastructure.MediaVault;

public static class MediaVaultServices
{
    public static IServiceCollection AddMediaVault(this IServiceCollection services, IConfiguration configuration, LifeHubOptions options)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IMediaStorage, FileMediaStorage>();
        services.AddSingleton<LibraryWriter>();
        services.AddSingleton<LibraryQueries>();
        services.AddSingleton<LibraryEditor>();
        services.AddSingleton<LoanService>();
        services.AddSingleton<CollectionTagService>();
        services.AddSingleton<SampleData>();
        services.AddSingleton<MatchQueue>();
        services.AddSingleton<LookupCoordinator>();
        services.AddSingleton<Bulk.DiscogsImporter>();
        services.AddSingleton<Bulk.ListImporter>();
        services.AddSingleton<Bulk.ShelfSessions>();
        services.AddSingleton<Discogs.DiscogsSync>();
        services.AddSingleton<CoverRepair>();
        services.AddSingleton<CoverUpgrade>();
        services.AddSingleton<Discovery>();
        services.AddSingleton<Streaming.SpotifyAccount>();
        services.AddSingleton<Streaming.StreamingSync>();
        services.AddSingleton<Streaming.StreamingQueries>();
        services.AddMemoryCache();
        services.AddSingleton<Streaming.BuyNextPrices>();
        services.AddPriceWatch(configuration, options);
        // Spotify every 30 minutes, Steam every 3 hours, against the fakes too (the demo shows them).
        services.AddHostedService<Streaming.StreamingSyncService>();
        // Snap to add: barcodes are decoded on the device; a local vision model (optional) reads the rest.
        services.Configure<PhotoReaderOptions>(configuration.GetSection(PhotoReaderOptions.SectionName));
        services.AddHttpClient(OllamaPhotoReader.ClientName, http => http.Timeout = TimeSpan.FromMinutes(16));
        services.AddSingleton<OllamaPhotoReader>();
        services.AddSingleton<PhotoLookup>();
        services.AddSingleton<MatchPhotoSignal>();
        services.AddSingleton<MatchPhotoReader>();
        services.AddHostedService<MatchPhotoReadingService>();
        // Every metadata client is also an IMetadataSource for the coordinator.
        services.AddSingleton<IMetadataSource>(sp => sp.GetRequiredService<IMusicBrainzClient>());
        services.AddSingleton<IMetadataSource>(sp => sp.GetRequiredService<IDiscogsClient>());

        if (options.UseFakeClients)
        {
            services.AddSingleton<IMusicBrainzClient>(new FakeMusicBrainzClient());
            services.AddSingleton<IDiscogsClient>(new FakeDiscogsClient());
            services.AddSingleton<IImageFetcher, FixtureImageFetcher>();
            services.AddSingleton<Core.MediaVault.Streaming.ISpotifyClient, FakeSpotifyClient>();
            services.AddSingleton<Core.MediaVault.Streaming.ISteamClient, FakeSteamClient>();
            // The demo and tests never call a model.
            services.AddSingleton<IRecordPhotoReader>(new FakeRecordPhotoReader());
        }
        else
        {
            services.AddRealMetadataClients(configuration);
            services.AddSingleton<IRecordPhotoReader>(sp => sp.GetRequiredService<OllamaPhotoReader>());
            // Price check every 6 hours, only against the real Discogs (samples carry their own prices).
            services.AddHostedService<Discogs.PriceRefreshService>();
            services.AddHostedService<CoverRepairService>();
        }
        return services;
    }
}
