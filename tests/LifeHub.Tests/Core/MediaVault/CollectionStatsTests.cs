using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class CollectionStatsTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 20, 0, 0);

    private static Release R(string title, string artist = "Test Artist", int? year = null, ReleaseFormat format = ReleaseFormat.Vinyl,
        MediaType type = MediaType.Music, string? label = null, string[]? genres = null, decimal? paid = null, params DateTime[] plays)
    {
        var r = Build.Release(title, artist, groupId: "g:" + title);
        r.Year = year;
        r.Format = format;
        r.MediaType = type;
        r.LabelName = label;
        foreach (var g in genres ?? []) r.Genres.Add(new ReleaseGenre { Genre = new Genre { Name = g } });
        var c = Build.Copy();
        c.PricePaid = paid;
        r.Copies.Add(c);
        foreach (var p in plays) r.Plays.Add(new Play { PlayedAt = p });
        return r;
    }

    private static CollectionStats Stats(params Release[] releases) => CollectionStatsBuilder.Build(LibraryTiles.Build(releases), Now);

    [Fact]
    public void Headline_counts_titles_copies_and_plays()
    {
        var a = R("A", plays: [Now.AddDays(-1), new DateTime(2025, 6, 1)]);
        a.Copies.Add(Build.Copy());
        var s = Stats(a, R("B"));

        Assert.Equal("2 titles on 3 copies. 1 of them have been played, 2 plays in all, 1 in 2026.", CollectionStatsBuilder.Headline(s, 2026));
    }

    [Fact]
    public void Headline_without_plays_says_so()
    {
        Assert.Equal("1 title. No plays logged yet.", CollectionStatsBuilder.Headline(Stats(R("A")), 2026));
    }

    [Fact]
    public void Formats_are_ordered_by_count_and_games_and_books_get_their_own_rows()
    {
        var s = Stats(R("A"), R("B"), R("C", format: ReleaseFormat.CD), R("D", type: MediaType.Game, format: ReleaseFormat.Cartridge));

        Assert.Equal(["Vinyl 2", "CD 1", "Games 1"], s.ByFormat.Select(r => $"{r.Label} {r.Count}"));
    }

    [Fact]
    public void Decades_run_oldest_first_and_skip_undated_titles()
    {
        var s = Stats(R("A", year: 1979), R("B", year: 1971), R("C", year: 2004), R("D"));

        Assert.Equal(["1970s 2", "2000s 1"], s.ByDecade.Select(r => $"{r.Label} {r.Count}"));
        Assert.Equal("B", s.Oldest!.Primary.Title);
        Assert.Equal("C", s.Newest!.Primary.Title);
    }

    [Fact]
    public void Genres_and_labels_are_counted_ignoring_case()
    {
        var s = Stats(R("A", label: "Nightjar", genres: ["Jazz"]), R("B", label: "nightjar", genres: ["jazz", "Soul"]), R("C", label: "Hedgerow"));

        Assert.Equal("Jazz", s.TopGenres[0].Label);
        Assert.Equal(2, s.TopGenres[0].Count);
        Assert.Equal(("Nightjar", 2), (s.TopLabels[0].Label, s.TopLabels[0].Count));
    }

    [Fact]
    public void Most_played_and_top_artists_leave_out_unplayed()
    {
        var s = Stats(
            R("A", "Mira Okafor", plays: [Now, Now, Now]),
            R("B", "Mira Okafor", plays: [Now]),
            R("C", "Juniper Vale", plays: [Now, Now]),
            R("D", "Nobody"));

        Assert.Equal(["A", "C", "B"], s.MostPlayed.Select(p => p.Tile.Primary.Title));
        Assert.Equal(("Mira Okafor", 4, 2), (s.TopArtists[0].Name, s.TopArtists[0].Plays, s.TopArtists[0].Albums));
        Assert.DoesNotContain(s.TopArtists, a => a.Name == "Nobody");
        Assert.Equal(3, s.PlayedAlbums);
    }

    [Fact]
    public void Months_are_the_last_twelve_including_empty_ones()
    {
        var s = Stats(R("A", plays: [new DateTime(2026, 12, 1), new DateTime(2026, 1, 3), new DateTime(2025, 12, 31)]));

        Assert.Equal(12, s.LastTwelveMonths.Count);
        Assert.Equal((2026, 1), (s.LastTwelveMonths[0].Year, s.LastTwelveMonths[0].Month));
        Assert.Equal(1, s.LastTwelveMonths[0].Plays);
        Assert.Equal(1, s.LastTwelveMonths[^1].Plays);
        Assert.Equal("January 2026", s.LastTwelveMonths[0].Label);
    }

    [Fact]
    public void Spending_counts_only_copies_with_a_price()
    {
        var s = Stats(R("A", paid: 24.50m), R("B", paid: 10m), R("C"));

        Assert.Equal(34.50m, s.Spent);
        Assert.Equal(2, s.PricedCopies);
    }

    [Fact]
    public void Various_artists_is_not_an_artist()
    {
        var s = Stats(R("Comp", "Various Artists", plays: [Now]));
        Assert.Empty(s.TopArtists);
    }
}
