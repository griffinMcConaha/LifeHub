using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>Minutes of one game on one day, worked out from Steam's running totals.</summary>
public sealed record GameDay(int SteamAppId, string Name, DateOnly Date, int Minutes);

/// <summary>What one sync stores for a game: a new row, or a new total on today's row.</summary>
public sealed record PlaytimeWrite(int SteamAppId, string Name, int TotalMinutes, int? UpdateRowId);

/// <summary>
/// Steam reports only a running total per game, so LifeHub keeps the total each day it changes
/// (decision 041). Minutes on a day are that day's total less the one before; the first total
/// seen for a game is a baseline and isn't counted as played that day.
/// </summary>
public static class GamePlaytimeDays
{
    /// <summary>A day with at least this much of a game logs a play of it, when it's on the shelf.</summary>
    public const int MinutesForAPlay = 15;

    /// <summary>The rows one sync should write, given the latest stored row per game.</summary>
    public static IReadOnlyList<PlaytimeWrite> Plan(
        IReadOnlyDictionary<int, GamePlaytime> latest,
        IEnumerable<(int AppId, string Name, int TotalMinutes)> reported,
        DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(latest);
        ArgumentNullException.ThrowIfNull(reported);
        var writes = new List<PlaytimeWrite>();
        foreach (var (appId, name, total) in reported)
        {
            if (!latest.TryGetValue(appId, out var last))
            {
                // A game never played has nothing to measure from yet.
                if (total > 0) writes.Add(new PlaytimeWrite(appId, name, total, null));
                continue;
            }
            if (total <= last.TotalMinutes) continue; // unchanged (or Steam briefly reporting less)
            writes.Add(new PlaytimeWrite(appId, name, total, last.Date == today ? last.Id : null));
        }
        return writes;
    }

    /// <summary>Minutes per game per day, from rows of any games in any order.</summary>
    public static IReadOnlyList<GameDay> Days(IEnumerable<GamePlaytime> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var days = new List<GameDay>();
        foreach (var game in rows.GroupBy(r => r.SteamAppId))
        {
            GamePlaytime? previous = null;
            foreach (var row in game.OrderBy(r => r.Date))
            {
                if (previous is not null && row.TotalMinutes > previous.TotalMinutes)
                {
                    days.Add(new GameDay(row.SteamAppId, row.Name, row.Date, row.TotalMinutes - previous.TotalMinutes));
                }
                previous = row;
            }
        }
        return [.. days.OrderBy(d => d.Date).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}
