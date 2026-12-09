using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Infrastructure.MediaVault.External;

public static class RealClients
{
    /// <summary>Registers the HTTP clients for MusicBrainz, the Cover Art Archive and Discogs.</summary>
    public static IServiceCollection AddRealMetadataClients(this IServiceCollection services, IConfiguration configuration)
    {
        // Wired in the "real clients" step; until then the fakes keep the app usable offline.
        throw new NotSupportedException("Real metadata clients are not wired yet. Set LifeHub:ExternalClients to Fake.");
    }
}
