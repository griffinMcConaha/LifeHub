using System.Globalization;
using System.Text.RegularExpressions;
using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>One copy in its place on a shelf.</summary>
public sealed record ShelfEntry(int CopyId, string Title, string Artist, string SortArtist, int? Year, ReleaseFormat Format, MediaType MediaType, string? CatalogNumber, string GroupKey, string? LentTo = null);

/// <summary>A shelf, its copies in order, and the letters it runs from and to (for a divider).</summary>
public sealed record ShelfGroup(string? Name, IReadOnlyList<ShelfEntry> Entries)
{
    /// <summary>Null for copies with no shelf set.</summary>
    public bool IsUnshelved => Name is null;
    public string Label => Name ?? "Not on a shelf";
    public string FirstLetter => Entries.Count == 0 ? "" : ShelfMap.Letter(Entries[0].SortArtist);
    public string LastLetter => Entries.Count == 0 ? "" : ShelfMap.Letter(Entries[^1].SortArtist);
    public string Range => FirstLetter == LastLetter ? FirstLetter : $"{FirstLetter}–{LastLetter}";
}

/// <summary>
/// The printable shelf map (decision 045): every copy grouped by its Shelf, shelves in natural
/// order ("Shelf 2" before "Shelf 10"), copies by artist sort name, then year, then title, the
/// way records are usually filed. Copies with no shelf come last, so they can be given one.
/// </summary>
public static partial class ShelfMap
{
    public static IReadOnlyList<ShelfGroup> Build(IEnumerable<Release> releases)
    {
        ArgumentNullException.ThrowIfNull(releases);
        var entries = releases
            .SelectMany(r => r.Copies.Select(c => (Copy: c, Entry: Entry(r, c))))
            .ToList();
        return entries
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Copy.Shelf) ? null : x.Copy.Shelf.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(g => g.Key is null ? 1 : 0)
            .ThenBy(g => NaturalKey(g.Key ?? ""), StringComparer.Ordinal)
            .Select(g => new ShelfGroup(g.Key, [.. g.Select(x => x.Entry).OrderBy(e => e, Filing)]))
            .ToList();
    }

    /// <summary>The order records are filed in on a shelf.</summary>
    public static readonly IComparer<ShelfEntry> Filing = Comparer<ShelfEntry>.Create((a, b) =>
    {
        var c = string.Compare(a.SortArtist, b.SortArtist, CultureInfo.CurrentCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
        if (c != 0) return c;
        c = (a.Year ?? int.MaxValue).CompareTo(b.Year ?? int.MaxValue);
        return c != 0 ? c : string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
    });

    /// <summary>A divider letter: A–Z, or # for anything else.</summary>
    public static string Letter(string sortArtist)
    {
        var first = sortArtist.Normalize(System.Text.NormalizationForm.FormD).FirstOrDefault(char.IsLetterOrDigit);
        return char.IsAsciiLetter(first) ? char.ToUpperInvariant(first).ToString() : "#";
    }

    private static ShelfEntry Entry(Release r, Copy c)
    {
        var primary = r.Artists
            .Where(a => a.Role is ArtistRole.Primary or ArtistRole.Author or ArtistRole.Developer)
            .OrderBy(a => a.Order)
            .Select(a => a.Artist)
            .FirstOrDefault(a => a is not null);
        var sort = primary is null ? r.Title : string.IsNullOrWhiteSpace(primary.SortName) ? primary.Name : primary.SortName;
        return new ShelfEntry(c.Id, r.Title, r.ArtistDisplay, sort, r.Year, r.Format, r.MediaType, r.CatalogNumber, r.GroupKey, c.CurrentLoan?.Borrower);
    }

    /// <summary>Pads each run of digits so "Shelf 2" sorts before "Shelf 10".</summary>
    private static string NaturalKey(string name) =>
        Digits().Replace(name.ToUpperInvariant(), m => m.Value.PadLeft(10, '0'));

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}
