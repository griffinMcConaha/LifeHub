using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.MediaVault.External.Fakes;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.MediaVault.Seed;
using LifeHub.Infrastructure.MediaVault.External;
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
        services.AddSingleton<SampleData>();

        if (options.UseFakeClients)
        {
            services.AddSingleton<IMusicBrainzClient>(new FakeMusicBrainzClient());
            services.AddSingleton<IDiscogsClient>(new FakeDiscogsClient());
            services.AddSingleton<IImageFetcher, FixtureImageFetcher>();
        }
        else
        {
            services.AddRealMetadataClients(configuration);
        }
        return services;
    }
}
