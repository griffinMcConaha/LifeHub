using LifeHub.Core.Closet;

namespace LifeHub.Tests.Core.Closet;

public sealed class ClosetGapsTests
{
    private static int _id;
    private static ClothingItem[] Many(int n, ClothingKind kind, string? size = null) =>
        [.. Enumerable.Range(0, n).Select(_ => new ClothingItem { Id = ++_id, Kind = kind, Color = ClothingColor.Gray, Size = size, Checked = true })];

    private static ClothingItem[] Full() =>
    [
        .. Many(6, ClothingKind.Tee, "M"), .. Many(1, ClothingKind.Shirt, "M"), .. Many(2, ClothingKind.Jeans, "32x30"), .. Many(1, ClothingKind.Pants, "32x32"),
        .. Many(2, ClothingKind.Hoodie, "M"), .. Many(1, ClothingKind.Coat, "M"), .. Many(1, ClothingKind.Shorts, "32"), .. Many(1, ClothingKind.Sneakers, "10"), .. Many(1, ClothingKind.DressShoes, "10"),
    ];

    [Fact]
    public void A_closet_with_enough_of_everything_has_no_gaps() => Assert.Empty(ClosetGaps.Find(Full()));

    [Fact]
    public void Too_few_checked_pieces_say_nothing()
    {
        Assert.Empty(ClosetGaps.Find(Many(ClosetGaps.MinPieces - 1, ClothingKind.Tee)));
        var waiting = Many(20, ClothingKind.Tee);
        foreach (var w in waiting) w.Checked = false;
        Assert.Empty(ClosetGaps.Find(waiting));
    }

    [Fact]
    public void Gaps_carry_the_count_behind_them()
    {
        var gaps = ClosetGaps.Find([.. Full().Where(i => i.Kind is not (ClothingKind.Coat or ClothingKind.Pants)), .. Many(0, ClothingKind.Coat)]);
        Assert.Equal(["Only 2 pairs of long pants", "No coats or jackets", "No pants that aren't jeans"], gaps.Select(g => g.Title));
        Assert.Contains("every 2 days", gaps[0].Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_piece_in_another_size_is_pointed_out()
    {
        var closet = Full();
        closet[0].Size = "XL";
        closet[1].Size = "15.5 32/33"; // a dress shirt's own way of sizing isn't another size
        var gap = Assert.Single(ClosetGaps.Find(closet));
        Assert.Equal("1 piece in another size", gap.Title);
        Assert.Contains("(XL)", gap.Detail, StringComparison.Ordinal);
        Assert.Contains("are M", gap.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_sizes_worn_equally_are_not_a_gap()
    {
        var closet = Full();
        foreach (var i in closet.Where(i => i.Kind == ClothingKind.Tee).Take(5)) i.Size = "L";
        Assert.Empty(ClosetGaps.Find(closet));
    }

    [Fact]
    public void A_new_odd_size_gets_a_new_key_so_it_shows_after_the_old_one_was_put_away()
    {
        var closet = Full();
        closet[0].Size = "XL";
        var before = ClosetGaps.Find(closet)[0].Key;
        closet[1].Size = "XL";
        Assert.NotEqual(before, ClosetGaps.Find(closet)[0].Key);
    }

    [Fact]
    public void Keys_fit_the_list_they_are_kept_in()
    {
        _id += 1_000_000;
        var odd = Many(20, ClothingKind.Tee, "L");
        Assert.All(ClosetGaps.Find([.. Many(60, ClothingKind.Tee, "M"), .. odd]), g => Assert.InRange(g.Key.Length, 1, 200));
    }
}
