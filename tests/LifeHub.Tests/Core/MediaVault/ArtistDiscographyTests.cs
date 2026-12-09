using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class ArtistDiscographyTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 20, 0, 0);

    [Theory]
    [InlineData("The Lantern Choir (2009 Remaster)", "lantern choir")]
    [InlineData("Chambres [Deluxe Edition]", "chambres")]
    [InlineData("Salt & Static", "salt static")]
    [InlineData("Café Nocturne", "cafe nocturne")]
    [InlineData("The", "the")]
    public void Title_keys_ignore_case_punctuation_accents_and_edition_suffixes(string title, string key) =>
        Assert.Equal(key, ArtistDiscography.TitleKey(title));

    [Fact]
    public void Missing_leaves_out_albums_owned_or_wishlisted_by_group_or_title()
    {
        var owned = Build.Release("Harbour Lights", groupId: "mb-group:aaa");
        var fromDiscogs = Build.Release("Low Tide Hymns (Remastered)", groupId: "discogs-master:12");
        var albums = new[]
        {
            new ArtistAlbum("mb-group:aaa", "Harbour Lights", 1979),
            new ArtistAlbum("mb-group:bbb", "Low Tide Hymns", 1976),
            new ArtistAlbum("mb-group:ccc", "Winter Psalter", 1983),
            new ArtistAlbum("mb-group:ddd", "Winter Psalter", 1983),
        };

        var missing = ArtistDiscography.Missing(albums, [owned, fromDiscogs]);

        var only = Assert.Single(missing);
        Assert.Equal("Winter Psalter", only.Title);
    }

    [Fact]
    public void Artists_are_ranked_by_recent_plays_then_albums_owned()
    {
        Release R(string title, string artist, params DateTime[] plays)
        {
            var r = Build.Release(title, artist, groupId: "g:" + title);
            r.Copies.Add(Build.Copy());
            foreach (var p in plays) r.Plays.Add(new Play { PlayedAt = p });
            return r;
        }
        var mbid = Guid.NewGuid();
        var withId = R("Known", "Mira Okafor", Now.AddDays(-3));
        withId.Artists[0].Artist!.MusicBrainzId = mbid;
        var tiles = LibraryTiles.Build([
            withId,
            R("Two", "Mira Okafor"),
            R("Old plays", "Juniper Vale", Now.AddDays(-400), Now.AddDays(-401)),
            R("Lots", "Juniper Vale"),
            R("One", "Low Orbit", Now.AddDays(-10), Now.AddDays(-11)),
            R("Comp", "Various Artists", Now),
        ]);

        var artists = ArtistDiscography.ArtistsToLookUp(tiles, Now);

        Assert.Equal(["Low Orbit", "Mira Okafor", "Juniper Vale"], artists.Select(a => a.Name));
        Assert.Equal(mbid, artists[1].MusicBrainzId);
        Assert.Equal(2, artists[1].Owned);
        Assert.Equal(2, ArtistDiscography.ArtistsToLookUp(tiles, Now, max: 2).Count);
    }

    [Fact]
    public void The_search_query_is_artist_then_title() =>
        Assert.Equal("Juniper Vale Orchard Weather", ArtistDiscography.SearchQuery("Juniper Vale", new ArtistAlbum("x", "Orchard Weather", 1975)));
}
