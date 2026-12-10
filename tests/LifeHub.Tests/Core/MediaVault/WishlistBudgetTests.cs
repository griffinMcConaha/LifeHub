using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Tests.Core.MediaVault;

public sealed class WishlistBudgetTests
{
    [Fact]
    public void Priority_comes_first_then_streaming_then_price_and_a_cheaper_record_can_still_fit()
    {
        BudgetItem[] items =
        [
            new(1, "Chambres", WishlistPriority.Medium, 0, 40m),
            new(2, "Second Kettle", WishlistPriority.High, 6, 30m),
            new(3, "Rust Belt Hymnal", WishlistPriority.Low, 0, 20m),
            new(4, "Monsoon Letters", WishlistPriority.Medium, 7, 45m),
            new(5, "Unpriced", WishlistPriority.High, 0, null),
        ];

        var plan = WishlistBudget.Plan(items, 100m);

        // High first (30), then Medium by streaming: Monsoon (45) fits, Chambres (40) doesn't; Rust Belt (20) still fits.
        Assert.Equal(["Second Kettle", "Monsoon Letters", "Rust Belt Hymnal"], plan.Picks.Select(p => p.Title));
        Assert.Equal(95m, plan.Total);
        Assert.Equal(5m, plan.Left);
        Assert.Equal("Unpriced", Assert.Single(plan.NoPrice).Title);
    }

    [Fact]
    public void A_budget_too_small_for_anything_picks_nothing() =>
        Assert.Empty(WishlistBudget.Plan([new BudgetItem(1, "A", WishlistPriority.High, 0, 25m)], 10m).Picks);
}
