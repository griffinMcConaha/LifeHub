using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Tests.Core.MediaVault;

public class PlayStatsTests
{
    [Fact]
    public void Count_and_last_played_come_from_the_play_log()
    {
        Play[] plays =
        [
            new() { PlayedAt = new DateTime(2026, 8, 14), Source = PlaySource.Manual },
            new() { PlayedAt = new DateTime(2026, 9, 2), Source = PlaySource.NfcTag },
            new() { PlayedAt = new DateTime(2026, 3, 1), Source = PlaySource.Spotify },
        ];
        var stats = PlayStats.Of(plays);
        Assert.Equal(3, stats.Count);
        Assert.Equal(new DateTime(2026, 9, 2), stats.LastPlayedAt);
    }

    [Fact]
    public void Never_played_has_no_last_played()
    {
        var stats = PlayStats.Of([]);
        Assert.Equal(0, stats.Count);
        Assert.Null(stats.LastPlayedAt);
    }
}
