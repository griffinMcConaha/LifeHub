using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>Time spent on games: sessions logged by hand and Steam days (decision 042).</summary>
public static class PlayTime
{
    /// <summary>One session can't be longer than a day.</summary>
    public const int MaxMinutes = 24 * 60;

    /// <summary>The quick choices on a game's page.</summary>
    public static readonly IReadOnlyList<int> Presets = [30, 60, 120, 180];

    public static bool IsValid(int minutes) => minutes is > 0 and <= MaxMinutes;

    /// <summary>Total minutes across plays that have a length.</summary>
    public static int Total(IEnumerable<Play> plays) =>
        (plays ?? throw new ArgumentNullException(nameof(plays))).Sum(p => p.Minutes ?? 0);

    /// <summary>"45 min", "2 h", "3 h 20 min".</summary>
    public static string Format(int minutes) => minutes switch
    {
        var m when m >= 60 && m % 60 == 0 => $"{m / 60} h",
        var m when m >= 60 => $"{m / 60} h {m % 60} min",
        var m => $"{m} min",
    };
}
