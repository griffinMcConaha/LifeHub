using System.Text.RegularExpressions;

namespace LifeHub.Core.Finance;

public enum PaceStatus
{
    /// <summary>No spending plan to compare with (the sheet has no Dashboard tab).</summary>
    NoPlan,
    OnTrack,
    /// <summary>Spending is running more than a tenth of the plan ahead of an even pace through the month.</summary>
    Ahead,
    Over,
}

/// <summary>
/// What the Finance page leads with (decision 081): how much is left to spend this month and whether
/// that's on pace. Taken from the sheet's own Dashboard tiles when it has them, so LifeHub and the
/// sheet say the same thing; otherwise from the month's transactions, with no plan.
/// </summary>
public sealed partial record MonthHeadline(
    DateOnly Month,
    decimal Spent,
    decimal? Plan,
    decimal? LeftToSpend,
    int DaysLeft,
    double MonthElapsed,
    PaceStatus Status,
    decimal? CheckingAfterBills)
{
    /// <summary>What an even pace would have spent by today.</summary>
    public decimal? EvenPace => Plan is { } p ? Math.Round(p * (decimal)MonthElapsed, 2) : null;

    public decimal? PerDay => LeftToSpend is { } left && left > 0 && DaysLeft > 0 ? left / DaysLeft : null;

    public static MonthHeadline For(FinanceSnapshot snapshot, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var month = new DateOnly(today.Year, today.Month, 1);
        var days = DateTime.DaysInMonth(today.Year, today.Month);
        var daysLeft = days - today.Day + 1;
        var elapsed = Math.Clamp(today.Day / (double)days, 0, 1);

        var spentTile = snapshot.Figure("Spent so far");
        var spent = spentTile?.Money ?? FinanceViews.Month(snapshot, today).Spent;
        decimal? plan = null;
        if (spentTile?.Note is { } note && PlanNote().Match(note) is { Success: true } m && SheetValues.Money(m.Groups["a"].Value) is { } gap)
            plan = m.Groups["dir"].Value.Equals("under", StringComparison.OrdinalIgnoreCase) ? spent + gap : spent - gap;
        var left = snapshot.Figure("Left to spend")?.Money ?? (plan is { } p ? p - spent : null);

        var status = plan switch
        {
            null or <= 0 => PaceStatus.NoPlan,
            { } p2 when spent > p2 => PaceStatus.Over,
            { } p3 when (double)(spent / p3) > elapsed + 0.10 => PaceStatus.Ahead,
            _ => PaceStatus.OnTrack,
        };
        return new MonthHeadline(month, spent, plan, left, daysLeft, elapsed, status, snapshot.Figure("Checking after bills")?.Money);
    }

    /// <summary>The oldest "as of" date among the cash accounts, when it's more than a week old: balances to refresh.</summary>
    public static DateOnly? StaleBalancesSince(FinanceSnapshot snapshot, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var oldest = snapshot.Accounts
            .Where(a => a.Balance != 0 && a.AsOf is not null && FinanceViews.GroupOf(a) == "Cash")
            .Select(a => a.AsOf!.Value)
            .DefaultIfEmpty()
            .Min();
        return oldest != default && today.DayNumber - oldest.DayNumber > 7 ? oldest : null;
    }

    [GeneratedRegex(@"(?<a>\$[\d,]+(?:\.\d{2})?)\s+(?<dir>under|over)\s+(?:the\s+)?(?:spending\s+)?plan", RegexOptions.IgnoreCase)]
    private static partial Regex PlanNote();
}
