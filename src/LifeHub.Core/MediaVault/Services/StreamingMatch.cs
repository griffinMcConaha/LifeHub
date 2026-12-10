using System.Text.RegularExpressions;
using LifeHub.Core.Common;
using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>
/// Matches what Spotify or Steam calls something to a release on the shelf. Streaming titles
/// carry edition notes the shelf doesn't ("Rumours (Super Deluxe)", "Abbey Road - Remastered 2019"),
/// so those are dropped before comparing loose keys (decision 041).
/// </summary>
public static partial class StreamingMatch
{
    /// <summary>"Blue Hours (Deluxe Edition)" → "Blue Hours". Only edition notes go; "(What's the Story)" stays.</summary>
    public static string CleanTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        var cleaned = EditionInBrackets().Replace(title, "");
        cleaned = EditionAfterDash().Replace(cleaned, "");
        cleaned = TradeMarks().Replace(cleaned, "");
        return cleaned.Trim();
    }

    public static string TitleKey(string title) => TextNormalizer.LooseKey(CleanTitle(title));

    /// <summary>The owned music tile for an album, by title and artist, or null.</summary>
    public static LibraryTile? FindAlbum(IEnumerable<LibraryTile> tiles, string album, string artist)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var titleKey = TitleKey(album);
        var artistKey = TextNormalizer.LooseKey(artist);
        if (titleKey.Length == 0 || artistKey.Length == 0) return null;
        return tiles.FirstOrDefault(t => t.Primary.MediaType == MediaType.Music
            && t.Releases.Any(r => TitleKey(r.Title) == titleKey)
            && t.Releases.Any(r => ArtistMatches(r, artistKey)));
    }

    /// <summary>
    /// The owned game tile for a Steam game, by title, or null. Only a PC copy (or one with no
    /// platform set) counts: playing on Steam isn't playing the Switch cartridge of the same name.
    /// </summary>
    public static LibraryTile? FindGame(IEnumerable<LibraryTile> tiles, string name)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var key = TitleKey(name);
        if (key.Length == 0) return null;
        return tiles.FirstOrDefault(t => t.Primary.MediaType == MediaType.Game
            && t.Releases.Any(r => TitleKey(r.Title) == key && IsPcPlatform(r.Platform)));
    }

    public static bool IsPcPlatform(string? platform) =>
        string.IsNullOrWhiteSpace(platform)
        || PcPlatforms.Any(p => platform.Contains(p, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] PcPlatforms = ["PC", "Steam", "Windows", "Mac", "Linux"];

    /// <summary>True when a release (owned or wished for) is this album.</summary>
    public static bool IsAlbum(Release release, string album, string artist)
    {
        ArgumentNullException.ThrowIfNull(release);
        return release.MediaType == MediaType.Music
            && TitleKey(release.Title) == TitleKey(album)
            && ArtistMatches(release, TextNormalizer.LooseKey(artist));
    }

    private static bool ArtistMatches(Release release, string artistKey)
    {
        var display = TextNormalizer.LooseKey(release.ArtistDisplay);
        return display == artistKey
            || (artistKey.Length >= 4 && display.Contains(artistKey, StringComparison.Ordinal))
            || release.Artists.Any(a => a.Artist is not null && TextNormalizer.LooseKey(a.Artist.Name) == artistKey);
    }

    private const string Edition = @"remaster|deluxe|edition|expanded|anniversary|version|bonus|mono|stereo|reissue|live at|special|collector|platinum|legacy|super";

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*(?:" + Edition + @")[^\)\]]*[\)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex EditionInBrackets();

    [GeneratedRegex(@"\s+[-–—]\s+[^-–—]*(?:" + Edition + @")[^-–—]*$", RegexOptions.IgnoreCase)]
    private static partial Regex EditionAfterDash();

    [GeneratedRegex(@"[™®©]")]
    private static partial Regex TradeMarks();
}
