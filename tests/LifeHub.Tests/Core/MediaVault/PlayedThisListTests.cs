using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class PlayedThisListTests
{
    private static Release Music(string title, string artist, int id, int? playedDaysAgo = null, MediaType type = MediaType.Music)
    {
        var r = Build.Release(title, artist);
        r.Id = id;
        r.MediaType = type;
        r.Copies.Add(Build.Copy());
        if (playedDaysAgo is { } d) r.Plays.Add(new Play { Release = r, PlayedAt = new DateTime(2026, 12, 9).AddDays(-d) });
        return r;
    }

    private static IReadOnlyList<LibraryTile> Tiles() => LibraryTiles.Build(
    [
        Music("Alpha", "Ann", 1, playedDaysAgo: 30),
        Music("Bravo", "Ben", 2, playedDaysAgo: 1),
        Music("Charlie", "Cal", 3),
        Music("Delta", "Dee", 4, playedDaysAgo: 5),
        Music("Echo Quest", "Studio", 5, type: MediaType.Game),
    ]);

    [Fact]
    public void Pick_comes_first_then_most_recently_played_then_by_title()
    {
        var tiles = Tiles();
        var pick = tiles.Single(t => t.Primary.Title == "Charlie").GroupKey;

        var order = PlayedThisList.Order(tiles, pick, null).Select(t => t.Primary.Title);

        Assert.Equal(["Charlie", "Bravo", "Delta", "Alpha"], order);
    }

    [Fact]
    public void Only_music_is_offered()
    {
        Assert.DoesNotContain(PlayedThisList.Order(Tiles(), null, null), t => t.Primary.MediaType != MediaType.Music);
        Assert.Empty(PlayedThisList.Order(Tiles(), null, "echo"));
    }

    [Fact]
    public void Search_matches_title_or_artist_and_prefers_title_prefixes()
    {
        Assert.Equal(["Bravo"], PlayedThisList.Order(Tiles(), null, "ben").Select(t => t.Primary.Title));
        Assert.Equal(["Delta"], PlayedThisList.Order(Tiles(), null, "  del ").Select(t => t.Primary.Title));
    }

    [Fact]
    public void List_is_capped()
    {
        Assert.Equal(2, PlayedThisList.Order(Tiles(), null, null, limit: 2).Count);
    }
}

public class TonightsPickMusicOnlyTests
{
    [Fact]
    public void Games_and_books_are_never_picked()
    {
        var book = Build.Release("Five-Star Book", "Author");
        book.Id = 1;
        book.MediaType = MediaType.Book;
        book.Copies.Add(Build.Copy());
        book.Copies[0].Rating = 5;
        var record = Build.Release("Three-Star Record", "Band");
        record.Id = 2;
        record.Copies.Add(Build.Copy());
        record.Copies[0].Rating = 3;

        var pick = TonightsPick.Choose(LibraryTiles.Build([book, record]), new DateTime(2026, 12, 9));

        Assert.Equal("Three-Star Record", pick?.Tile.Primary.Title);
    }
}
