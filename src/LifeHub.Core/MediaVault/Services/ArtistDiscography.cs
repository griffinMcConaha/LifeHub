using System.Globalization;
using System.Text;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Lookup;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>An artist whose discography is worth looking up, with the MusicBrainz id when the library has one.</summary>
public sealed record ArtistToLookUp(string Name, Guid? MusicBrainzId, int RecentPlays, int Owned);

public enum ArtistLookupStatus
{
    Found,
    NotFound,
    Failed,
}

/// <summary>One artist's studio albums that are neither owned nor already on the wishlist.</summary>
public sealed record ArtistLookupResult(ArtistToLookUp Artist, ArtistLookupStatus Status, IReadOnlyList<ArtistAlbum> Missing);

/// <summary>
/// "More from your artists": which artists to ask MusicBrainz about, and which of their albums are
/// new to you. Matching is by album group id first, then by a loose title (case, punctuation,
/// "(Remastered)"-style suffixes and a leading "The" ignored), because records imported from
/// Discogs carry Discogs master ids rather than MusicBrainz ones.
/// </summary>
public static class ArtistDiscography
{
    public const int MaxArtists = 6;
    public const int RecentDays = 180;

    public static IReadOnlyList<ArtistToLookUp> ArtistsToLookUp(IReadOnlyList<LibraryTile> tiles, DateTime now, int max = MaxArtists)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        return tiles
            .Where(t => t.Primary.MediaType == MediaType.Music)
            .SelectMany(t => t.Primary.Artists
                .Where(a => a.Role == ArtistRole.Primary && a.Artist is not null)
                .Select(a => (Artist: a.Artist!, Tile: t)))
            .Where(x => x.Artist.Name.Length > 0 && !x.Artist.Name.Equals("Various Artists", StringComparison.OrdinalIgnoreCase))
            .GroupBy(x => x.Artist.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ArtistToLookUp(
                g.First().Artist.Name,
                g.Select(x => x.Artist.MusicBrainzId).FirstOrDefault(id => id is not null),
                g.Sum(x => x.Tile.Releases.SelectMany(r => r.Plays).Count(p => (now - p.PlayedAt).TotalDays <= RecentDays)),
                g.Select(x => x.Tile.GroupKey).Distinct(StringComparer.OrdinalIgnoreCase).Count()))
            .OrderByDescending(a => a.RecentPlays).ThenByDescending(a => a.Owned).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();
    }

    /// <summary>The albums not already in <paramref name="known"/> (owned or wishlisted releases).</summary>
    public static IReadOnlyList<ArtistAlbum> Missing(IEnumerable<ArtistAlbum> albums, IEnumerable<Release> known)
    {
        ArgumentNullException.ThrowIfNull(albums);
        ArgumentNullException.ThrowIfNull(known);
        var list = known.ToList();
        var groups = list.Select(r => r.GroupId).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var titles = list.Select(r => TitleKey(r.Title)).ToHashSet(StringComparer.Ordinal);
        return albums
            .Where(a => !groups.Contains(a.GroupId) && !titles.Contains(TitleKey(a.Title)))
            .DistinctBy(a => TitleKey(a.Title))
            .ToList();
    }

    /// <summary>"The Lantern Choir (2009 Remaster)" → "lantern choir".</summary>
    public static string TitleKey(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        var cut = title.IndexOfAny(['(', '[']);
        var t = (cut > 0 ? title[..cut] : title).ToLower(CultureInfo.InvariantCulture).Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in t)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
        }
        var words = sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count > 1 && words[0] == "the") words.RemoveAt(0);
        return string.Join(' ', words);
    }

    /// <summary>The query the Add page searches with for one album: artist and title.</summary>
    public static string SearchQuery(string artist, ArtistAlbum album)
    {
        ArgumentNullException.ThrowIfNull(album);
        return $"{artist} {album.Title}";
    }
}
