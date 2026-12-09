using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class LibraryTilesTests
{
    private static Release Owned(int id, string title, Artist artist, string? group = null, int year = 1980)
    {
        var r = new Release { Id = id, Title = title, GroupId = group, Year = year };
        r.Artists.Add(new ReleaseArtist { Release = r, Artist = artist, ArtistId = artist.Id });
        r.Copies.Add(Build.Copy());
        return r;
    }

    [Fact]
    public void Pressings_of_one_album_share_a_tile_with_a_copies_badge()
    {
        var a = new Artist { Id = 1, Name = "A", SortName = "A" };
        var tiles = LibraryTiles.Build([Owned(1, "X", a, "g1"), Owned(2, "X", a, "g1"), Owned(3, "Y", a)]);
        Assert.Equal(2, tiles.Count);
        Assert.Equal("2 copies", tiles.Single(t => t.GroupKey == "g1").CopiesBadge);
    }

    [Fact]
    public void More_by_this_artist_excludes_the_album_itself_and_other_artists()
    {
        var a = new Artist { Id = 1, Name = "A", SortName = "A" };
        var b = new Artist { Id = 2, Name = "B", SortName = "B" };
        var x = Owned(1, "X", a, "g1", 1979);
        var tiles = LibraryTiles.Build([x, Owned(2, "Later", a, year: 1985), Owned(3, "Earlier", a, year: 1975), Owned(4, "Other", b)]);

        var more = LibraryTiles.MoreBy(tiles, [x], "g1");

        Assert.Equal(["Earlier", "Later"], more.Select(t => t.Primary.Title));
    }
}
