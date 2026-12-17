using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;
using LifeHub.Web.MediaVault;

namespace LifeHub.Tests.Web;

public class LibraryViewTests
{
    private static Release Owned(string title, ReleaseFormat format, int year, string genre, MediaType type = MediaType.Music, bool graded = true, int id = 0)
    {
        var r = Build.Release(title, title + " Artist");
        r.Id = id;
        r.Format = format;
        r.MediaType = type;
        r.Year = year;
        r.Genres.Add(new ReleaseGenre { Release = r, Genre = new Genre { Name = genre } });
        r.Copies.Add(graded ? Build.Copy() : Build.Copy(null, null));
        return r;
    }

    private static IReadOnlyList<LibraryTile> Tiles() => LibraryTiles.Build(
    [
        Owned("Alpha", ReleaseFormat.Vinyl, 1979, "Rock", id: 1),
        Owned("Bravo", ReleaseFormat.Vinyl, 1983, "Jazz", graded: false, id: 2),
        Owned("Charlie", ReleaseFormat.CD, 2016, "Rock", id: 3),
        Owned("Delta", ReleaseFormat.Cartridge, 1991, "Platformer", MediaType.Game, id: 4),
    ]);

    [Fact]
    public void Chips_of_one_kind_widen_and_different_kinds_narrow()
    {
        var view = new LibraryView { Tab = LibraryTab.Music };
        var tiles = Tiles();
        var chips = view.ChipsFor(tiles);

        view.Toggle(chips.Single(c => c.Label == "Vinyl"));
        view.Toggle(chips.Single(c => c.Label == "CD"));
        Assert.Equal(3, view.Filter(tiles).Count());
        Assert.DoesNotContain(new LibraryView().ChipsFor(tiles), c => c.Kind != ChipKind.NeedsGrading); // "All" offers only the grading filter

        view.Toggle(chips.Single(c => c.Label == "Rock"));
        Assert.Equal(["Alpha", "Charlie"], view.Filter(tiles).Select(t => t.Primary.Title).Order());
    }

    [Fact]
    public void Needs_grading_chip_appears_only_when_something_needs_grading()
    {
        var view = new LibraryView();
        var chip = Assert.Single(view.ChipsFor(Tiles()), c => c.Kind == ChipKind.NeedsGrading);
        Assert.Equal(1, chip.Count);
        view.Toggle(chip);
        Assert.Equal("Bravo", Assert.Single(view.Filter(Tiles())).Primary.Title);
    }

    [Fact]
    public void Tabs_count_by_media_type()
    {
        var tiles = Tiles();
        Assert.Equal(4, LibraryView.CountFor(LibraryTab.All, tiles, 0));
        Assert.Equal(3, LibraryView.CountFor(LibraryTab.Music, tiles, 0));
        Assert.Equal(1, LibraryView.CountFor(LibraryTab.Games, tiles, 0));
        Assert.Equal(2, LibraryView.CountFor(LibraryTab.Wishlist, tiles, 2));
    }

    [Fact]
    public void Groups_by_format_in_shelf_order()
    {
        var sections = new LibraryView { Grouping = LibraryGrouping.Format }.Sections(Tiles());
        Assert.Equal(["Vinyl", "CDs", "Games"], sections.Select(s => s.Title));
    }

    [Fact]
    public void Groups_by_decade_newest_first()
    {
        var sections = new LibraryView { Grouping = LibraryGrouping.Decade }.Sections(Tiles());
        Assert.Equal(["2010s", "1990s", "1980s", "1970s"], sections.Select(s => s.Title));
    }

    [Fact]
    public void Sorts_by_year_inside_a_group()
    {
        var view = new LibraryView { Grouping = LibraryGrouping.None, Sort = LibrarySort.Year };
        Assert.Equal(["Alpha", "Bravo", "Delta", "Charlie"], view.Sections(Tiles()).Single().Tiles.Select(t => t.Primary.Title));
    }

    [Fact]
    public void Game_tab_offers_platform_chips()
    {
        var tiles = LibraryTiles.Build([Owned("Echo", ReleaseFormat.Cartridge, 1990, "RPG", MediaType.Game)]);
        tiles[0].Primary.Platform = "Game Boy";
        var view = new LibraryView { Tab = LibraryTab.Games };
        Assert.Contains(view.ChipsFor(tiles), c => c.Kind == ChipKind.Platform && c.Label == "Game Boy");
    }

    [Fact]
    public void The_first_page_takes_tiles_across_sections_in_order_and_keeps_full_counts()
    {
        var view = new LibraryView { Grouping = LibraryGrouping.Format, Sort = LibrarySort.Year };
        var sections = view.Sections(Tiles());    // Vinyl (2), CDs (1), Games (1)

        var page = LibraryView.FirstPage(sections, 3);

        Assert.Equal(["Vinyl", "CDs"], page.Select(s => s.Title));
        Assert.Equal([2, 1], page.Select(s => s.Tiles.Count));
        Assert.Equal(sections.Sum(s => s.Tiles.Count), sections.Sum(s => s.Total));

        var cut = LibraryView.FirstPage(sections, 1);
        var vinyl = Assert.Single(cut);
        Assert.Equal("Alpha", Assert.Single(vinyl.Tiles).Primary.Title);
        Assert.Equal(2, vinyl.Total);    // the heading still counts the whole section
    }

    [Fact]
    public void A_page_bigger_than_the_library_shows_everything()
    {
        var sections = new LibraryView().Sections(Tiles());

        Assert.Equal(sections, LibraryView.FirstPage(sections, LibraryView.PageSize));
        Assert.Empty(LibraryView.FirstPage(sections, 0));
    }
}
