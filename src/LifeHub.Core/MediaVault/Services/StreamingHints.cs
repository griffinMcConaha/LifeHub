using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>An album worth looking for on the shelf: why, in words, and how strongly.</summary>
public sealed record BuyNextHint(string Album, string Artist, int Score, IReadOnlyList<string> Reasons)
{
    /// <summary>What to search for on the Add page.</summary>
    public string Query => $"{StreamingMatch.CleanTitle(Album)} {Artist}";
}

/// <summary>
/// "What to buy next" from Spotify (decision 041): albums you listen to whole, keep in your
/// Spotify library or have in your top tracks, that aren't on the shelf or the wishlist yet.
/// </summary>
public static class StreamingHints
{
    public static IReadOnlyList<BuyNextHint> BuyNext(
        IEnumerable<AlbumListen> listens,
        IEnumerable<SpotifySavedAlbum> saved,
        IEnumerable<SpotifyTopItem> topTracks,
        IEnumerable<Release> ownedOrWished,
        int max = 8)
    {
        ArgumentNullException.ThrowIfNull(listens);
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(topTracks);
        var known = (ownedOrWished ?? throw new ArgumentNullException(nameof(ownedOrWished))).ToList();
        var albums = new Dictionary<string, (string Album, string Artist, int Listens, bool Saved, int TopTracks)>();

        void Add(string album, string artist, int listen = 0, bool isSaved = false, int top = 0)
        {
            var key = StreamingMatch.TitleKey(album) + "|" + Common.TextNormalizer.LooseKey(artist);
            albums.TryGetValue(key, out var a);
            albums[key] = (a.Album ?? album, a.Artist ?? artist, a.Listens + listen, a.Saved || isSaved, a.TopTracks + top);
        }

        foreach (var l in listens.Where(l => l.IsListen)) Add(l.AlbumName, l.ArtistName, listen: 1);
        foreach (var s in saved) Add(s.Name, s.ArtistName, isSaved: true);
        foreach (var t in topTracks.Where(t => t.Kind == SpotifyTopKind.Track && t.AlbumName is not null && t.ArtistName is not null))
            Add(t.AlbumName!, t.ArtistName!, top: 1);

        return albums.Values
            .Where(a => !known.Any(r => StreamingMatch.IsAlbum(r, a.Album, a.Artist)))
            .Select(a =>
            {
                var reasons = new List<string>();
                if (a.Listens > 0) reasons.Add(a.Listens == 1 ? "played through once" : $"played through {a.Listens} times");
                if (a.Saved) reasons.Add("saved on Spotify");
                if (a.TopTracks > 0) reasons.Add(a.TopTracks == 1 ? "a top track" : $"{a.TopTracks} top tracks");
                return new BuyNextHint(a.Album, a.Artist, a.Listens * 3 + (a.Saved ? 2 : 0) + a.TopTracks, reasons);
            })
            // One mention alone (a lone saved album, a single top track) isn't a pattern.
            .Where(h => h.Score >= 3)
            .OrderByDescending(h => h.Score)
            .ThenBy(h => h.Album, StringComparer.CurrentCultureIgnoreCase)
            .Take(max)
            .ToList();
    }
}
