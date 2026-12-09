using System.Globalization;

namespace LifeHub.Core.MediaVault.Services;

public sealed record RediscoverPick(LibraryTile Tile, string Reason);

public sealed record RediscoverSection(string Key, string Title, string Blurb, IReadOnlyList<RediscoverPick> Picks);

/// <summary>
/// "Rediscover your shelf": music you already own that has gone quiet, grouped into a few
/// plain-language sections. Built from the library and play log on every visit; nothing is stored
/// and nothing leaves the server. Each album appears in at most one section.
/// </summary>
public static class Rediscover
{
    public const int PerSection = 6;
    public const int RecentDays = 30;
    public const int QuietDays = 90;
    public const int LongQuietDays = 365;
    public const int NewlyAddedDays = 14;

    public static IReadOnlyList<RediscoverSection> Build(IReadOnlyList<LibraryTile> tiles, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var music = tiles.Where(t => t.Primary.MediaType == MediaType.Music).ToList();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sections = new List<RediscoverSection>();

        void Add(string key, string title, string blurb, IEnumerable<RediscoverPick> picks)
        {
            // Take stops at PerSection, so only albums actually shown are marked as used.
            var list = picks.Where(p => used.Add(p.Tile.GroupKey)).Take(PerSection).ToList();
            if (list.Count > 0) sections.Add(new RediscoverSection(key, title, blurb, list));
        }

        // 1. Other albums by artists played in the last month.
        var recentArtists = music
            .Where(t => t.Plays.LastPlayedAt is { } last && (now - last).TotalDays <= RecentDays)
            .SelectMany(t => CollectionStatsBuilder.PrimaryArtists(t).Select(a => (Artist: a, Last: t.Plays.LastPlayedAt!.Value)))
            .GroupBy(x => x.Artist, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Max(x => x.Last), StringComparer.OrdinalIgnoreCase);
        var sameArtist = music
            .Where(t => IsQuiet(t, now, QuietDays))
            .Select(t => (Tile: t, Artist: CollectionStatsBuilder.PrimaryArtists(t).FirstOrDefault(recentArtists.ContainsKey)))
            .Where(x => x.Artist is not null)
            .OrderBy(x => x.Tile.Plays.LastPlayedAt ?? DateTime.MinValue)
            .Select(x => new RediscoverPick(x.Tile, $"You played {x.Artist} on {Day(recentArtists[x.Artist!], now)}; " + (x.Tile.Plays.LastPlayedAt is { } l ? $"this album not since {Day(l, now)}" : "this album never")))
            .ToList();
        Add("artists", "More from artists you've been playing", "Albums you own by artists you've played this month, which haven't had a turn themselves lately.", sameArtist);

        // 2. Rated highly, gone quiet for half a year or more.
        var favourites = music
            .Where(t => t.Rating >= 4 && IsQuiet(t, now, 180))
            .OrderByDescending(t => t.Rating).ThenBy(t => t.Plays.LastPlayedAt ?? DateTime.MinValue)
            .Select(t => new RediscoverPick(t, $"Rated {t.Rating} stars, {Since(t, now)}"))
            .ToList();
        Add("favourites", "Favourites gone quiet", "Albums you rated 4 or 5 stars that haven't been played in six months or more.", favourites);

        // 3. Never played (and not just bought).
        var never = music
            .Where(t => t.Plays.Count == 0 && (now - t.LastAddedAt).TotalDays >= NewlyAddedDays)
            .OrderBy(t => t.LastAddedAt)
            .Select(t => new RediscoverPick(t, $"Added {Month(t.LastAddedAt, now)}, never played"))
            .ToList();
        Add("never", "Never played", "Albums that have been on the shelf a while without a single play logged.", never);

        // 4. Over a year since the last play.
        var longQuiet = music
            .Where(t => t.Plays.LastPlayedAt is { } last && (now - last).TotalDays >= LongQuietDays)
            .OrderBy(t => t.Plays.LastPlayedAt)
            .Select(t => new RediscoverPick(t, $"Last played {Day(t.Plays.LastPlayedAt!.Value, now)}"))
            .ToList();
        Add("year", "Not played in over a year", "Albums you've played before, but not in the last twelve months.", longQuiet);

        // 5. The decade (with at least two albums) that has gone longest without a play.
        var decade = music
            .Where(t => t.Primary.Year is not null)
            .GroupBy(t => t.Primary.Year!.Value / 10 * 10)
            .Where(g => g.Count() >= 2)
            .Select(g => (Decade: g.Key, Tiles: g.ToList(), Last: g.Max(t => t.Plays.LastPlayedAt)))
            .Where(x => x.Last is null || (now - x.Last.Value).TotalDays >= QuietDays)
            .OrderBy(x => x.Last ?? DateTime.MinValue).ThenBy(x => x.Decade)
            .FirstOrDefault();
        if (decade.Tiles is not null)
        {
            var name = decade.Decade.ToString(CultureInfo.InvariantCulture) + "s";
            var blurb = decade.Last is { } last
                ? $"Nothing from the {name} has been played since {Day(last, now)}."
                : $"Nothing from the {name} has been played yet.";
            Add("decade", $"Back to the {name}", blurb,
                decade.Tiles
                    .OrderByDescending(t => t.Rating ?? 0).ThenBy(t => t.Primary.Year).ThenBy(t => t.Primary.Title, StringComparer.OrdinalIgnoreCase)
                    .Select(t => new RediscoverPick(t, $"From {t.Primary.Year!.Value.ToString(CultureInfo.InvariantCulture)}, {Since(t, now)}")));
        }

        return sections;
    }

    private static bool IsQuiet(LibraryTile t, DateTime now, int days) =>
        t.Plays.LastPlayedAt is not { } last || (now - last).TotalDays >= days;

    private static string Since(LibraryTile t, DateTime now) =>
        t.Plays.LastPlayedAt is { } last ? $"not played since {Day(last, now)}" : "never played";

    private static string Day(DateTime d, DateTime now) =>
        d.ToString(d.Year == now.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.InvariantCulture);

    private static string Month(DateTime d, DateTime now) =>
        d.ToString(d.Year == now.Year ? "MMMM" : "MMMM yyyy", CultureInfo.InvariantCulture);
}
