using System.Globalization;
using LifeHub.Core.Finance;
using LifeHub.Core.LifeOs;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Core.Insights;

/// <summary>How a card reads: something going well, something worth a look, or just useful to know.</summary>
public enum InsightTone { Watch, Good, Info }

/// <summary>
/// One observation. <see cref="Key"/> names the rule and the period it covers, so a dismissed card
/// comes back when a new period shows the same thing. <see cref="Basis"/> says what it was worked out from.
/// </summary>
public sealed record InsightCard(string Key, string Module, InsightTone Tone, string Title, string Body, string Basis, string Href, string LinkText);

/// <summary>What the rules read. A module that isn't available is null and its rules stay quiet.</summary>
public sealed record InsightInputs(
    DateOnly Today,
    DateTime NowUtc,
    TimeZoneInfo Zone,
    IReadOnlyList<LifeTask> Tasks,
    IReadOnlyList<CheckIn> CheckIns,
    IReadOnlyList<Habit> Habits,
    int CapacityMinutes,
    FinanceSnapshot? Finance,
    IReadOnlyList<LibraryTile>? Library);

/// <summary>
/// Rule-based observations across modules. Each rule needs a minimum amount of data before it says
/// anything and states the numbers it used. Worked out on every read; nothing here is stored.
/// </summary>
public static class InsightRules
{
    public const string LifeOs = "lifeos";
    public const string Finance = "finance";
    public const string Media = "media";

    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    public static IReadOnlyList<InsightCard> All(InsightInputs input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var cards = new List<InsightCard?>
        {
            SleepAndTasks(input),
            Overplanning(input),
            Lingering(input),
        };
        cards.AddRange(HabitTrends(input));
        if (input.Finance is { } f)
        {
            cards.AddRange(CategoryPace(f, input.Today));
            cards.Add(NetWorthTrend(f));
            cards.AddRange(GoalPace(f, input.Today));
        }
        if (input.Library is { } lib)
        {
            cards.Add(Unplayed(lib, input.NowUtc));
            cards.Add(ListeningThisMonth(lib, input.NowUtc, input.Zone));
        }
        return [.. cards.OfType<InsightCard>().OrderBy(c => c.Tone)];
    }

    // ---------- LifeOS ----------

    public const int MinSleepDays = 14;
    public const int MinDaysPerSide = 5;

    /// <summary>Tasks finished on days after 7+ hours of sleep, against days after less. Last 60 days.</summary>
    public static InsightCard? SleepAndTasks(InsightInputs input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var from = input.Today.AddDays(-60);
        var days = input.CheckIns.Where(c => c.SleepHours is not null && c.Date >= from && c.Date < input.Today).ToList();
        if (days.Count < MinSleepDays) return null;

        var doneByDay = input.Tasks.Where(t => t.State == TaskState.Done && t.CompletedAt is not null)
            .GroupBy(t => LifeOsViews.LocalDate(t.CompletedAt!.Value, input.Zone))
            .ToDictionary(g => g.Key, g => g.Count());
        double Avg(IEnumerable<CheckIn> set) => set.Average(c => doneByDay.GetValueOrDefault(c.Date));

        var rested = days.Where(c => c.SleepHours >= 7).ToList();
        var short_ = days.Where(c => c.SleepHours < 7).ToList();
        if (rested.Count < MinDaysPerSide || short_.Count < MinDaysPerSide) return null;
        double high = Avg(rested), low = Avg(short_);
        if (Math.Abs(high - low) < 0.5 || Math.Max(high, low) < 1.3 * Math.Min(high, low)) return null;

        var basis = $"{days.Count} check-ins with sleep since {days.Min(c => c.Date).ToString("MMM d", Us)}: {rested.Count} nights of 7+ hours, {short_.Count} shorter. A pattern, not proof.";
        var key = $"lifeos.sleep-tasks.{input.Today:yyyy-MM}";
        return high > low
            ? new(key, LifeOs, InsightTone.Good, "More tasks finished after longer sleep",
                $"After 7+ hours of sleep you finished {high.ToString("0.0", Us)} tasks a day on average; after less, {low.ToString("0.0", Us)}.", basis, "/lifeos", "Today")
            : new(key, LifeOs, InsightTone.Info, "More tasks finished after shorter sleep",
                $"After less than 7 hours of sleep you finished {low.ToString("0.0", Us)} tasks a day on average; after 7+ hours, {high.ToString("0.0", Us)}.", basis, "/lifeos", "Today");
    }

