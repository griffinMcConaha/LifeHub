using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>One library tile: an album group with every owned pressing and copy in it.</summary>
public sealed record LibraryTile(string GroupKey, Release Primary, IReadOnlyList<Release> Releases)
{
    public int CopyCount => Releases.Sum(r => r.Copies.Count);
    /// <summary>Discs in the primary pressing, for the "2LP" badge.</summary>
    public int MediumCount => Math.Max(1, Primary.Media.Count);
    public bool NeedsGrading => Releases.SelectMany(r => r.Copies).Any(c => c.NeedsGrading);
    public DateTime LastAddedAt => Releases.SelectMany(r => r.Copies).Select(c => c.AddedAt).DefaultIfEmpty(Primary.CreatedAt).Max();
    public int? Rating => Releases.SelectMany(r => r.Copies).Max(c => c.Rating);
    public PlayStats Plays => PlayStats.Of(Releases.SelectMany(r => r.Plays));
    public IEnumerable<string> Genres => Releases.SelectMany(r => r.Genres).Select(g => g.Genre?.Name).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<string> Shelves => Releases.SelectMany(r => r.Copies).Select(c => c.Shelf).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>"2LP", "3LP", "2CD"; null for single-disc releases.</summary>
    public string? MultiDiscBadge => MediumCount < 2 ? null : Primary.Format switch
    {
        ReleaseFormat.Vinyl => $"{MediumCount}LP",
        ReleaseFormat.CD => $"{MediumCount}CD",
        _ => $"{MediumCount} discs",
    };

    public string? CopiesBadge => CopyCount > 1 ? $"{CopyCount} copies" : null;
}

public static class LibraryTiles
{
    /// <summary>Groups owned releases into tiles. Releases with no copies (wishlist-only) are left out.</summary>
    public static IReadOnlyList<LibraryTile> Build(IEnumerable<Release> releases)
    {
        ArgumentNullException.ThrowIfNull(releases);
        return releases
            .Where(r => r.Copies.Count > 0)
            .GroupBy(r => r.GroupKey, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var ordered = g.OrderBy(r => r.Copies.Min(c => c.AddedAt)).ThenBy(r => r.Id).ToList();
                // The tile shows the first pressing that has a cover.
                var primary = ordered.FirstOrDefault(r => r.CoverPath is not null) ?? ordered[0];
                return new LibraryTile(g.Key, primary, ordered);
            })
            .ToList();
    }

    /// <summary>
    /// "More by this artist": other owned albums sharing any credited artist with the given
    /// releases. Computed from the library on demand, never stored.
    /// </summary>
    public static IReadOnlyList<LibraryTile> MoreBy(IEnumerable<LibraryTile> tiles, IEnumerable<Release> releases, string excludeGroupKey)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        ArgumentNullException.ThrowIfNull(releases);
        var artistIds = releases.SelectMany(r => r.Artists).Select(a => a.ArtistId).Where(id => id != 0).ToHashSet();
        if (artistIds.Count == 0) return [];
        return tiles
            .Where(t => !string.Equals(t.GroupKey, excludeGroupKey, StringComparison.OrdinalIgnoreCase))
            .Where(t => t.Releases.SelectMany(r => r.Artists).Any(a => artistIds.Contains(a.ArtistId)))
            .OrderBy(t => t.Primary.Year ?? int.MaxValue).ThenBy(t => t.Primary.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
