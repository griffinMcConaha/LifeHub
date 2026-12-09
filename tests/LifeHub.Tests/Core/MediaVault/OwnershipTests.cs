using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class OwnershipTests
{
    [Fact]
    public void Same_discogs_release_is_the_same_release()
    {
        var owned = Build.Release("A", discogsId: 10);
        owned.Copies.Add(Build.Copy());
        var result = Ownership.Resolve(new IncomingRelease(10, null, null), [owned]);
        Assert.Equal(OwnershipKind.SameRelease, result.Kind);
        Assert.True(result.AddsAnotherCopy);
    }

    [Fact]
    public void Same_group_different_pressing_rolls_up()
    {
        var owned = Build.Release("A", groupId: "discogs-master:5", discogsId: 10);
        owned.Copies.Add(Build.Copy());
        var result = Ownership.Resolve(new IncomingRelease(11, null, "discogs-master:5"), [owned]);
        Assert.Equal(OwnershipKind.SameGroup, result.Kind);
        Assert.True(result.AddsAnotherCopy);
    }

    [Fact]
    public void Wishlist_only_release_matches_but_is_not_owned()
    {
        var wanted = Build.Release("A", discogsId: 10);
        var result = Ownership.Resolve(new IncomingRelease(10, null, null), [wanted]);
        Assert.Equal(OwnershipKind.SameRelease, result.Kind);
        Assert.False(result.AddsAnotherCopy);
    }

    [Fact]
    public void Unrelated_release_is_new()
    {
        var owned = Build.Release("A", groupId: "g1", discogsId: 10);
        owned.Copies.Add(Build.Copy());
        Assert.Equal(OwnershipKind.New, Ownership.Resolve(new IncomingRelease(12, Guid.NewGuid(), "g2"), [owned]).Kind);
    }

    [Fact]
    public void Adding_a_copy_closes_the_open_wishlist_entry()
    {
        var release = Build.Release("A");
        var open = new WishlistEntry { AddedAt = new DateTime(2026, 1, 1) };
        var bought = new WishlistEntry { AddedAt = new DateTime(2025, 1, 1), BoughtAt = new DateTime(2025, 6, 1) };
        release.WishlistEntries.AddRange([open, bought]);
        var now = new DateTime(2026, 12, 9);

        Ownership.AddCopy(release, Build.Copy(added: default), now);

        Assert.Equal(now, open.BoughtAt);
        Assert.Equal(new DateTime(2025, 6, 1), bought.BoughtAt);
        Assert.Single(release.Copies);
    }

    [Fact]
    public void Library_shows_one_tile_per_album_group_with_a_copies_badge()
    {
        var first = Build.Release("Harbour Lights", groupId: "discogs-master:5", discogsId: 10);
        first.Copies.Add(Build.Copy(added: new DateTime(2026, 1, 1)));
        var repress = Build.Release("Harbour Lights", groupId: "discogs-master:5", discogsId: 11);
        repress.Copies.Add(Build.Copy(added: new DateTime(2026, 2, 1)));
        var other = Build.Release("Salt & Static", groupId: "discogs-master:6");
        other.Copies.Add(Build.Copy());
        other.Media.Add(Build.Medium(1, "LP", ("A1", 100)));
        other.Media.Add(Build.Medium(2, "LP", ("C1", 100)));
        var wishlistOnly = Build.Release("Wanted");

        var tiles = LibraryTiles.Build([first, repress, other, wishlistOnly]);

        Assert.Equal(2, tiles.Count);
        var harbour = tiles.Single(t => t.GroupKey == "discogs-master:5");
        Assert.Equal("2 copies", harbour.CopiesBadge);
        Assert.Same(first, harbour.Primary);
        Assert.Equal("2LP", tiles.Single(t => t.GroupKey == "discogs-master:6").MultiDiscBadge);
    }
}
