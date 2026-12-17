using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;
using LifeHub.Web.MediaVault;

namespace LifeHub.Tests.Web;

/// <summary>Where a collection sticker lands, and how the library reads that link (decision 064).</summary>
public class CollectionLinksTests
{
    [Theory]
    [InlineData(TagCollection.Vinyl, "/media?tab=music&format=vinyl")]
    [InlineData(TagCollection.Cds, "/media?tab=music&format=cd")]
    [InlineData(TagCollection.Cassettes, "/media?tab=music&format=cassette")]
    [InlineData(TagCollection.Music, "/media?tab=music")]
    [InlineData(TagCollection.Movies, "/media?tab=movies")]
    [InlineData(TagCollection.Games, "/media?tab=games")]
    [InlineData(TagCollection.Books, "/media?tab=books")]
    [InlineData(TagCollection.Wishlist, "/media?tab=wishlist")]
    [InlineData(TagCollection.Everything, "/media")]
    public void Each_collection_opens_its_library_tab(TagCollection collection, string url) =>
        Assert.Equal(url, CollectionLinks.For(collection));

    [Fact]
    public void Every_collection_has_a_link_and_a_label_and_each_link_is_a_tab_the_library_knows()
    {
        foreach (var c in Enum.GetValues<TagCollection>())
        {
            var url = CollectionLinks.For(c);
            Assert.StartsWith("/media", url, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(CollectionTag.Label(c)));
            var query = System.Web.HttpUtility.ParseQueryString(new Uri("https://x" + url).Query);
            if (query["tab"] is { } tab) Assert.True(Enum.TryParse<LibraryTab>(tab, ignoreCase: true, out _), tab);
            if (query["format"] is { } format) Assert.True(LibraryView.TryParseFormat(format, out _), format);
        }
    }

    [Theory]
    [InlineData("vinyl", ReleaseFormat.Vinyl)]
    [InlineData("cd", ReleaseFormat.CD)]
    [InlineData("CDs", ReleaseFormat.CD)]
    [InlineData("cassettes", ReleaseFormat.Cassette)]
    [InlineData("paperback", ReleaseFormat.Paperback)]
    public void Format_links_read_as_a_release_format(string value, ReleaseFormat expected)
    {
        Assert.True(LibraryView.TryParseFormat(value, out var format));
        Assert.Equal(expected, format);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("8track")]
    [InlineData("1")]
    [InlineData("99")]
    public void Anything_else_is_ignored(string? value) => Assert.False(LibraryView.TryParseFormat(value, out _));

    [Theory]
    [InlineData("abcd", true)]
    [InlineData("AbCd23", true)]
    [InlineData("abc", false)]
    [InlineData("abcdefghjkmnpqrst", false)]
    [InlineData("abcd0", false)]
    [InlineData("abc-d", false)]
    [InlineData(null, false)]
    public void Sticker_codes_are_short_and_plain(string? code, bool valid) =>
        Assert.Equal(valid, CollectionTag.IsValidCode(code));

    [Fact]
    public void A_sticker_link_is_a_short_path_and_an_unknown_one_goes_to_set_up()
    {
        Assert.Equal("/t/abcd23", CollectionLinks.TagPath("abcd23"));
        Assert.Equal("/media/tags?code=abcd23", CollectionLinks.SetUp("abcd23"));
    }

    private static Release Owned(string title, ReleaseFormat format, MediaType type = MediaType.Music, int id = 0)
    {
        var r = Build.Release(title, title + " Artist");
        r.Id = id;
        r.Format = format;
        r.MediaType = type;
        r.Copies.Add(Build.Copy());
        return r;
    }

    private static IReadOnlyList<LibraryTile> Tiles() => LibraryTiles.Build(
    [
        Owned("Alpha", ReleaseFormat.Vinyl, id: 1),
        Owned("Bravo", ReleaseFormat.Vinyl, id: 2),
        Owned("Charlie", ReleaseFormat.Cartridge, MediaType.Game, id: 3),
    ]);

    [Fact]
    public void A_format_link_shows_only_that_format()
    {
        var view = new LibraryView { Tab = LibraryTab.Music };
        view.ShowOnly(ReleaseFormat.Vinyl);

        Assert.Equal(["Alpha", "Bravo"], view.Filter(Tiles()).Select(t => t.Primary.Title).Order());
        var chip = Assert.Single(view.ChipsFor(Tiles()), c => c.Kind == ChipKind.Format);
        Assert.Contains(chip.Key, view.SelectedChips);
        Assert.Null(view.EmptyCollectionName(Tiles()));
    }

    [Fact]
    public void An_empty_collection_is_named_rather_than_called_no_matches()
    {
        var cds = new LibraryView { Tab = LibraryTab.Music };
        cds.ShowOnly(ReleaseFormat.CD);
        Assert.Empty(cds.Filter(Tiles()));
        Assert.Equal("CDs", cds.EmptyCollectionName(Tiles()));

        Assert.Equal("books", new LibraryView { Tab = LibraryTab.Books }.EmptyCollectionName(Tiles()));
        Assert.Equal("movies or TV", new LibraryView { Tab = LibraryTab.Movies }.EmptyCollectionName(Tiles()));
        Assert.Null(new LibraryView { Tab = LibraryTab.Games }.EmptyCollectionName(Tiles()));
        Assert.Null(new LibraryView { Tab = LibraryTab.All }.EmptyCollectionName([]));
    }
}
