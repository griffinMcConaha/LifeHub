using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>One wishlist entry as the budget planner sees it.</summary>
public sealed record BudgetItem(int Id, string Title, WishlistPriority Priority, int SpotifyScore, decimal? Price);

/// <summary>What fits: the picks in buying order, their total, and what couldn't be priced.</summary>
public sealed record BudgetPlan(IReadOnlyList<BudgetItem> Picks, decimal Total, decimal Left, IReadOnlyList<BudgetItem> NoPrice);

/// <summary>
/// "Plan a shop" on the wishlist (decision 044): with a budget, the order to buy in. Highest
/// priority first, then what you stream most, then the cheaper one; anything that doesn't fit
/// what's left is skipped so a cheaper record further down can still fit. A plan, not a purchase.
/// </summary>
public static class WishlistBudget
{
    public static BudgetPlan Plan(IEnumerable<BudgetItem> items, decimal budget)
    {
        ArgumentNullException.ThrowIfNull(items);
        var all = items.ToList();
        var picks = new List<BudgetItem>();
        var left = Math.Max(0, budget);
        foreach (var item in all
            .Where(i => i.Price is > 0)
            .OrderByDescending(i => i.Priority)
            .ThenByDescending(i => i.SpotifyScore)
            .ThenBy(i => i.Price)
            .ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            if (item.Price!.Value > left) continue;
            picks.Add(item);
            left -= item.Price.Value;
        }
        return new BudgetPlan(picks, picks.Sum(p => p.Price!.Value), left, [.. all.Where(i => i.Price is not > 0)]);
    }
}
