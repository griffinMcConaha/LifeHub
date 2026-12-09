using System.Globalization;
using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

public sealed record CountRow(string Label, int Count);

public sealed record PlayedTile(LibraryTile Tile, int Plays);

public sealed record ArtistPlays(string Name, int Plays, int Albums);

public sealed record MonthPlays(int Year, int Month, int Plays)
{
    public string Label => new DateTime(Year, Month, 1).ToString("MMMM yyyy", CultureInfo.InvariantCulture);
}

/// <summary>
/// The MediaVault Stats page, counted from the library on every visit (nothing here is stored).
/// Counts are per title (library tile) unless they say copies.
/// </summary>
public sealed record CollectionStats(
    int Albums,
    int Copies,
    int PlayedAlbums,
    int TotalPlays,
    int PlaysThisYear,
    IReadOnlyList<CountRow> ByFormat,
    IReadOnlyList<CountRow> ByDecade,
    IReadOnlyList<CountRow> TopGenres,
    IReadOnlyList<CountRow> TopLabels,
    IReadOnlyList<PlayedTile> MostPlayed,
    IReadOnlyList<ArtistPlays> TopArtists,
    IReadOnlyList<MonthPlays> LastTwelveMonths,
    decimal Spent,
    int PricedCopies,
    LibraryTile? Oldest,
    LibraryTile? Newest)
{
    public bool IsEmpty => Albums == 0;
}

public static class CollectionStatsBuilder
{
    public const int TopCount = 5;

    public static CollectionStats Build(IReadOnlyList<LibraryTile> tiles, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var copies = tiles.SelectMany(t => t.Releases).SelectMany(r => r.Copies).ToList();
        var plays = tiles.SelectMany(t => t.Releases).SelectMany(r => r.Plays).ToList();

        var byFormat = tiles
            .GroupBy(t => FormatLabel(t.Primary))
            .Select(g => new CountRow(g.Key, g.Count()))
            .OrderByDescending(r => r.Count).ThenBy(r => r.Label, StringComparer.Ordinal)
            .ToList();

        var byDecade = tiles
            .Where(t => t.Primary.Year is not null)
            .GroupBy(t => t.Primary.Year!.Value / 10 * 10)
            .OrderBy(g => g.Key)
            .Select(g => new CountRow(g.Key.ToString(CultureInfo.InvariantCulture) + "s", g.Count()))
            .ToList();

        var genres = Top(tiles.SelectMany(t => t.Genres));
        var labels = Top(tiles.Select(t => t.Primary.LabelName).OfType<string>().Where(l => l.Length > 0));

        var mostPlayed = tiles
            .Select(t => new PlayedTile(t, t.Plays.Count))
            .Where(p => p.Plays > 0)
            .OrderByDescending(p => p.Plays).ThenBy(p => p.Tile.Primary.Title, StringComparer.OrdinalIgnoreCase)
            .Take(TopCount)
            .ToList();

        var artists = tiles
            .SelectMany(t => PrimaryArtists(t).Select(a => (Artist: a, Tile: t)))
            .GroupBy(x => x.Artist, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ArtistPlays(g.First().Artist, g.Sum(x => x.Tile.Plays.Count), g.Count()))
            .Where(a => a.Plays > 0)
            .OrderByDescending(a => a.Plays).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Take(TopCount)
            .ToList();

        var months = new List<MonthPlays>();
        var start = new DateTime(now.Year, now.Month, 1).AddMonths(-11);
        for (var i = 0; i < 12; i++)
        {
            var m = start.AddMonths(i);
            months.Add(new MonthPlays(m.Year, m.Month, plays.Count(p => p.PlayedAt.Year == m.Year && p.PlayedAt.Month == m.Month)));
        }

        var priced = copies.Where(c => c.PricePaid is not null).ToList();
        var dated = tiles.Where(t => t.Primary.Year is not null).ToList();

        return new CollectionStats(
            Albums: tiles.Count,
            Copies: copies.Count,
            PlayedAlbums: tiles.Count(t => t.Plays.Count > 0),
            TotalPlays: plays.Count,
            PlaysThisYear: plays.Count(p => p.PlayedAt.Year == now.Year),
            ByFormat: byFormat,
            ByDecade: byDecade,
            TopGenres: genres,
            TopLabels: labels,
            MostPlayed: mostPlayed,
            TopArtists: artists,
            LastTwelveMonths: months,
            Spent: priced.Sum(c => c.PricePaid!.Value),
            PricedCopies: priced.Count,
            Oldest: dated.OrderBy(t => t.Primary.Year).ThenBy(t => t.Primary.Title, StringComparer.OrdinalIgnoreCase).FirstOrDefault(),
            Newest: dated.OrderByDescending(t => t.Primary.Year).ThenBy(t => t.Primary.Title, StringComparer.OrdinalIgnoreCase).FirstOrDefault());
    }

    /// <summary>The credited primary artists (or authors, developers) of an album, by name.</summary>
    public static IEnumerable<string> PrimaryArtists(LibraryTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        return tile.Primary.Artists
            .Where(a => a.Role is ArtistRole.Primary or ArtistRole.Author or ArtistRole.Developer)
            .Select(a => a.Artist?.Name)
            .OfType<string>()
            .Where(n => n.Length > 0 && !n.Equals("Various Artists", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    public static string FormatLabel(Release release)
    {
        ArgumentNullException.ThrowIfNull(release);
        return release.MediaType switch
        {
            MediaType.Game => "Games",
            MediaType.Book => "Books",
            MediaType.Movie => "Films and TV",
            _ => release.Format switch
            {
                ReleaseFormat.Vinyl => "Vinyl",
                ReleaseFormat.CD => "CD",
                ReleaseFormat.Cassette => "Cassette",
                _ => "Other music",
            },
        };
    }

    /// <summary>"85 titles on 92 copies. 31 of them have been played, 140 plays in all, 52 in 2026."</summary>
    public static string Headline(CollectionStats s, int year)
    {
        ArgumentNullException.ThrowIfNull(s);
        var albums = Plural(s.Albums, "title");
        var head = s.Copies == s.Albums ? $"{albums}." : $"{albums} on {Plural(s.Copies, "copy", "copies")}.";
        if (s.TotalPlays == 0) return head + " No plays logged yet.";
        var played = s.PlayedAlbums == s.Albums ? "Every one has been played" : $"{s.PlayedAlbums} of them have been played";
        return $"{head} {played}, {Plural(s.TotalPlays, "play")} in all, {s.PlaysThisYear} in {year.ToString(CultureInfo.InvariantCulture)}.";
    }

    private static List<CountRow> Top(IEnumerable<string> values) =>
        values
            .GroupBy(v => v.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new CountRow(g.First().Trim(), g.Count()))
            .OrderByDescending(r => r.Count).ThenBy(r => r.Label, StringComparer.OrdinalIgnoreCase)
            .Take(TopCount)
            .ToList();

    private static string Plural(int n, string one, string? many = null) =>
        $"{n.ToString(CultureInfo.InvariantCulture)} {(n == 1 ? one : many ?? one + "s")}";
}