    /// <summary>Days in the last week planned past that day's capacity.</summary>
    public static InsightCard? Overplanning(InsightInputs input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var checkIns = input.CheckIns.ToDictionary(c => c.Date);
        var over = new List<int>();
        var planned = 0;
        for (var d = input.Today.AddDays(-7); d < input.Today; d = d.AddDays(1))
        {
            var day = input.Tasks.Where(t => t.PlannedFor == d && t.State != TaskState.Dropped).ToList();
            if (day.Count == 0) continue;
            planned++;
            var minutes = day.Sum(t => t.EstimateMinutes ?? LifeOsViews.DefaultEstimate);
            var capacity = LifeOsViews.Capacity([], input.CapacityMinutes, checkIns.GetValueOrDefault(d)).CapacityMinutes;
            if (minutes > capacity) over.Add(minutes - capacity);
        }
        if (over.Count < 3) return null;
        return new($"lifeos.overplanning.{LifeOsViews.WeekStart(input.Today):yyyy-MM-dd}", LifeOs, InsightTone.Watch,
            $"Planned past your capacity {over.Count} of the last 7 days",
            $"By {LifeOsViews.Duration((int)over.Average())} on average. Plan less per day, or adjust your daily capacity in Settings.",
            $"{planned} planned days, task estimates (30 min when blank) against each day's capacity after the check-in.",
            "/lifeos", "Today");
    }

    /// <summary>Open tasks planned or due more than a week ago.</summary>
    public static InsightCard? Lingering(InsightInputs input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var cutoff = input.Today.AddDays(-7);
        var stale = input.Tasks
            .Where(t => t.IsOpen && t.State is not (TaskState.Someday or TaskState.Waiting) && (t.PlannedFor < cutoff || t.DueDate < cutoff))
            .OrderBy(t => t.DueDate ?? t.PlannedFor)
            .ToList();
        if (stale.Count < 2) return null;
        var names = string.Join(", ", stale.Take(3).Select(t => "“" + t.Title + "”")) + (stale.Count > 3 ? $" and {stale.Count - 3} more" : "");
        return new($"lifeos.lingering.{LifeOsViews.WeekStart(input.Today):yyyy-MM-dd}", LifeOs, InsightTone.Watch,
            $"{stale.Count} tasks have been waiting over a week",
            $"{names}. Plan them, move them to Someday, or drop them.",
            "Open tasks whose planned or due date is more than 7 days ago.",
            "/lifeos/board", "Board");
    }

    /// <summary>Habits whose last two weeks differ from the two before by 4 or more days.</summary>
    public static IEnumerable<InsightCard> HabitTrends(InsightInputs input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var week = LifeOsViews.WeekStart(input.Today);
        var cards = new List<(int Diff, InsightCard Card)>();
        foreach (var h in input.Habits.Where(h => !h.Archived))
        {
            if (LifeOsViews.LocalDate(h.CreatedAt, input.Zone) > input.Today.AddDays(-28)) continue;
            int Count(int fromAgo, int toAgo) => h.Logs.Count(l => l.Date >= input.Today.AddDays(-fromAgo) && l.Date <= input.Today.AddDays(-toAgo));
            int recent = Count(14, 1), before = Count(28, 15);
            var diff = recent - before;
            if (Math.Abs(diff) < 4) continue;
            var up = diff > 0;
            cards.Add((Math.Abs(diff), new($"lifeos.habit.{h.Id}.{week:yyyy-MM-dd}", LifeOs, up ? InsightTone.Good : InsightTone.Watch,
                up ? $"{h.Name}: picking up" : $"{h.Name}: slipping",
                $"{recent} of the last 14 days, {(up ? "up" : "down")} from {before} in the two weeks before.",
                "Your habit marks for the last 28 days.", "/lifeos/habits", "Habits")));
        }
        return cards.OrderByDescending(c => c.Diff).Take(2).Select(c => c.Card);
    }

