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
/// that's on pace. Uses the sheet's overall spending summary only when its selected month is known.
/// The separate discretionary tile never supplies the overall plan remainder.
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
    public bool IsCurrentMonth { get; init; }
    public bool IsComplete { get; init; }
    public bool PeriodUnknown { get; init; }
    public decimal? DiscretionaryLeft { get; init; }

    /// <summary>What an even pace would have spent by today.</summary>
    public decimal? EvenPace => Plan is { } p ? Math.Round(p * (decimal)MonthElapsed, 2) : null;

    public decimal? PerDay => IsCurrentMonth && LeftToSpend is { } left && left > 0 && DaysLeft > 0 ? left / DaysLeft : null;

    public static MonthHeadline For(FinanceSnapshot snapshot, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        // A summary selected in the sheet can be a closed month. Its read timestamp does not
        // establish the month, and the discretionary "Left to spend" tile is a different measure.
        var calendarMonth = new DateOnly(today.Year, today.Month, 1);
        var month = snapshot.DashboardMonth ?? calendarMonth;
        var current = month == calendarMonth;
        var days = DateTime.DaysInMonth(month.Year, month.Month);
        var daysLeft = current ? days - today.Day + 1 : month < calendarMonth ? 0 : days;
        var elapsed = current ? Math.Clamp(today.Day / (double)days, 0, 1) : month < calendarMonth ? 1d : 0d;
        var spentTile = snapshot.DashboardMonth is not null ? snapshot.Figure("Spent so far") : null;
        var spent = spentTile?.Money ?? FinanceViews.Month(snapshot, month).Spent;
        decimal? plan = null, left = null;
        if (spentTile?.Money is not null && spentTile.Note is { } note && PlanNote().Match(note) is { Success: true } m && SheetValues.Money(m.Groups["a"].Value) is { } gap)
        {
            left = m.Groups["dir"].Value.Equals("under", StringComparison.OrdinalIgnoreCase) ? gap : -gap;
            plan = spent + left;
        }

        var status = plan switch
        {
            null or <= 0 => PaceStatus.NoPlan,
            { } p2 when spent > p2 => PaceStatus.Over,
            { } p3 when current && (double)(spent / p3) > elapsed + 0.10 => PaceStatus.Ahead,
            _ => PaceStatus.OnTrack,
        };
        return new MonthHeadline(month, spent, plan, left, daysLeft, elapsed, status, snapshot.Figure("Checking after bills")?.Money)
        { IsCurrentMonth = current, IsComplete = month < calendarMonth,
            DiscretionaryLeft = snapshot.DashboardMonth is not null ? snapshot.Figure("Left to spend")?.Money : null,
            PeriodUnknown = snapshot.DashboardMonth is null && snapshot.Figures.Count > 0 };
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
