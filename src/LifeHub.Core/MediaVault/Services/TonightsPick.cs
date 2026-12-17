using System.Globalization;
using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

public sealed record PickSuggestion(LibraryTile Tile, string Reason);

/// <summary>
/// Suggests something to play: highly rated music that hasn't been played for a while. Games and
/// books are left out: the pick sits next to "Played this". Stable through a day, and a different
/// record each day whenever there is more than one to choose from: the best few take turns, in a
/// new order each round. See docs/decisions.md (065).
/// </summary>
public static class TonightsPick
{
    /// <summary>How many of the best-scoring records take turns as the pick.</summary>
    public const int PoolSize = 7;

    /// <summary>A record played this recently is only suggested when there's nothing else.</summary>
    public const int RestDays = 14;

    public static PickSuggestion? Choose(IReadOnlyList<LibraryTile> tiles, DateTime now, IReadOnlySet<string>? exclude = null)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var chosen = Rotation(tiles, now, exclude) is { Count: > 0 } order ? order[Slot(now, order.Count)] : null;
        return chosen is null ? null : new PickSuggestion(chosen, ReasonFor(chosen, now));
    }

    /// <summary>
    /// The pool in the order it takes turns this round. A round lasts as many days as the pool has
    /// records, so each one is the pick once a round, and each round is shuffled anew. If a new
    /// round would start with the record that ended the last one, the first two swap places, so
    /// the pick is never the same two days running when there is another to suggest.
    /// </summary>
    private static List<LibraryTile> Rotation(IReadOnlyList<LibraryTile> tiles, DateTime now, IReadOnlySet<string>? exclude, bool checkLastRound = true)
    {
        var eligible = Eligible(tiles, now, exclude);
        if (eligible.Count == 0) return [];
        var size = Math.Min(PoolSize, eligible.Count);
        // Two records simply alternate; reshuffling them each round could put one on two days running.
        var round = size <= 2 ? 0 : Day(now) / size;
        var order = eligible
            .Select(t => (Tile: t, Score: Score(t, now)))
            .OrderByDescending(x => x.Score)
            .ThenBy(x => RoundHash(x.Tile.GroupKey, round))
            .ThenBy(x => x.Tile.GroupKey, StringComparer.Ordinal)
            .Take(size)
            .Select(x => x.Tile)
            .OrderBy(t => RoundHash(t.GroupKey, round))
            .ThenBy(t => t.GroupKey, StringComparer.Ordinal)
            .ToList();

        if (checkLastRound && size > 2)
        {
            // The day before this round began. Its slot is the last of its round (2 or more), which
            // the swap below never touches, so it doesn't need checking itself.
            var lastDay = now.AddDays(-Slot(now, size) - 1);
            var last = Rotation(tiles, lastDay, exclude, checkLastRound: false) is { Count: > 0 } before
                ? before[Slot(lastDay, before.Count)].GroupKey
                : null;
            if (string.Equals(order[0].GroupKey, last, StringComparison.OrdinalIgnoreCase))
            {
                (order[0], order[1]) = (order[1], order[0]);
            }
        }
        return order;
    }

    /// <summary>
    /// Music that could be the pick. Records rated 3 stars or more (or not rated) that haven't been
    /// played in the last <see cref="RestDays"/> days, or all music when there are none of those.
    /// </summary>
    private static List<LibraryTile> Eligible(IReadOnlyList<LibraryTile> tiles, DateTime now, IReadOnlySet<string>? exclude)
    {
        var music = tiles
            .Where(t => t.Primary.MediaType == MediaType.Music && (exclude is null || !exclude.Contains(t.GroupKey)))
            .ToList();
        var rested = music.Where(t => (t.Rating ?? 3) >= 3 && (t.Plays.LastPlayedAt is not { } last || (now - last).TotalDays >= RestDays)).ToList();
        return rested.Count > 0 ? rested : music;
    }

    private static int Day(DateTime now) => DateOnly.FromDateTime(now).DayNumber;

    private static int Slot(DateTime now, int size) => Day(now) % size;

    private static double Score(LibraryTile tile, DateTime now)
    {
        var rating = tile.Rating ?? 3;
        var last = tile.Plays.LastPlayedAt;
        var daysSince = last is null ? 365 : Math.Clamp((now - last.Value).TotalDays, 0, 365);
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

    /// <summary>
    /// A well-mixed hash of the record and the round (FNV-1a, then a 64-bit finalizer). The same on
    /// every run and server, unlike string.GetHashCode. The old daily hash added the same amount to
    /// every record each day, so records with similar keys ("discogs-master:1234561" and "...62")
    /// kept the same order and the same one won nearly every day.
    /// </summary>
    internal static ulong RoundHash(string key, int round)
    {
        unchecked
        {
            var h = 14695981039346656037UL;
            foreach (var ch in key.ToLowerInvariant())
            {
                h ^= ch;
                h *= 1099511628211UL;
            }
            h ^= (uint)round;
            h *= 1099511628211UL;
            // Finalizer (from MurmurHash3's fmix64) so a one-round or one-digit change flips about half the bits.
            h ^= h >> 33;
            h *= 0xff51afd7ed558ccdUL;
            h ^= h >> 33;
            h *= 0xc4ceb93e8b5c8bf3UL;
            h ^= h >> 33;
            return h;
        }
    }
}
