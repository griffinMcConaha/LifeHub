using System.Globalization;
using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

public sealed record PickSuggestion(LibraryTile Tile, string Reason);

/// <summary>
/// Suggests something to play: highly rated music that hasn't been played for the longest
/// time. Games and books are left out: the pick sits next to "Played this". Stable through a day,
/// different tomorrow.
/// </summary>
public static class TonightsPick
{
    private const double NearEqualMargin = 60;

    public static PickSuggestion? Choose(IReadOnlyList<LibraryTile> tiles, DateTime now, IReadOnlySet<string>? exclude = null)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var pool = tiles.Where(t => t.Primary.MediaType == MediaType.Music && (exclude is null || !exclude.Contains(t.GroupKey))).ToList();
        if (pool.Count == 0) return null;

        var daySeed = now.Date.DayOfYear + now.Year * 1000;
        var scored = pool.Select(t => (Tile: t, Score: Score(t, now))).OrderByDescending(x => x.Score).ToList();
        var best = scored[0].Score;
        // Rotate by day among near-equal candidates (same rating, a couple of months apart at most)
        // so the pick isn't always the same record.
        var chosen = scored
            .Where(x => x.Score >= best - NearEqualMargin)
            .Take(3)
            .OrderBy(x => StableHash(x.Tile.GroupKey, daySeed))
            .First().Tile;
        return new PickSuggestion(chosen, ReasonFor(chosen, now));
    }

    private static double Score(LibraryTile tile, DateTime now)
    {
        var rating = tile.Rating ?? 3;
        var last = tile.Plays.LastPlayedAt;
        var daysSince = last is null ? 365 : Math.Min(365, (now - last.Value).TotalDays);
        return rating * 100 + daysSince;
    }

    public static string ReasonFor(LibraryTile tile, DateTime now)
    {
        var parts = new List<string>();
        if (tile.Rating is { } r) parts.Add(r == 1 ? "rated 1 star" : $"rated {r} stars");
        var last = tile.Plays.LastPlayedAt;
        if (last is null)
        {
            parts.Add("never played");
        }
        else
        {
            var format = last.Value.Year == now.Year ? "MMM d" : "MMM d, yyyy";
            parts.Add($"not played since {last.Value.ToString(format, CultureInfo.InvariantCulture)}");
        }
        var text = string.Join(", ", parts);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static int StableHash(string key, int seed)
    {
        unchecked
        {
            var h = seed;
            foreach (var ch in key) h = h * 31 + ch;
            return h & 0x7fffffff;
        }
    }
}
