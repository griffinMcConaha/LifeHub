using LifeHub.Core.Finance;
using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.Insights;

public sealed class InsightRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);
    private static readonly DateTime Now = new(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc);

    private static InsightInputs Inputs(
        IEnumerable<LifeTask>? tasks = null, IEnumerable<CheckIn>? checkIns = null, IEnumerable<Habit>? habits = null,
        FinanceSnapshot? finance = null, IReadOnlyList<LibraryTile>? library = null, int capacity = 360) =>
        new(Today, Now, TimeZoneInfo.Utc, [.. tasks ?? []], [.. checkIns ?? []], [.. habits ?? []], capacity, finance, library);

    private static LifeTask Done(DateOnly day) =>
        new() { Title = "t", State = TaskState.Done, CompletedAt = day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc) };

    // ---------- Sleep ----------

    [Fact]
    public void Sleep_card_compares_rested_days_with_short_ones()
    {
        var checkIns = new List<CheckIn>();
        var tasks = new List<LifeTask>();
        for (var i = 1; i <= 16; i++)
        {
            var d = Today.AddDays(-i);
            var rested = i % 2 == 0;
            checkIns.Add(new CheckIn { Date = d, SleepHours = rested ? 7.5m : 6m });
            for (var n = 0; n < (rested ? 3 : 1); n++) tasks.Add(Done(d));
        }
        var card = InsightRules.SleepAndTasks(Inputs(tasks, checkIns))!;
        Assert.Equal(InsightTone.Good, card.Tone);
        Assert.Contains("3.0 tasks a day", card.Body, StringComparison.Ordinal);
        Assert.Contains("1.0", card.Body, StringComparison.Ordinal);
        Assert.Equal("lifeos.sleep-tasks.2026-12", card.Key);
    }

    [Fact]
    public void Sleep_card_needs_two_weeks_and_both_kinds_of_night()
    {
        var few = Enumerable.Range(1, 10).Select(i => new CheckIn { Date = Today.AddDays(-i), SleepHours = i % 2 == 0 ? 8 : 5 });
        Assert.Null(InsightRules.SleepAndTasks(Inputs(checkIns: few)));
        var allRested = Enumerable.Range(1, 20).Select(i => new CheckIn { Date = Today.AddDays(-i), SleepHours = 8 });
        Assert.Null(InsightRules.SleepAndTasks(Inputs(checkIns: allRested)));
    }

    // ---------- Planning ----------

    [Fact]
    public void Overplanning_counts_days_past_capacity_after_the_check_in()
    {
        var tasks = new List<LifeTask>();
        for (var i = 1; i <= 4; i++)
            tasks.Add(new LifeTask { Title = "big", PlannedFor = Today.AddDays(-i), EstimateMinutes = 300, State = TaskState.Done });
        // Energy 2 cuts a 360-minute day to 240, so a 300-minute plan is over.
        var checkIns = Enumerable.Range(1, 4).Select(i => new CheckIn { Date = Today.AddDays(-i), Energy = i <= 3 ? 2 : 4 });
        var card = InsightRules.Overplanning(Inputs(tasks, checkIns))!;
        Assert.StartsWith("Planned past your capacity 3 of the last 7 days", card.Title, StringComparison.Ordinal);
        Assert.Contains("By 1h on average", card.Body, StringComparison.Ordinal);
        Assert.Null(InsightRules.Overplanning(Inputs(tasks)));     // no check-ins: 300 of 360 fits
    }

    [Fact]
    public void Lingering_lists_old_open_tasks_but_not_someday_or_waiting()
    {
        var tasks = new[]
        {
            new LifeTask { Title = "A", State = TaskState.Next, PlannedFor = Today.AddDays(-10) },
            new LifeTask { Title = "B", State = TaskState.Next, DueDate = Today.AddDays(-20) },
            new LifeTask { Title = "C", State = TaskState.Someday, PlannedFor = Today.AddDays(-30) },
            new LifeTask { Title = "D", State = TaskState.Waiting, PlannedFor = Today.AddDays(-30) },
            new LifeTask { Title = "E", State = TaskState.Next, PlannedFor = Today.AddDays(-3) },
        };
        var card = InsightRules.Lingering(Inputs(tasks))!;
        Assert.Equal("2 tasks have been waiting over a week", card.Title);
        Assert.StartsWith("“B”, “A”.", card.Body, StringComparison.Ordinal);
        Assert.Null(InsightRules.Lingering(Inputs(tasks.Skip(1))));
    }

    [Fact]
    public void Habit_trends_need_a_four_day_change_and_four_weeks_of_history()
    {
        Habit Make(int id, int recent, int before, int ageDays) => new()
        {
            Id = id, Name = $"H{id}", CreatedAt = Now.AddDays(-ageDays),
            Logs = [.. Enumerable.Range(1, recent).Select(i => new HabitLog { Date = Today.AddDays(-i) })
                .Concat(Enumerable.Range(15, before).Select(i => new HabitLog { Date = Today.AddDays(-i) }))],
        };
        var cards = InsightRules.HabitTrends(Inputs(habits: [Make(1, 11, 5, 60), Make(2, 3, 10, 60), Make(3, 9, 7, 60), Make(4, 12, 0, 10)])).ToList();
        Assert.Equal(2, cards.Count);
        Assert.Equal("H2: slipping", cards[0].Title);      // biggest change first
        Assert.Equal(InsightTone.Watch, cards[0].Tone);
        Assert.Equal("H1: picking up", cards[1].Title);
        Assert.Equal("11 of the last 14 days, up from 5 in the two weeks before.", cards[1].Body);
    }

    // ---------- Finance ----------

    private static FinanceTransaction Spend(DateOnly date, string category, decimal amount) =>
        new(0, date, "x", amount, "Expense", category, null, null, false, true, null, amount, "Wants", null);

    private static FinanceSnapshot Money(IEnumerable<FinanceTransaction>? tx = null, IEnumerable<NetWorthSnapshot>? nw = null, IEnumerable<FinanceGoal>? goals = null) =>
        FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with { Transactions = [.. tx ?? []], NetWorth = [.. nw ?? []], Goals = [.. goals ?? []] };

    [Fact]
    public void Category_pace_flags_spending_well_ahead_of_recent_months_to_the_same_day()
    {
        var tx = new List<FinanceTransaction>();
        foreach (var m in new[] { 9, 10, 11 })
        {
            tx.Add(Spend(new DateOnly(2026, m, 3), "Dining", 100));
            tx.Add(Spend(new DateOnly(2026, m, 20), "Dining", 400));   // after the 9th: not counted
            tx.Add(Spend(new DateOnly(2026, m, 4), "Groceries", 200));
        }
        tx.Add(Spend(new DateOnly(2026, 12, 2), "Dining", 180));
        tx.Add(Spend(new DateOnly(2026, 12, 5), "Groceries", 210));    // in line: no card
        var card = Assert.Single(InsightRules.CategoryPace(Money(tx), Today));
        Assert.Equal("Dining is ahead of its usual pace", card.Title);
        Assert.Equal("$180 out so far this month, against about $100 by the 9th in recent months.", card.Body);
        Assert.Equal("/finance/transactions?category=Dining&month=2026-12", card.Href);
    }

    [Fact]
    public void Category_pace_counts_what_went_out_after_reimbursements_and_by_spending_month()
    {
        var tx = new List<FinanceTransaction>();
        foreach (var m in new[] { 9, 10, 11 }) tx.Add(Spend(new DateOnly(2026, m, 3), "Utilities", 50));
        tx.Add(Spend(new DateOnly(2026, 12, 2), "Utilities", 200));
        // Dated Nov 30 but the sheet puts it in December: counts toward December.
        tx.Add(Spend(new DateOnly(2026, 11, 30), "Utilities", 60) with { SpendingMonth = new DateOnly(2026, 12, 1) });
        // The housemate's half comes back as a Refund row with negative Net spending.
        tx.Add(new(0, new DateOnly(2026, 12, 3), "Venmo", 100, "Refund", "Utilities", null, null, false, true, new DateOnly(2026, 12, 1), -100, "Essentials", null));
        var card = Assert.Single(InsightRules.CategoryPace(Money(tx), Today));
        Assert.Equal("$160 out so far this month after $100 paid back, against about $50 by the 9th in recent months.", card.Body);
    }

    [Fact]
    public void Category_pace_with_no_past_spending_says_nothing_rather_than_zero_dollars()
    {
        var tx = new List<FinanceTransaction>();
        foreach (var m in new[] { 9, 10, 11 }) tx.Add(Spend(new DateOnly(2026, m, 3), "Dining", 10));
        tx.Add(Spend(new DateOnly(2026, 12, 2), "Car", 286));
        var card = Assert.Single(InsightRules.CategoryPace(Money(tx), Today));
        Assert.Equal("$286 out so far this month, with nothing by the 9th in recent months.", card.Body);
    }

    [Fact]
    public void Category_pace_needs_two_earlier_months()
    {
        var tx = new[] { Spend(new DateOnly(2026, 11, 3), "Dining", 10), Spend(new DateOnly(2026, 12, 3), "Dining", 500) };
        Assert.Empty(InsightRules.CategoryPace(Money(tx), Today));
    }

    [Fact]
    public void Net_worth_trend_over_three_months_and_goal_pace()
    {
        var nw = new[] { 9, 10, 11, 12 }.Select((m, i) => new NetWorthSnapshot(new DateOnly(2026, m, 1), 0, 0, 10_000 + i * 800, null));
        var trend = InsightRules.NetWorthTrend(Money(nw: nw))!;
        Assert.Equal("Net worth up $2,400 over three months", trend.Title);
        Assert.Null(InsightRules.NetWorthTrend(Money(nw: nw.Take(3))));

        var goals = new[] { new FinanceGoal("Emergency fund", 6000, 4400, 200, null, null), new FinanceGoal("Done", 100, 100, 50, null, null) };
        var goal = Assert.Single(InsightRules.GoalPace(Money(goals: goals), Today));
        Assert.Equal("Emergency fund: about 8 months to go", goal.Title);
        Assert.Contains("around August 2027", goal.Body, StringComparison.Ordinal);
    }

    // ---------- MediaVault ----------

    private static LibraryTile Tile(string title, DateTime added, params DateTime[] plays)
    {
        var r = Build.Release(title, "Artist " + title[0]);
        r.Copies.Add(Build.Copy(added: added));
        foreach (var p in plays) r.Plays.Add(new Play { PlayedAt = p });
        return new LibraryTile(title, r, [r]);
    }

    [Fact]
    public void Unplayed_records_and_this_months_listening()
    {
        var old = Now.AddDays(-400);
        var lib = new[]
        {
            Tile("Alpha", old), Tile("Beta", old, Now.AddDays(-500)), Tile("Gamma", old, Now.AddDays(-380)),
            Tile("Delta", old, Now.AddDays(-1), Now.AddDays(-2), Now.AddDays(-3)),
            Tile("Echo", Now.AddDays(-30)),
            Tile("Delta two", old, Now.AddDays(-4), Now.AddDays(-5)),
        };
        var unplayed = InsightRules.Unplayed(lib, Now)!;
        Assert.Equal("3 records haven't been played in a year", unplayed.Title);
        Assert.Equal("Longest unplayed: Alpha by Artist A.", unplayed.Body);

        var month = InsightRules.ListeningThisMonth(lib, Now, TimeZoneInfo.Utc)!;
        Assert.Equal("5 records played this month", month.Title);
        Assert.Equal("Most often Artist D (5 plays).", month.Body);
    }

    [Fact]
    public void All_puts_watch_cards_first_and_skips_missing_modules()
    {
        var tasks = new[]
        {
            new LifeTask { Title = "A", State = TaskState.Next, PlannedFor = Today.AddDays(-10) },
            new LifeTask { Title = "B", State = TaskState.Next, PlannedFor = Today.AddDays(-10) },
        };
        var nw = new[] { 9, 10, 11, 12 }.Select((m, i) => new NetWorthSnapshot(new DateOnly(2026, m, 1), 0, 0, 10_000 + i * 800, null));
        var cards = InsightRules.All(Inputs(tasks, finance: Money(nw: nw)));
        Assert.Equal([InsightTone.Watch, InsightTone.Good], cards.Select(c => c.Tone));
        Assert.Empty(InsightRules.All(Inputs()));
    }
}
