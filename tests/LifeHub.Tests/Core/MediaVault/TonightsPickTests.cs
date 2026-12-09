using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class TonightsPickTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 20, 0, 0);

    private static LibraryTile Tile(string title, int? rating, DateTime? lastPlayed)
    {
        var r = Build.Release(title, groupId: "g:" + title);
        var c = Build.Copy();
        c.Rating = rating;
        r.Copies.Add(c);
        if (lastPlayed is not null) r.Plays.Add(new Play { PlayedAt = lastPlayed.Value });
        return LibraryTiles.Build([r]).Single();
    }

    [Fact]
    public void Reason_names_the_rating_and_last_play()
    {
        var tile = Tile("Harbour Lights", 5, new DateTime(2026, 8, 14));
        Assert.Equal("Rated 5 stars, not played since Aug 14", TonightsPick.ReasonFor(tile, Now));
    }

    [Fact]
    public void Never_played_says_so()
    {
        Assert.Equal("Rated 4 stars, never played", TonightsPick.ReasonFor(Tile("X", 4, null), Now));
    }

    [Fact]
    public void Prefers_well_rated_records_not_played_for_a_while()
    {
        var tiles = new[]
        {
            Tile("Played yesterday", 5, Now.AddDays(-1)),
            Tile("Old favourite", 5, Now.AddDays(-200)),
            Tile("Meh", 2, null),
            Tile("Recent ok", 3, Now.AddDays(-3)),
        };
        var pick = TonightsPick.Choose(tiles, Now)!;
        Assert.NotEqual("Meh", pick.Tile.Primary.Title);
        Assert.Equal(pick, TonightsPick.Choose(tiles, Now)); // stable within a day
    }

    [Fact]
    public void Empty_library_has_no_pick() => Assert.Null(TonightsPick.Choose([], Now));
}
