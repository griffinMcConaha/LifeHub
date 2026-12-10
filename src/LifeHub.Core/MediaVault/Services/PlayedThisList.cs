using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>
/// Orders the "What's on the turntable?" list: tonight's pick first, then what was played most
/// recently (you're most likely spinning one of those again), then the rest by title.
/// A search narrows by title or artist instead.
/// </summary>
public static class PlayedThisList
{
    public static IReadOnlyList<LibraryTile> Order(IEnumerable<LibraryTile> tiles, string? pickGroupKey, string? query, int limit = 8, MediaType kind = MediaType.Music)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var music = tiles.Where(t => t.Primary.MediaType == kind).ToList();
        var q = query?.Trim();
        if (!string.IsNullOrEmpty(q))
        {
            return music
                .Where(t => t.Primary.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                    || t.Primary.ArtistDisplay.Contains(q, StringComparison.CurrentCultureIgnoreCase))
                .OrderBy(t => t.Primary.Title.StartsWith(q, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1)
                .ThenBy(t => t.Primary.Title, StringComparer.CurrentCultureIgnoreCase)
                .Take(limit)
                .ToList();
        }
        return music
            .OrderBy(t => t.GroupKey == pickGroupKey ? 0 : 1)
            .ThenByDescending(t => t.Plays.LastPlayedAt ?? DateTime.MinValue)
            .ThenBy(t => t.Primary.Title, StringComparer.CurrentCultureIgnoreCase)
            .Take(limit)
            .ToList();
    }
}
