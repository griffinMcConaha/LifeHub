using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>Play count and last played are always computed from the play log.</summary>
public readonly record struct PlayStats(int Count, DateTime? LastPlayedAt)
{
    public static PlayStats Of(IEnumerable<Play> plays)
    {
        ArgumentNullException.ThrowIfNull(plays);
        var count = 0;
        DateTime? last = null;
        foreach (var p in plays)
        {
            count++;
            if (last is null || p.PlayedAt > last) last = p.PlayedAt;
        }
        return new PlayStats(count, last);
    }
}
