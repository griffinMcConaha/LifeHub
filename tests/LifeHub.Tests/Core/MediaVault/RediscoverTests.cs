using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class RediscoverTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 20, 0, 0);

    private static Release R(string title, string artist = "Test Artist", int? rating = null, int? year = null, DateTime? added = null,
        MediaType type = MediaType.Music, params DateTime[] plays)
    {
        var r = Build.Release(title, artist, groupId: "g:" + title);
        r.Year = year;
        r.MediaType = type;
        var c = Build.Copy(added: added ?? new DateTime(2025, 1, 1));
        c.Rating = rating;
        r.Copies.Add(c);
        foreach (var p in plays) r.Plays.Add(new Play { PlayedAt = p });
        return r;
    }

    private static IReadOnlyList<RediscoverSection> Sections(params Release[] releases) => Rediscover.Build(LibraryTiles.Build(releases), Now);

    [Fact]
    public void Other_albums_by_an_artist_played_this_month_come_first()
    {
        var s = Sections(
            R("Played", "Mira Okafor", plays: [new DateTime(2026, 12, 2)]),
            R("Quiet", "Mira Okafor", plays: [new DateTime(2026, 3, 4)]),
            R("Other artist", "Juniper Vale", plays: [new DateTime(2026, 3, 4)]));

        var first = s[0];
        Assert.Equal("artists", first.Key);
        var pick = Assert.Single(first.Picks);
        Assert.Equal("Quiet", pick.Tile.Primary.Title);
        Assert.Equal("You played Mira Okafor on Dec 2; this album not since Mar 4", pick.Reason);
    }

    [Fact]
    public void Favourites_gone_quiet_need_four_stars_and_six_months()
    {
        var s = Sections(
            R("Loved", rating: 5, plays: [new DateTime(2026, 5, 23)]),
            R("Loved recently", rating: 5, plays: [new DateTime(2026, 11, 1)]),
            R("Fine", rating: 3, plays: [new DateTime(2025, 1, 1)]));

        var fav = s.Single(x => x.Key == "favourites");
        var pick = Assert.Single(fav.Picks);
        Assert.Equal("Rated 5 stars, not played since May 23", pick.Reason);
    }

    [Fact]
    public void Never_played_leaves_out_records_added_in_the_last_two_weeks()
    {
        var s = Sections(R("Old", added: new DateTime(2026, 3, 1)), R("New", added: Now.AddDays(-3)));

        var never = s.Single(x => x.Key == "never");
        var pick = Assert.Single(never.Picks);
        Assert.Equal("Added March, never played", pick.Reason);
    }

    [Fact]
    public void A_year_without_a_play_has_its_own_section()
    {
        var s = Sections(R("Dusty", plays: [new DateTime(2025, 2, 14)]));

        var year = s.Single(x => x.Key == "year");
        Assert.Equal("Last played Feb 14, 2025", Assert.Single(year.Picks).Reason);
    }

    [Fact]
    public void The_quietest_decade_needs_two_albums_and_names_its_last_play()
    {
        var s = Sections(
            R("Seventies one", year: 1972, plays: [new DateTime(2026, 8, 1)]),
            R("Seventies two", year: 1978, plays: [new DateTime(2026, 7, 1)]),
            R("Nineties one", "Other Artist", year: 1991, plays: [Now.AddDays(-2)]),
            R("Nineties two", "Other Artist", year: 1994, plays: [Now.AddDays(-2)]));

        var decade = s.Single(x => x.Key == "decade");
        Assert.Equal("Back to the 1970s", decade.Title);
        Assert.Equal("Nothing from the 1970s has been played since Aug 1.", decade.Blurb);
        Assert.Equal(2, decade.Picks.Count);
    }

    [Fact]
    public void Each_album_appears_once_and_games_are_left_out()
    {
        var s = Sections(
            R("Twice", rating: 5, year: 1970, plays: [new DateTime(2025, 1, 1)]),
            R("Also seventies", year: 1975, plays: [new DateTime(2025, 1, 2)]),
            R("A game", type: MediaType.Game));

        var all = s.SelectMany(x => x.Picks).Select(p => p.Tile.Primary.Title).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.DoesNotContain("A game", all);
        Assert.Contains("Twice", all);
    }

    [Fact]
    public void Nothing_quiet_means_no_sections()
    {
        Assert.Empty(Sections(R("Fresh", plays: [Now.AddDays(-1)])));
    }

    [Fact]
    public void Sections_stop_at_six()
    {
        var many = Enumerable.Range(1, 9).Select(i => R($"Never {i}", added: new DateTime(2025, 1, i))).ToArray();
        Assert.Equal(Rediscover.PerSection, Sections(many).Single(x => x.Key == "never").Picks.Count);
    }
}