    // ---------- Finance ----------

    /// <summary>
    /// Categories spending faster this month than by the same day in the last three months. Amounts are
    /// what actually went out: the sheet's Net spending, so reimbursements (Refund rows) come off, and a
    /// row counts in its Spending Month (a bill dated the 30th that the sheet puts in next month counts there).
    /// </summary>
    public static IEnumerable<InsightCard> CategoryPace(FinanceSnapshot f, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(f);
        var day = today.Day;
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        IEnumerable<FinanceTransaction> InMonth(DateOnly month) => f.Transactions
            .Where(t => t.NetSpending is { } n && n != 0 && t.Category is not null && !t.NeedsCategory
                && (t.SpendingMonth ?? new DateOnly(t.Date.Year, t.Date.Month, 1)) == month
                && (t.Date < month ? 1 : t.Date.Day) <= Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)));
        Dictionary<string, (decimal Net, decimal PaidBack)> ToDate(DateOnly month) => InMonth(month)
            .GroupBy(t => t.Category!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (g.Sum(t => t.NetSpending!.Value), -g.Where(t => t.NetSpending < 0).Sum(t => t.NetSpending!.Value)),
                StringComparer.OrdinalIgnoreCase);

        var past = Enumerable.Range(1, 3).Select(i => thisMonth.AddMonths(-i))
            .Where(m => f.Transactions.Any(t => t.Date.Year == m.Year && t.Date.Month == m.Month))
            .Select(ToDate).ToList();
        if (past.Count < 2 || day < 5) return [];

        var now = ToDate(thisMonth);
        return now
            .Select(kv => (Category: kv.Key, Now: kv.Value.Net, kv.Value.PaidBack, Usual: past.Average(p => p.GetValueOrDefault(kv.Key).Net)))
            .Where(x => x.Now >= x.Usual * 1.25m && x.Now - x.Usual >= 50)
            .OrderByDescending(x => x.Now - x.Usual)
            .Take(2)
            .Select(x => new InsightCard($"finance.pace.{x.Category.ToLowerInvariant()}.{today:yyyy-MM}", Finance, InsightTone.Watch,
                $"{x.Category} is ahead of its usual pace",
                $"{Money(x.Now)} out so far this month{(x.PaidBack > 0 ? $" after {Money(x.PaidBack)} paid back" : "")}{(x.Usual < 1 ? $", with nothing by the {Insights.ReminderRules.Ordinal(day)} in recent months." : $", against about {Money(x.Usual)} by the {Insights.ReminderRules.Ordinal(day)} in recent months.")}",
                $"Net spending in {x.Category} through day {day} (reimbursements subtracted), compared with the average of the last {past.Count} months.",
                $"/finance/transactions?category={Uri.EscapeDataString(x.Category)}&month={today:yyyy-MM}", "Transactions"));
    }

    /// <summary>Net worth across the last three month-end snapshots in the sheet.</summary>
    public static InsightCard? NetWorthTrend(FinanceSnapshot f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var snaps = f.NetWorth.OrderBy(s => s.Month).ToList();
        if (snaps.Count < 4) return null;
        var last = snaps[^1];
        var then = snaps[^4];
        var change = last.NetWorth - then.NetWorth;
        if (Math.Abs(change) < 100) return null;
        var up = change > 0;
        return new($"finance.networth.{last.Month:yyyy-MM}", Finance, up ? InsightTone.Good : InsightTone.Watch,
            $"Net worth {(up ? "up" : "down")} {Money(Math.Abs(change))} over three months",
            $"From {Money(then.NetWorth)} at the end of {then.Month.ToString("MMMM", Us)} to {Money(last.NetWorth)} at the end of {last.Month.ToString("MMMM", Us)}.",
            "Month-end snapshots in your budget sheet's Net Worth History.", "/finance", "Finance");
    }

    /// <summary>When goals with a monthly plan will be reached at that rate.</summary>
    public static IEnumerable<InsightCard> GoalPace(FinanceSnapshot f, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(f);
        return f.Goals
            .Where(g => g.MonthlyPlan > 0 && g.Target > g.Allocated)
            .Select(g => (Goal: g, Months: (int)Math.Ceiling((g.Target - g.Allocated) / g.MonthlyPlan!.Value)))
            .Where(x => x.Months <= 120)
            .OrderBy(x => x.Months)
            .Take(2)
            .Select(x => new InsightCard($"finance.goal.{x.Goal.Name.ToLowerInvariant()}.{today:yyyy-MM}", Finance, InsightTone.Info,
                $"{x.Goal.Name}: about {(x.Months == 1 ? "1 month" : $"{x.Months} months")} to go",
                $"{Money(x.Goal.Target - x.Goal.Allocated)} left at {Money(x.Goal.MonthlyPlan!.Value)} a month reaches {Money(x.Goal.Target)} around {today.AddMonths(x.Months).ToString("MMMM yyyy", Us)}.",
                "The goal's target, amount set aside and monthly plan in your sheet.", "/finance", "Finance"));
    }

    // ---------- MediaVault ----------

    /// <summary>Records owned for six months and not played for a year (or ever).</summary>
    public static InsightCard? Unplayed(IReadOnlyList<LibraryTile> tiles, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var quiet = tiles
            .Where(t => t.Primary.MediaType == MediaType.Music && t.LastAddedAt <= nowUtc.AddDays(-180)
                && (t.Plays.LastPlayedAt is null || t.Plays.LastPlayedAt <= nowUtc.AddDays(-365)))
            .OrderBy(t => t.Plays.LastPlayedAt ?? DateTime.MinValue).ThenBy(t => t.LastAddedAt)
            .ToList();
        if (quiet.Count < 3) return null;
        var pick = quiet[0].Primary;
        return new($"media.unplayed.{nowUtc:yyyy-MM}", Media, InsightTone.Info,
            $"{quiet.Count} records haven't been played in a year",
            $"Longest unplayed: {pick.Title} by {pick.ArtistDisplay}.",
            "Music you've owned for 6+ months with no play logged in the last 12.", "/media", "Library");
    }

    /// <summary>Plays logged this month and the artist heard most.</summary>
    public static InsightCard? ListeningThisMonth(IReadOnlyList<LibraryTile> tiles, DateTime nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), zone);
        var plays = tiles
            .SelectMany(t => t.Releases.SelectMany(r => r.Plays).Select(p => (Tile: t, Local: TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(p.PlayedAt, DateTimeKind.Utc), zone))))
            .Where(x => x.Local.Year == local.Year && x.Local.Month == local.Month)
            .ToList();
        if (plays.Count < 5) return null;
        var top = plays.GroupBy(x => x.Tile.Primary.ArtistDisplay, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First();
        return new($"media.month.{local:yyyy-MM}", Media, InsightTone.Good,
            $"{plays.Count} records played this month",
            $"Most often {top.Key} ({top.Count()} {(top.Count() == 1 ? "play" : "plays")}).",
            $"Plays logged since {local.ToString("MMMM", Us)} 1.", "/media/played", "Played");
    }

    private static string Money(decimal value) => (value < 0 ? "−$" : "$") + Math.Abs(Math.Round(value)).ToString("N0", Us);
}
