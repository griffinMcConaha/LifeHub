using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class CollectionValuationTests
{
    private static readonly DateTime Week1 = new(2026, 11, 1);
    private static readonly DateTime Week2 = new(2026, 11, 8);

    private static Copy CopyWithPrices(MediaCondition? grade, params PriceSnapshot[] snapshots)
    {
        var release = Build.Release("R" + snapshots.Length);
        release.PriceSnapshots.AddRange(snapshots);
        var copy = Build.Copy(grade);
        copy.Release = release;
        release.Copies.Add(copy);
        return copy;
    }

    private static PriceSnapshot Snap(DateTime at, decimal? low = null, decimal? suggested = null, MediaCondition? condition = null) =>
        new() { Source = "Discogs", CheckedAt = at, Low = low, Suggested = suggested, Condition = condition };

    [Fact]
    public void Each_copy_ranges_from_lowest_listing_to_suggested_for_its_grade()
    {
        var copy = CopyWithPrices(MediaCondition.VeryGoodPlus,
            Snap(Week2, low: 18m),
            Snap(Week2, suggested: 31m, condition: MediaCondition.VeryGoodPlus),
            Snap(Week2, suggested: 45m, condition: MediaCondition.NearMint));

        var result = CollectionValuation.Estimate([copy]);

        Assert.Equal(18m, result.Low);
        Assert.Equal(31m, result.High);
        Assert.Equal(["Discogs"], result.Sources);
    }

    [Fact]
    public void The_latest_snapshot_wins()
    {
        var copy = CopyWithPrices(MediaCondition.VeryGood,
            Snap(Week1, low: 10m), Snap(Week2, low: 14m),
            Snap(Week1, suggested: 20m, condition: MediaCondition.VeryGood),
            Snap(Week2, suggested: 22m, condition: MediaCondition.VeryGood));

        var result = CollectionValuation.Estimate([copy]);

        Assert.Equal((14m, 22m), (result.Low, result.High));
        Assert.Equal(Week2, result.NewestCheck);
    }

    [Fact]
    public void Ungraded_and_unpriced_copies_are_counted_not_guessed()
    {
        var valued = CopyWithPrices(MediaCondition.NearMint, Snap(Week2, low: 30m), Snap(Week2, suggested: 50m, condition: MediaCondition.NearMint));
        var ungraded = CopyWithPrices(null, Snap(Week2, low: 99m));
        var unpriced = CopyWithPrices(MediaCondition.Good);

        var result = CollectionValuation.Estimate([valued, ungraded, unpriced]);

        Assert.Equal((30m, 50m), (result.Low, result.High));
        Assert.Equal(2, result.NotValued.Count);
        Assert.Contains(result.NotValued, n => n.Copy == ungraded && n.Reason == NotValuedReason.NeedsGrading);
        Assert.Contains(result.NotValued, n => n.Copy == unpriced && n.Reason == NotValuedReason.NoPrice);
    }

    [Fact]
    public void A_single_figure_gives_a_point_range()
    {
        var copy = CopyWithPrices(MediaCondition.VeryGoodPlus, Snap(Week2, low: 12m));
        var result = CollectionValuation.Estimate([copy]);
        Assert.Equal((12m, 12m), (result.Low, result.High));
    }

    [Fact]
    public void Top_valuable_orders_by_the_high_end()
    {
        var cheap = CopyWithPrices(MediaCondition.VeryGood, Snap(Week2, low: 5m));
        var dear = CopyWithPrices(MediaCondition.VeryGood, Snap(Week2, low: 60m), Snap(Week2, suggested: 80m, condition: MediaCondition.VeryGood));
        var result = CollectionValuation.Estimate([cheap, dear]);
        Assert.Same(dear, result.TopValuable(1)[0].Copy);
        Assert.Equal((65m, 85m), (result.Low, result.High));
    }

    [Fact]
    public void Ungraded_copies_sum_their_latest_lowest_listing_separately()
    {
        var graded = CopyWithPrices(MediaCondition.NearMint, Snap(Week2, low: 30m));
        var a = CopyWithPrices(null, Snap(Week1, low: 8m), Snap(Week2, low: 10m));
        var b = CopyWithPrices(null, Snap(Week2, low: 25m));
        var noListing = CopyWithPrices(null, Snap(Week2, suggested: 40m, condition: MediaCondition.VeryGood));

        var result = CollectionValuation.Estimate([graded, a, b, noListing]);

        Assert.Equal((30m, 30m), (result.Low, result.High));
        Assert.Equal(35m, result.Ungraded.Total);
        Assert.Equal(2, result.Ungraded.Count);
        Assert.Equal(Week2, result.Ungraded.NewestCheck);
    }

    [Fact]
    public void No_ungraded_listings_means_none()
    {
        var result = CollectionValuation.Estimate([CopyWithPrices(null)]);
        Assert.False(result.Ungraded.HasAny);
    }

    [Fact]
    public void No_prices_at_all_is_not_zero_it_is_nothing()
    {
        var result = CollectionValuation.Estimate([CopyWithPrices(MediaCondition.Good)]);
        Assert.False(result.HasAny);
        Assert.Null(result.Currency);
    }
}
