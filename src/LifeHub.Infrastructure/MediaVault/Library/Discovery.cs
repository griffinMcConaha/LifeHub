using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.MediaVault.Library;

/// <summary>
/// "More from your artists" on the Discover page. Runs only when the owner asks (it calls
/// MusicBrainz, one request a second), one artist after another so the rate limit holds. A
/// failure for one artist is reported against that artist and the rest carry on.
/// </summary>
public sealed class Discovery(IMusicBrainzClient musicBrainz, ILogger<Discovery> logger)
{
    public async Task<IReadOnlyList<ArtistLookupResult>> MoreFromArtistsAsync(LibrarySnapshot snapshot, DateTime now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var known = snapshot.Tiles.SelectMany(t => t.Releases).Concat(snapshot.Wishlist).ToList();
        var results = new List<ArtistLookupResult>();
        foreach (var artist in ArtistDiscography.ArtistsToLookUp(snapshot.Tiles, now))
        {
            try
            {
                var albums = await musicBrainz.GetArtistAlbumsAsync(artist.Name, artist.MusicBrainzId, cancellationToken);
                results.Add(albums is null
                    ? new ArtistLookupResult(artist, ArtistLookupStatus.NotFound, [])
                    : new ArtistLookupResult(artist, ArtistLookupStatus.Found, ArtistDiscography.Missing(albums, known)));
            }
            catch (HttpRequestException ex)
            {
                logger.LogWarning(ex, "MusicBrainz discography lookup failed for one artist");
                results.Add(new ArtistLookupResult(artist, ArtistLookupStatus.Failed, []));
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                results.Add(new ArtistLookupResult(artist, ArtistLookupStatus.Failed, []));
            }
        }
        return results;
    }
}
