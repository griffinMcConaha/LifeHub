using LifeHub.Core.Common;

namespace LifeHub.Core.Finance;

public sealed record FinanceAction(string Key, string Title, string Detail, string Href, string TaskTitle);
public sealed record GoalRunway(FinanceGoal Goal, decimal Remaining, int? Months);

/// <summary>Evidence-based review actions. Reading a review never changes the sheet or adds tasks.</summary>
public static class FinanceReview
{
    public static IReadOnlyList<FinanceAction> Actions(FinanceSnapshot s, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (s.Failed) return [];
        var actions = new List<FinanceAction>();
        var uncategorized = s.Transactions.Count(t => t.NeedsCategory);
        if (uncategorized > 0)
            actions.Add(new("categories", "Finish categorizing", $"{uncategorized} transactions need a category.", "/finance#to-review", "Categorize transactions in LifeHub"));
        var overdue = FinanceViews.BillsDue(s, today, 0).Where(b => b.DueDate < today).ToList();
        if (overdue.Count > 0)
            actions.Add(new("overdue", "Check overdue bill records", $"{overdue.Count} bill records are past due and not marked paid. Check the actual payment before updating the sheet.", "/finance/recurring", "Check overdue bill records and confirm payments"));
        var stale = s.Accounts.Where(a => a.AsOf is null || a.AsOf < today.AddDays(-7)).ToList();
        if (stale.Count > 0)
            actions.Add(new("balances", "Refresh account balances", $"{stale.Count} balances have no date or are over 7 days old: {string.Join(", ", stale.Select(a => a.Name))}.", "/finance", "Refresh account balances and dates in the budget sheet"));
        var forecast = MoneyPatterns.Forecast(s, today);
        if (forecast.HasChecking && forecast.GetsThin)
            actions.Add(new("cushion", "Review the checking cushion", $"The 30-day forecast reaches {Dollars.Exact(forecast.Lowest)} on {forecast.LowestOn:MMM d}. Unscheduled card payments and everyday spending may reduce it further.", "/finance/cashflow", "Review the 30-day checking forecast"));
        if (forecast.BillsWithoutAmount > 0)
            actions.Add(new("amounts", "Fill missing bill amounts", $"{forecast.BillsWithoutAmount} bills are excluded from the forecast because their amounts are missing.", "/finance/recurring", "Fill missing bill amounts in the budget sheet"));
        foreach (var charge in MoneyPatterns.UnusualCharges(s, today).Take(5))
            actions.Add(new($"charge:{charge.Transaction.SheetRow}", "Check " + charge.Transaction.Description,
                Dollars.Exact(charge.Transaction.Amount) + ": " + charge.Reason,
                "/finance/transactions?q=" + Uri.EscapeDataString(charge.Transaction.Description),
                "Review charge: " + charge.Transaction.Description));
        foreach (var charge in MoneyPatterns.RepeatingCharges(s, today).Where(r => r.Untracked || r.PriceChanged).Take(5))
            actions.Add(new("recurring:" + charge.Key + ":" + charge.Account, "Review " + charge.Name,
                $"{Dollars.Exact(charge.Amount)}, {charge.Cadence.ToString().ToLowerInvariant()}. " + (charge.Untracked ? "No active match in the recurring table or bill calendar; review existing stopped or other-account entries before adding." : "The latest amount changed."),
                "/finance/recurring", "Review recurring charge: " + charge.Name));
        return actions;
    }

    /// <summary>A contribution-only projection: no assumed returns, interest, raises or future withdrawals.</summary>
    public static GoalRunway Runway(FinanceGoal goal)
    {
        ArgumentNullException.ThrowIfNull(goal);
        var remaining = Math.Max(0, goal.Target - goal.Allocated);
        var months = remaining == 0 ? 0m : goal.MonthlyPlan is > 0 ? Math.Ceiling(remaining / goal.MonthlyPlan.Value) : (decimal?)null;
        return new(goal, remaining, months is >= 0 and <= 1200 ? (int)months.Value : null);
    }
}
