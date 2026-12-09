using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;
using LifeHub.Web.MediaVault;

namespace LifeHub.Tests.Web;

public class MediaVaultPaletteProviderTests
{
    private static Release Owned(int id, string title, string artist, string? catno = null, string? barcode = null)
    {
        var r = Build.Release(title, artist);
        r.Id = id;
        r.CatalogNumber = catno;
        r.Barcode = barcode;
        r.Year = 2007;
        r.Copies.Add(Build.Copy());
        return r;
    }

    private static readonly IReadOnlyList<LibraryTile> Tiles = LibraryTiles.Build(
    [
        Owned(1, "In Rainbows", "Radiohead", "XLLP 324", "634904032418"),
        Owned(2, "Kid A", "Radiohead"),
        Owned(3, "Harbour Lights", "The Lantern Choir", "TWLP 201"),
    ]);

    [Theory]
    [InlineData("rainbows", new[] { "In Rainbows" })]
    [InlineData("radiohead", new[] { "In Rainbows", "Kid A" })]
    [InlineData("radiohead rainbows", new[] { "In Rainbows" })]
    [InlineData("xllp324", new[] { "In Rainbows" })]
    [InlineData("XLLP 324", new[] { "In Rainbows" })]
    [InlineData("634904", new[] { "In Rainbows" })]
    [InlineData("zeppelin", new string[0])]
    public void Every_word_must_match_title_artist_catalog_or_barcode(string query, string[] titles) =>
        Assert.Equal(titles, MediaVaultPaletteProvider.Find(Tiles, [], query).Select(i => i.Title));

    [Fact]
    public void A_collection_match_opens_its_record_page()
    {
        var item = Assert.Single(MediaVaultPaletteProvider.Find(Tiles, [], "harbour"));

        Assert.Equal(MediaVaultPaletteProvider.CollectionGroup, item.Group);
        Assert.Equal(MediaUrls.Item(Tiles.Single(t => t.Primary.Title == "Harbour Lights").GroupKey), item.Href);
        Assert.StartsWith("The Lantern Choir · 2007", item.Subtitle);
    }

    [Fact]
    public void Wishlist_matches_are_their_own_group()
    {
        var wish = Build.Release("OK Computer", "Radiohead");
        wish.Id = 9;

        var items = MediaVaultPaletteProvider.Find(Tiles, [wish], "radiohead");

        var w = Assert.Single(items, i => i.Group == MediaVaultPaletteProvider.WishlistGroup);
        Assert.Equal("OK Computer", w.Title);
        Assert.Equal("/media/wishlist", w.Href);
        Assert.Contains("On your wishlist", w.Subtitle);
    }

    [Fact]
    public void A_blank_query_finds_nothing() =>
        Assert.Empty(MediaVaultPaletteProvider.Find(Tiles, [], "   "));
}
