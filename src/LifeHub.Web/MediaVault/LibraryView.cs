using System.Globalization;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Web.MediaVault;

public enum LibraryTab { All, Music, Games, Books, Movies, Wishlist }
public enum LibraryGrouping { Format, Genre, Decade, Shelf, None }
public enum LibrarySort { Recent, Artist, Year, Rating }
public enum ChipKind { Format, Genre, Platform, NeedsGrading }

public sealed record Chip(ChipKind Kind, string Value, string Label, int Count)
{
    public string Key => $"{Kind}:{Value}";
}

public sealed record TileSection(string Title, IReadOnlyList<LibraryTile> Tiles)
{
    /// <summary>Tiles in the whole section; more than <see cref="Tiles"/> holds when only the first page is shown.</summary>
    public int Total { get; init; } = Tiles.Count;
}

/// <summary>
/// The library's filter/group/sort state and the pure functions that apply it. Kept out of the
/// Razor component so it can be unit tested.
/// </summary>
public sealed class LibraryView
{
    public LibraryTab Tab { get; set; } = LibraryTab.All;
    public LibraryGrouping Grouping { get; set; } = LibraryGrouping.Format;
    public LibrarySort Sort { get; set; } = LibrarySort.Recent;
    public HashSet<string> SelectedChips { get; } = new(StringComparer.Ordinal);

    public static string TabLabel(LibraryTab tab) => tab switch
    {
        LibraryTab.Movies => "Movies & TV",
        _ => tab.ToString(),
    };

    public static MediaType? MediaTypeFor(LibraryTab tab) => tab switch
    {
        LibraryTab.Music => MediaType.Music,
        LibraryTab.Games => MediaType.Game,
        LibraryTab.Books => MediaType.Book,
        LibraryTab.Movies => MediaType.Movie,
        _ => null,
    };

    public static int CountFor(LibraryTab tab, IReadOnlyList<LibraryTile> tiles, int wishlistCount) => tab switch
    {
        LibraryTab.All => tiles.Count,
        LibraryTab.Wishlist => wishlistCount,
        _ => tiles.Count(t => t.Primary.MediaType == MediaTypeFor(tab)),
    };

    public IEnumerable<LibraryTile> InTab(IEnumerable<LibraryTile> tiles)
    {
        var type = MediaTypeFor(Tab);
        return type is null ? tiles : tiles.Where(t => t.Primary.MediaType == type);
    }

    /// <summary>Chips built from the data in the current tab: format + genre for music, platform + genre for games.</summary>
    public IReadOnlyList<Chip> ChipsFor(IReadOnlyList<LibraryTile> tiles)
    {
        var inTab = InTab(tiles).ToList();
        var chips = new List<Chip>();
        var ungraded = inTab.Count(t => t.NeedsGrading);
        // "All" stays quiet: tabs already split by kind, so only the to-do filter is offered there.
        if (Tab == LibraryTab.All)
        {
            if (ungraded > 0) chips.Add(new Chip(ChipKind.NeedsGrading, "", "Needs grading", ungraded));
            return chips;
        }
        if (Tab == LibraryTab.Music)
        {
            chips.AddRange(inTab.Where(t => t.Primary.MediaType == MediaType.Music)
                .GroupBy(t => t.Primary.Format).OrderBy(g => FormatOrder(g.Key))
                .Select(g => new Chip(ChipKind.Format, g.Key.ToString(), FormatLabel(g.Key), g.Count())));
        }
        if (Tab == LibraryTab.Games)
        {
            chips.AddRange(inTab.Where(t => t.Primary.Platform is not null).GroupBy(t => t.Primary.Platform!)
                .OrderBy(g => g.Key).Select(g => new Chip(ChipKind.Platform, g.Key, g.Key, g.Count())));
        }
        chips.AddRange(inTab.SelectMany(t => t.Genres.Select(g => (Genre: g, Tile: t)))
            .GroupBy(x => x.Genre, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => new Chip(ChipKind.Genre, g.Key, g.Key, g.Count())));
        if (ungraded > 0) chips.Add(new Chip(ChipKind.NeedsGrading, "", "Needs grading", ungraded));
        return chips;
    }

    public void Toggle(Chip chip)
    {
        if (!SelectedChips.Remove(chip.Key)) SelectedChips.Add(chip.Key);
    }

