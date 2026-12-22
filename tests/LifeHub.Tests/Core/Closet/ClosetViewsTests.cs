using LifeHub.Core.Closet;

namespace LifeHub.Tests.Core.Closet;

public class ClosetViewsTests
{
    private static ClothingItem Piece(ClothingKind kind, string? size = null, ClothingColor? color = null, bool isChecked = true, int id = 0) =>
        new() { Id = id, Kind = kind, Size = size, Color = color, Checked = isChecked };

    [Fact]
    public void Names_a_piece_from_its_details_unless_the_owner_named_it()
    {
        Assert.Equal("Red plaid button-up shirt", ClosetViews.NameOf(new ClothingItem { Kind = ClothingKind.Shirt, Color = ClothingColor.Red, Pattern = ClothingPattern.Plaid }));
        Assert.Equal("Light blue T-shirt", ClosetViews.NameOf(new ClothingItem { Kind = ClothingKind.Tee, Color = ClothingColor.LightBlue, Pattern = ClothingPattern.Solid }));
        Assert.Equal("Jeans", ClosetViews.NameOf(new ClothingItem { Kind = ClothingKind.Jeans }));
        Assert.Equal("New piece", ClosetViews.NameOf(new ClothingItem()));
        Assert.Equal("Campfire flannel", ClosetViews.NameOf(new ClothingItem { Name = "Campfire flannel", Kind = ClothingKind.Shirt }));
    }

    [Fact]
    public void Every_kind_has_a_section_and_sections_go_from_tops_to_extras()
    {
        var sections = ClosetViews.Sections(Enum.GetValues<ClothingKind>().Reverse().Select(k => Piece(k)));
        Assert.Equal(Enum.GetValues<ClothingGroup>(), sections.Select(s => s.Group));
        Assert.Equal(Enum.GetValues<ClothingKind>().Length, sections.Sum(s => s.Items.Count));
        Assert.Equal(ClothingKind.Tee, sections[0].Items[0].Kind);
    }

    [Fact]
    public void Only_checked_clothes_and_shoes_count_as_missing_a_size()
    {
        Assert.True(ClosetViews.MissingSize(Piece(ClothingKind.Pants)));
        Assert.False(ClosetViews.MissingSize(Piece(ClothingKind.Pants, "32x30")));
        Assert.False(ClosetViews.MissingSize(Piece(ClothingKind.Hat)));
        Assert.False(ClosetViews.MissingSize(Piece(ClothingKind.Pants, isChecked: false)));
    }

    [Fact]
    public void A_piece_is_ready_to_check_once_nothing_is_still_being_read()
    {
        var now = new DateTime(2026, 12, 22);
        Assert.False(ClosetViews.ToCheck(new ClothingItem { PhotoPath = "p" }));
        Assert.True(ClosetViews.ToCheck(new ClothingItem { PhotoPath = "p", PhotoReadAt = now }));
        Assert.False(ClosetViews.ToCheck(new ClothingItem { PhotoPath = "p", PhotoReadAt = now, TagPhotoPath = "t" }));
        Assert.False(ClosetViews.ToCheck(new ClothingItem { PhotoPath = "p", PhotoReadAt = now, Checked = true }));
    }

    [Fact]
    public void Sizes_used_before_are_offered_for_the_same_part_of_the_closet()
    {
        ClothingItem[] items =
        [
            Piece(ClothingKind.Shirt, "L"), Piece(ClothingKind.Shirt, "L"), Piece(ClothingKind.Tee, "M"),
            Piece(ClothingKind.Jeans, "32x30"), Piece(ClothingKind.Tee, "XS", isChecked: false),
        ];
        Assert.Equal(["M", "L"], ClosetViews.SizesFor(ClothingKind.Tee, items));
        Assert.Equal(["32x30"], ClosetViews.SizesFor(ClothingKind.Shorts, items));
        Assert.Empty(ClosetViews.SizesFor(ClothingKind.Boots, items));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("navy tee", false)]
    [InlineData("red m", true)]
    [InlineData("alder", true)]
    [InlineData("cotton shirt", true)]
    public void Search_needs_every_word(string search, bool found) =>
        Assert.Equal(found, ClosetViews.Matches(new ClothingItem { Kind = ClothingKind.Shirt, Color = ClothingColor.Red, Size = "M", Brand = "Alder & Co", Material = "100% cotton" }, search));

    [Fact]
    public void The_export_quotes_what_needs_it()
    {
        var csv = ClosetCsv.Write([new ClothingItem { Kind = ClothingKind.Shirt, Color = ClothingColor.Red, Size = "M", Material = "98% cotton, 2% elastane", Checked = true, CreatedAt = new DateTime(2026, 12, 22) }]);
        var lines = csv.Split("\r\n");
        Assert.StartsWith("Name,Type,Color", lines[0], StringComparison.Ordinal);
        Assert.Equal("Red button-up shirt,Button-up shirt,Red,,,,M,\"98% cotton, 2% elastane\",,yes,2026-12-22,", lines[1]);
    }
}
