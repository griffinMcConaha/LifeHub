using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class TonightsPickTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 20, 0, 0);

    private static LibraryTile Tile(string title, int? rating, DateTime? lastPlayed, string? groupId = null)
    {
        var r = Build.Release(title, groupId: groupId ?? "g:" + title);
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

    // Albums grouped by Discogs master have keys that differ only in the last digits. The old
    // daily shuffle kept them in the same order, so the same record won day after day.
    private static LibraryTile[] SimilarKeys(int count, int? rating = 5) =>
        Enumerable.Range(0, count)
            .Select(i => Tile($"Album {i}", rating, null, groupId: $"discogs-master:{1234560 + i}"))
            .ToArray();

    [Fact]
    public void Changes_every_day_for_albums_with_similar_keys()
    {
        var tiles = SimilarKeys(10);
        var picks = Enumerable.Range(0, 30)
            .Select(d => TonightsPick.Choose(tiles, Now.AddDays(d))!.Tile.GroupKey)
            .ToList();

        for (var d = 1; d < picks.Count; d++) Assert.NotEqual(picks[d - 1], picks[d]);
        Assert.True(picks.Distinct().Count() >= 5, $"Only {picks.Distinct().Count()} different picks in 30 days");
    }

    [Fact]
    public void Two_records_take_turns()
    {
        var tiles = SimilarKeys(2);
        var picks = Enumerable.Range(0, 10).Select(d => TonightsPick.Choose(tiles, Now.AddDays(d))!.Tile.GroupKey).ToList();
        for (var d = 1; d < picks.Count; d++) Assert.NotEqual(picks[d - 1], picks[d]);
    }

    [Fact]
    public void One_standout_record_doesnt_hold_the_pick_forever()
    {
        // One five-star record that's never been played used to win every day.
        var tiles = SimilarKeys(6, rating: 4).Append(Tile("Standout", 5, null)).ToArray();
        var picks = Enumerable.Range(0, 14).Select(d => TonightsPick.Choose(tiles, Now.AddDays(d))!.Tile.Primary.Title).ToList();

        Assert.True(picks.Distinct().Count() >= 4, string.Join(", ", picks));
    }

    [Fact]
    public void Same_pick_all_day()
    {
        var tiles = SimilarKeys(10);
        var morning = TonightsPick.Choose(tiles, Now.Date.AddHours(0.5))!;
        var night = TonightsPick.Choose(tiles, Now.Date.AddHours(23.5))!;
        Assert.Equal(morning.Tile.GroupKey, night.Tile.GroupKey);
    }

    [Fact]
    public void Leaves_out_recently_played_and_low_rated_records_while_others_are_left()
    {
        var tiles = new[]
        {
            Tile("Played last week", 5, Now.AddDays(-6)),
            Tile("Two stars", 2, null),
            Tile("Good one", 4, Now.AddDays(-40)),
            Tile("Another", 3, null),
        };
        var titles = Enumerable.Range(0, 20).Select(d => TonightsPick.Choose(tiles, Now.AddDays(d))!.Tile.Primary.Title).Distinct().ToList();
        Assert.DoesNotContain("Two stars", titles);
        Assert.Contains("Good one", titles);
    }

    [Fact]
    public void Falls_back_to_any_music_when_everything_was_played_recently()
    {
        var tiles = new[] { Tile("Just played", 5, Now.AddDays(-1)) };
        Assert.Equal("Just played", TonightsPick.Choose(tiles, Now)?.Tile.Primary.Title);
    }

    [Fact]
    public void Next_pick_skips_the_ones_already_shown()
    {
        var tiles = SimilarKeys(4);
        var first = TonightsPick.Choose(tiles, Now)!.Tile.GroupKey;
        var next = TonightsPick.Choose(tiles, Now, new HashSet<string> { first })!.Tile.GroupKey;
        Assert.NotEqual(first, next);
    }

    [Fact]
    public void Round_hash_is_the_same_every_run_and_ignores_case()
    {
        Assert.Equal(TonightsPick.RoundHash("discogs-master:42", 7), TonightsPick.RoundHash("DISCOGS-MASTER:42", 7));
        Assert.Equal(TonightsPick.RoundHash("discogs-master:42", 7), TonightsPick.RoundHash("discogs-master:42", 7));
        Assert.NotEqual(TonightsPick.RoundHash("discogs-master:42", 7), TonightsPick.RoundHash("discogs-master:42", 8));
    }

    [Fact]
    public void Every_record_in_a_small_pool_gets_a_turn_each_round()
    {
        var tiles = SimilarKeys(5);
        var picks = Enumerable.Range(0, 5).Select(d => TonightsPick.Choose(tiles, RoundStart(5).AddDays(d))!.Tile.GroupKey);
        Assert.Equal(5, picks.Distinct().Count());
    }

    // The first day of a round for a pool of this size (rounds are counted from day 1).
    private static DateTime RoundStart(int size)
    {
        var day = DateOnly.FromDateTime(Now);
        while (day.DayNumber % size != 0) day = day.AddDays(1);
        return day.ToDateTime(new TimeOnly(20, 0));
    }
}