    /// <summary>Chips of one kind are alternatives (OR); different kinds narrow each other (AND).</summary>
    public IEnumerable<LibraryTile> Filter(IEnumerable<LibraryTile> tiles)
    {
        var selected = SelectedChips.Select(k => k.Split(':', 2)).Select(p => (Kind: Enum.Parse<ChipKind>(p[0]), Value: p[1])).ToList();
        var result = InTab(tiles);
        foreach (var kind in selected.GroupBy(s => s.Kind))
        {
            var values = kind.Select(k => k.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
            result = kind.Key switch
            {
                ChipKind.Format => result.Where(t => values.Contains(t.Primary.Format.ToString())),
                ChipKind.Platform => result.Where(t => t.Primary.Platform is not null && values.Contains(t.Primary.Platform)),
                ChipKind.Genre => result.Where(t => t.Genres.Any(values.Contains)),
                ChipKind.NeedsGrading => result.Where(t => t.NeedsGrading),
                _ => result,
            };
        }
        return result;
    }

    public IEnumerable<LibraryTile> Sorted(IEnumerable<LibraryTile> tiles) => Sort switch
    {
        LibrarySort.Artist => tiles.OrderBy(t => SortArtist(t.Primary), StringComparer.OrdinalIgnoreCase).ThenBy(t => t.Primary.Year),
        LibrarySort.Year => tiles.OrderBy(t => t.Primary.Year ?? int.MaxValue).ThenBy(t => SortArtist(t.Primary), StringComparer.OrdinalIgnoreCase),
        LibrarySort.Rating => tiles.OrderByDescending(t => t.Rating ?? 0).ThenBy(t => SortArtist(t.Primary), StringComparer.OrdinalIgnoreCase),
        _ => tiles.OrderByDescending(t => t.LastAddedAt),
    };

    public IReadOnlyList<TileSection> Sections(IReadOnlyList<LibraryTile> tiles)
    {
        var sorted = Sorted(Filter(tiles)).ToList();
        if (Grouping == LibraryGrouping.None) return sorted.Count == 0 ? [] : [new TileSection("", sorted)];
        return sorted
            .GroupBy(GroupKeyOf)
            .OrderBy(g => g.Key.Order).ThenBy(g => g.Key.Title, StringComparer.OrdinalIgnoreCase)
            .Select(g => new TileSection(g.Key.Title, g.ToList()))
            .ToList();
    }

    /// <summary>How many tiles the library shows at first, and how many more each "Show more" adds.</summary>
    public const int PageSize = 120;

    /// <summary>
    /// The first <paramref name="limit"/> tiles across the sections, in order, so the page sends the
    /// browser only what's on screen. Sections keep their full count for the heading; sections past
    /// the limit are left out until more is shown.
    /// </summary>
    public static IReadOnlyList<TileSection> FirstPage(IReadOnlyList<TileSection> sections, int limit)
    {
        ArgumentNullException.ThrowIfNull(sections);
        var page = new List<TileSection>();
        var left = Math.Max(0, limit);
        foreach (var section in sections)
        {
            if (left == 0) break;
            page.Add(section.Tiles.Count <= left ? section : section with { Tiles = [.. section.Tiles.Take(left)], Total = section.Total });
            left -= Math.Min(left, section.Tiles.Count);
        }
        return page;
    }

    private (int Order, string Title) GroupKeyOf(LibraryTile t) => Grouping switch
    {
        LibraryGrouping.Format => (FormatOrder(t.Primary.Format), FormatSectionLabel(t.Primary)),
        LibraryGrouping.Genre => (t.Genres.Any() ? 0 : 1, t.Genres.FirstOrDefault() ?? "No genre"),
        LibraryGrouping.Decade => t.Primary.Year is { } y ? (-(y / 10 * 10), string.Create(CultureInfo.InvariantCulture, $"{y / 10 * 10}s")) : (1, "Unknown year"),
        LibraryGrouping.Shelf => t.Shelves.FirstOrDefault() is { } s ? (0, s) : (1, "No shelf"),
        _ => (0, ""),
    };

    /// <summary>Vinyl, CDs, Games, Books, then everything else.</summary>
    public static int FormatOrder(ReleaseFormat f) => f switch
    {
        ReleaseFormat.Vinyl => 0,
        ReleaseFormat.CD => 1,
        ReleaseFormat.Cartridge or ReleaseFormat.Disc => 2,
        ReleaseFormat.Hardcover or ReleaseFormat.Paperback => 3,
        ReleaseFormat.Cassette => 4,
        _ => 5,
    };

    private static string FormatSectionLabel(Release r) => r.Format switch
    {
        ReleaseFormat.Vinyl => "Vinyl",
        ReleaseFormat.CD => "CDs",
        ReleaseFormat.Cartridge or ReleaseFormat.Disc when r.MediaType == MediaType.Game => "Games",
        ReleaseFormat.Hardcover or ReleaseFormat.Paperback => "Books",
        ReleaseFormat.Disc when r.MediaType == MediaType.Movie => "Movies & TV",
        ReleaseFormat.Cassette => "Cassettes",
        _ => "Other",
    };

    public static string FormatLabel(ReleaseFormat f) => f switch
    {
        ReleaseFormat.CD => "CD",
        _ => f.ToString(),
    };

    public static string SortArtist(Release r) =>
        r.Artists.OrderBy(a => a.Order).Select(a => a.Artist?.SortName).FirstOrDefault() ?? r.Title;
}
