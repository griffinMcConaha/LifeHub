using LifeHub.Core.Common;
using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>One sitting with one album on Spotify.</summary>
public sealed record AlbumListen(
    string AlbumKey,
    string AlbumName,
    string ArtistName,
    DateTime StartedAt,
    DateTime EndedAt,
    IReadOnlyList<StreamedTrack> Tracks,
    int DistinctTracks,
    bool IsListen);

/// <summary>
/// Turns Spotify's track-by-track history into album listens (decision 041). Tracks of one
/// album less than 30 minutes apart are one sitting. A sitting is a listen when it covers half
/// the album, at least 2 and at most 5 different tracks: one song on shuffle isn't playing the record.
/// </summary>
public static class AlbumListens
{
    public static readonly TimeSpan SittingGap = TimeSpan.FromMinutes(30);

    /// <summary>Different tracks needed for a listen; null for a single, which never counts.</summary>
    public static int? TracksNeeded(int? albumTrackCount) => albumTrackCount switch
    {
        null => 5,
        <= 1 => null,
        { } n => Math.Clamp((int)Math.Ceiling(n / 2.0), 2, 5),
    };

    public static string AlbumKey(StreamedTrack t)
    {
        ArgumentNullException.ThrowIfNull(t);
        return t.SpotifyAlbumId is { Length: > 0 } id
            ? "spotify:" + id
            : StreamingMatch.TitleKey(t.AlbumName) + "|" + TextNormalizer.LooseKey(t.ArtistName);
    }

    /// <summary>Every sitting in the tracks given, oldest first.</summary>
    public static IReadOnlyList<AlbumListen> Sittings(IEnumerable<StreamedTrack> tracks)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        var result = new List<AlbumListen>();
        foreach (var album in tracks.GroupBy(AlbumKey))
        {
            var current = new List<StreamedTrack>();
            foreach (var t in album.OrderBy(t => t.PlayedAt))
            {
                if (current.Count > 0 && t.PlayedAt - current[^1].PlayedAt > SittingGap)
                {
                    result.Add(Build(album.Key, current));
                    current = [];
                }
                current.Add(t);
            }
            if (current.Count > 0) result.Add(Build(album.Key, current));
        }
        return [.. result.OrderBy(s => s.StartedAt)];
    }

    /// <summary>A sitting that might still be going on is judged later, once it's settled.</summary>
    public static bool IsSettled(AlbumListen sitting, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(sitting);
        return nowUtc - sitting.EndedAt > SittingGap;
    }

    private static AlbumListen Build(string key, List<StreamedTrack> tracks)
    {
        var first = tracks[0];
        var distinct = tracks.Select(t => t.SpotifyTrackId).Distinct(StringComparer.Ordinal).Count();
        var needed = TracksNeeded(tracks.Select(t => t.AlbumTrackCount).FirstOrDefault(n => n is not null));
        // Spotify reports when a track ended; the sitting began about one track earlier.
        var started = first.PlayedAt - TimeSpan.FromMilliseconds(Math.Max(0, first.DurationMs));
        return new AlbumListen(key, first.AlbumName, first.ArtistName, started, tracks[^1].PlayedAt, tracks, distinct,
            needed is { } n && distinct >= n);
    }
}
