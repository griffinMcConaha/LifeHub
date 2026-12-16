using System.Globalization;
using LifeHub.Core.Calendar;
using LifeHub.Core.Finance;
using LifeHub.Core.LifeOs;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Core.Insights.Ask;

/// <summary>
/// The data a question needs. Only the parts its query reads are loaded; the rest stay empty.
/// <see cref="Finance"/> is null when no budget sheet is connected.
/// </summary>
public sealed record AskData(
    DateOnly Today,
    DateTime NowLocal,
    TimeZoneInfo Zone,
    FinanceSnapshot? Finance = null,
    IReadOnlyList<LifeTask>? Tasks = null,
    IReadOnlyList<CheckIn>? CheckIns = null,
    IReadOnlyList<Reminder>? Reminders = null,
    IReadOnlyList<LibraryTile>? Library = null,
    IReadOnlyList<Habit>? Habits = null,
    IReadOnlyList<Goal>? Goals = null,
    IReadOnlyList<Release>? Wishlist = null,
    LifeOsLogData? Logs = null,
    IReadOnlyList<LoanView>? Loans = null,
    IReadOnlyList<CalendarEntry>? Agenda = null);

/// <summary>
/// Turns a request into an answer from the owner's own rows. Every number in an answer is counted
/// here, never written by a model.
/// </summary>
public static partial class AskAnswers
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");
    public const int MaxDetails = 6;

    public static AskAnswer Answer(AskRequest request, AskData data)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(data);
        return request.Tool switch
        {
            AskTool.Spending => Spending(data, request.Range ?? AskDates.MonthOf(data.Today, data.Today), request.Category, request.Compare, request.Merchant, request.Unmatched),
            AskTool.NetWorth => NetWorth(data),
            AskTool.Bills => Bills(data, request.Range ?? new AskRange(data.Today, data.Today.AddDays(13), "the next two weeks")),
            AskTool.TasksDue => Tasks(data, request.Range ?? new AskRange(data.Today, data.Today, "today")),
            AskTool.Sleep => Sleep(data, request.Range ?? new AskRange(data.Today.AddDays(-7), data.Today.AddDays(-1), "the last 7 nights"), request.Compare),
            AskTool.Reminders => Reminders(data, request.Range ?? new AskRange(data.Today, data.Today.AddDays(6), "the next 7 days")),
            AskTool.Plays => Plays(data, request.Range, request.Artist, request.Compare),
            AskTool.Habits => Habits(data, request.Range ?? new AskRange(data.Today.AddDays(-6), data.Today, "the last 7 days"), request.Name),
            AskTool.Goals => Goals(data, request.Name),
            AskTool.Wishlist => Wishlist(data, request.Under),
            AskTool.Waiting => Waiting(data),
            AskTool.People => People(data),
            AskTool.Wins => Wins(data, request.Range ?? new AskRange(data.Today.AddMonths(-3).AddDays(1), data.Today, "the last 3 months")),
            AskTool.Decisions => Decisions(data),
            AskTool.Study => Study(data),
            AskTool.Loans => Loans(data),
            AskTool.Collection => Collection(data, request),
            AskTool.Accounts => Accounts(data, request.Name),
            AskTool.Income => Income(data, request.Range ?? AskDates.MonthOf(data.Today, data.Today)),
            AskTool.Subscriptions => Subscriptions(data),
            AskTool.Agenda => Agenda(data, request.Range ?? new AskRange(data.Today, data.Today, "today"), request.Name),
            AskTool.DraftTask => Draft(AskDraftKind.Task, request),
            AskTool.DraftReminder => Draft(AskDraftKind.Reminder, request),
            _ => Help(),
        };
    }

    public static readonly IReadOnlyList<string> Examples =
    [
        "How much did I spend on dining out this month?",
        "What's on my calendar tomorrow?",
        "How many records do I own?",
        "How much did I spend at Costco this month?",
        "How did I sleep this week?",
        "What's due today?",
        "How much is in checking?",
        "Which records haven't I played in a while?",
        "What's my collection worth?",
        "Did I spend more on groceries this month than last?",
        "How are my habits going?",
        "Am I on pace with my goals?",
        "What's on my wishlist under $30?",
        "What am I waiting on?",
        "Who should I reach out to?",
        "What were my wins this quarter?",
        "Who has my records?",
        "Remind me to call the dentist tomorrow at 9am",
        "Add a task to renew the car registration on Friday",
    ];

    public static AskAnswer Help() => new(
        "I can answer questions about your own LifeHub data, and draft a task or reminder for you to check before it's saved.",
        ["Money: spending by category, store or month, income, account balances, subscriptions, bills coming up, net worth",
         "Calendar: what's on a day or week, and when something is coming up",
         "LifeOS: what's due or planned, how you've slept, your habits and goals",
         "Reminders: what's coming up",
         "People and Journal: what you're waiting on, who to reach out to, your work wins and decisions to look back on",
         "Study: flash cards due today",
         "MediaVault: what you own, what it's worth, what's new, what you've played or never played, how often you've played an artist, your wishlist, and who has your records",
         "Comparisons: add \"than last month\" or \"vs last week\" to spending, sleep or plays",
         "Drafts: \"Remind me to…\" or \"Add a task to…\""]);

    // ---------- money ----------

    private static AskAnswer NoFinance() => AskAnswer.Plain(
        "Finance isn't connected to a budget sheet yet, so there are no real figures to answer from.", "/settings/finance", "Settings");

    public static AskAnswer Spending(AskData data, AskRange range, string? category, bool compare = false, string? merchant = null, string? unmatched = null)
    {
        if (data.Finance is not { } s) return NoFinance();
        // Whole months are read the way the sheet reads them (by spending month), so totals match the dashboard.
        IEnumerable<FinanceTransaction> rows = range.IsWholeMonth
            ? s.Transactions.Where(t => (t.SpendingMonth ?? new DateOnly(t.Date.Year, t.Date.Month, 1)) == range.From)
            : s.Transactions.Where(t => range.Contains(t.Date));
        var spending = rows.Where(t => t.NetSpending is > 0 or < 0).ToList();
        bool Mine(FinanceTransaction t) => merchant is not null ? AskLookups.IsAt(t.Description, merchant)
            : category is null || string.Equals(t.Category, category, StringComparison.OrdinalIgnoreCase);
        spending = [.. spending.Where(Mine)];
        var total = spending.Sum(t => t.NetSpending!.Value);
        var month = range.IsWholeMonth ? range.From.ToString("yyyy-MM", Us) : null;
        var href = "/finance/transactions" + Query(("q", SearchFor(merchant, spending)), ("category", merchant is null ? category : null), ("month", month));

        var what = merchant is not null ? $"at {merchant}" : category is null ? "in total" : $"on {category}";
        // Say so rather than pass a total off as the answer to "how much on coffee?".
        var lead = unmatched is not null && category is null && merchant is null ? $"I couldn't find a category or store for \u201c{unmatched}\u201d, so here's everything. " : "";
        if (spending.Count == 0)
        {
            var last = merchant is null ? null : s.Transactions.Where(t => t.NetSpending is > 0 && Mine(t) && t.Date < range.From).MaxBy(t => t.Date);
            return AskAnswer.Plain($"{lead}Nothing spent {what} {Span(range)}."
                + (last is null ? "" : $" The last time was {last.Date.ToString(last.Date.Year == data.Today.Year ? "MMM d" : "MMM d, yyyy", Us)}, {Money(last.NetSpending!.Value)}."),
                last is null ? href : "/finance/transactions" + Query(("q", SearchFor(merchant, [last]))), "Transactions");
        }

        var text = $"{lead}You spent {Money(total)} {what} {Span(range)}, across {Count(spending.Count, "transaction")}.";
        if (compare && !range.IsWholeMonth)
        {
            var prior = range.Previous();
            var prev = s.Transactions.Where(t => prior.Contains(t.Date) && t.NetSpending is > 0 or < 0 && Mine(t)).Sum(t => t.NetSpending!.Value);
            text += $" {Cap(Span(prior))} it was {Money(prev)}, so {Diff(total - prev, Money)} {(total >= prev ? "more" : "less")}.";
        }
        else if (range.IsWholeMonth)
        {
            var before = range.From.AddMonths(-1);
            var prev = s.Transactions.Where(t => (t.SpendingMonth ?? new DateOnly(t.Date.Year, t.Date.Month, 1)) == before && t.NetSpending is > 0 or < 0 && Mine(t)).Sum(t => t.NetSpending!.Value);
            var unfinished = range.To >= data.Today && range.From <= data.Today;
            if (compare && prev == 0)
                text += $" Nothing was spent {what} in {before.ToString("MMMM", Us)}.";
            else if (compare)
                text += $" {before.ToString("MMMM", Us)} was {Money(prev)}, so {Diff(total - prev, Money)} {(total >= prev ? "more" : "less")}" + (unfinished ? " with the month not over yet." : ".");
            else if (prev > 0)
                text += $" {before.ToString("MMMM", Us)} was {Money(prev)}" + (unfinished ? $" (this month isn't over yet)." : ".");
        }
        var details = category is null && merchant is null
            ? spending.GroupBy(t => t.Category ?? "Uncategorized").Select(g => (g.Key, Sum: g.Sum(t => t.NetSpending!.Value)))
                .OrderByDescending(x => x.Sum).Take(MaxDetails).Select(x => $"{x.Key}: {Money(x.Sum)}").ToList()
            : spending.OrderByDescending(t => t.NetSpending).Take(MaxDetails)
                .Select(t => $"{t.Description}: {Money(t.NetSpending!.Value)} on {t.Date.ToString("MMM d", Us)}").ToList();
        return new(text, details, href, "Transactions");
    }

    /// <summary>Words the Transactions search will find: the store as typed, or as the bank writes it ("trader joe" for "Trader Joe's").</summary>
    private static string? SearchFor(string? merchant, IReadOnlyList<FinanceTransaction> rows) =>
        merchant is null || rows.All(t => merchant.Split(' ').All(w => t.Description.Contains(w, StringComparison.OrdinalIgnoreCase)))
            ? merchant : MoneyPatterns.MerchantKey(rows[0].Description).ToLowerInvariant();

    public static AskAnswer NetWorth(AskData data)
    {
        if (data.Finance is not { } s) return NoFinance();
        var nw = FinanceViews.NetWorth(s);
        var text = $"Your net worth is {Money(nw.NetWorth)}: {Money(nw.Assets)} in assets and {Money(nw.Liabilities)} in debts.";
        if (nw.ChangeSinceLastSnapshot is { } change && nw.LastSnapshotMonth is { } m)
            text += change == 0 ? $" No change since the {m.ToString("MMMM", Us)} snapshot."
                : $" That's {(change > 0 ? "up" : "down")} {Money(Math.Abs(change))} since the {m.ToString("MMMM", Us)} snapshot.";
        var details = s.Accounts.OrderBy(a => a.Class).ThenByDescending(a => Math.Abs(a.Balance)).Take(MaxDetails)
            .Select(a => $"{a.Name}: {Money(a.Balance)}{(a.Class == BalanceClass.Liability ? " owed" : "")}").ToList();
        return new(text, details, "/finance", "Finance dashboard");
    }

    public static AskAnswer Bills(AskData data, AskRange range)
    {
        if (data.Finance is not { } s) return NoFinance();
        var all = FinanceViews.BillsDue(s, data.Today, Math.Max(0, range.To.DayNumber - data.Today.DayNumber));
        var late = all.Where(b => b.DueDate < data.Today).ToList();
        var inRange = all.Where(b => b.DueDate is { } d && d >= data.Today && range.Contains(d)).ToList();
        var total = inRange.Sum(b => b.Amount ?? 0);
        var text = inRange.Count == 0 ? $"No unpaid bills due {Span(range)}." : $"{Count(inRange.Count, "bill")} due {Span(range)}, {Money(total)} in all.";
        if (late.Count > 0) text += $" {Count(late.Count, "bill")} {(late.Count == 1 ? "is" : "are")} past due.";
        var details = late.Concat(inRange).Take(MaxDetails)
            .Select(b => $"{b.Name}: {(b.Amount is { } a ? Money(a) : "amount not set")}, {(b.DueDate < data.Today ? "was due" : "due")} {b.DueDate!.Value.ToString("ddd MMM d", Us)}").ToList();
        return new(text, details, "/finance/recurring", "Recurring and bills");
    }

    // ---------- LifeOS ----------

    public static AskAnswer Tasks(AskData data, AskRange range)
    {
        var open = (data.Tasks ?? []).Where(t => t.IsOpen).ToList();
        // Anything still open and past due belongs in an answer about today, whatever day it was due.
        var overdue = range.Contains(data.Today) ? open.Where(t => t.DueDate < data.Today).ToList() : [];
        var due = open.Where(t => t.DueDate is { } d && range.Contains(d) && !overdue.Contains(t)).ToList();
        var planned = open.Where(t => t.PlannedFor is { } p && range.Contains(p) && !due.Contains(t) && !overdue.Contains(t)).ToList();

        var parts = new List<string>();
        if (due.Count > 0) parts.Add($"{Count(due.Count, "task")} due");
        if (planned.Count > 0) parts.Add($"{planned.Count} planned");
        var text = parts.Count == 0 ? $"Nothing due or planned {Span(range)}." : $"{Join(parts)} {Span(range)}.";
        if (overdue.Count > 0) text += $" {overdue.Count} {(overdue.Count == 1 ? "is" : "are")} overdue.";

        string Due(LifeTask t) => t.DueDate!.Value < data.Today ? $"overdue since {t.DueDate.Value.ToString("MMM d", Us)}" : $"due {Day(t.DueDate.Value, data.Today)}";
        string Planned(LifeTask t) => $"planned {Day(t.PlannedFor!.Value, data.Today)}" + (t.DueDate is null ? "" : $", {Due(t)}");
        var details = overdue.OrderBy(t => t.DueDate).Select(t => $"{t.Title}: {Due(t)}")
            .Concat(due.OrderBy(t => t.DueDate).Select(t => $"{t.Title}: {Due(t)}"))
            .Concat(planned.OrderBy(t => t.PlannedFor).Select(t => $"{t.Title}: {Planned(t)}"))
            .Take(MaxDetails).ToList();
        return new(text, details, range.From == range.To && range.From == data.Today ? "/lifeos" : "/lifeos/board", range.From == range.To && range.From == data.Today ? "Today" : "Board");
    }

    public static AskAnswer Sleep(AskData data, AskRange range, bool compare = false)
    {
        var nights = (data.CheckIns ?? []).Where(c => c.SleepHours is not null && range.Contains(c.Date)).OrderBy(c => c.Date).ToList();
        if (compare && nights.Count > 0)
        {
            var prior = range.Previous();
            var before = (data.CheckIns ?? []).Where(c => c.SleepHours is not null && prior.Contains(c.Date)).ToList();
            var now = nights.Average(c => c.SleepHours!.Value);
            var said = $"You averaged {Hours(now)} of sleep over {Count(nights.Count, "night")} logged {Span(range)}.";
            if (before.Count == 0) said += $" No sleep was logged {Span(prior)} to compare with.";
            else
            {
                var then = before.Average(c => c.SleepHours!.Value);
                var diff = Math.Round(now - then, 1);
                said += $" {Cap(Span(prior))} it was {Hours(then)} over {Count(before.Count, "night")}, " + (diff == 0 ? "about the same." : $"so {Hours(Math.Abs(diff))} {(diff > 0 ? "more" : "less")} a night.");
            }
            var under = $"Nights under 7 hours: {nights.Count(c => c.SleepHours < 7)} of {nights.Count} {Span(range)}"
                + (before.Count == 0 ? "" : $", {before.Count(c => c.SleepHours < 7)} of {before.Count} {Span(prior)}");
            return new(said, [under], "/lifeos", "Today");
        }
        if (nights.Count == 0) return AskAnswer.Plain($"No sleep logged {Span(range)}. Check-ins on Today record it.", "/lifeos", "Today");
        var avg = nights.Average(c => c.SleepHours!.Value);
        var low = nights.MinBy(c => c.SleepHours)!;
        var high = nights.MaxBy(c => c.SleepHours)!;
        var text = $"You averaged {Hours(avg)} of sleep over {Count(nights.Count, "night")} logged {Span(range)}.";
        if (nights.Count >= 3) text += $" Shortest: {Hours(low.SleepHours!.Value)} on {low.Date.ToString("ddd MMM d", Us)}; longest: {Hours(high.SleepHours!.Value)} on {high.Date.ToString("ddd MMM d", Us)}.";
        var under7 = nights.Count(c => c.SleepHours < 7);
        var details = new List<string> { $"Nights under 7 hours: {under7} of {nights.Count}" };
        var quality = nights.Where(c => c.SleepQuality is not null).ToList();
        if (quality.Count > 0) details.Add($"Average sleep quality: {quality.Average(c => c.SleepQuality!.Value).ToString("0.0", Us)} out of 5");
        return new(text, details, "/lifeos", "Today");
    }

    // ---------- Reminders ----------

    public static AskAnswer Reminders(AskData data, AskRange range)
    {
        var open = (data.Reminders ?? []).Where(r => r.IsOpen).ToList();
        var due = open.Where(r => ReminderRules.IsDue(r, data.NowLocal)).ToList();
        var coming = open.SelectMany(r => ReminderRules.Occurrences(r, Max(range.From, data.Today), range.To).Take(3).Select(d => (Reminder: r, Day: d)))
            .Where(x => !(due.Contains(x.Reminder) && x.Day == x.Reminder.Date))
            .OrderBy(x => x.Day).ThenBy(x => x.Reminder.Time ?? TimeOnly.MinValue).ToList();
        var text = coming.Count == 0 ? $"No reminders {Span(range)}." : $"{Count(coming.Count, "reminder")} {Span(range)}.";
        if (due.Count > 0) text = $"{Count(due.Count, "reminder")} due now. " + text;
        var details = due.Select(r => $"{r.Title}: due now")
            .Concat(coming.Select(x => $"{x.Reminder.Title}: {Day(x.Day, data.Today)}{(x.Reminder.Time is { } t ? " at " + t.ToString("h:mm tt", Us) : "")}"))
            .Take(MaxDetails).ToList();
        return new(text, details, "/insights/reminders", "Reminders");
    }

    // ---------- MediaVault ----------

    public static AskAnswer Plays(AskData data, AskRange? range, string? artist, bool compare = false)
    {
        if (compare && range is not null)
        {
            var now = Plays(data, range, artist);
            int Count2(AskRange r) => PlayDays(data).Count(x => r.Contains(x.Day) && (artist is null || x.Artist.Contains(artist, StringComparison.OrdinalIgnoreCase)));
            int a = Count2(range), b = Count2(range.Previous());
            var line = $" {Cap(Span(range.Previous()))}: {Count(b, "play")}, " + (a == b ? "the same." : $"so {Math.Abs(a - b)} {(a > b ? "more" : "fewer")}.");
            return now with { Text = now.Text + line };
        }
        var plays = (data.Library ?? [])
            .SelectMany(t => t.Releases.SelectMany(r => r.Plays).Select(p => (Tile: t, Day: DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(p.PlayedAt, DateTimeKind.Utc), data.Zone)))))
            .Where(x => range is null || range.Contains(x.Day))
            .ToList();
        var span = range is null ? "so far" : Span(range);
        if (artist is not null)
        {
            var mine = plays.Where(x => x.Tile.Primary.ArtistDisplay.Contains(artist, StringComparison.OrdinalIgnoreCase)).ToList();
            var owned = (data.Library ?? []).Count(t => t.Primary.ArtistDisplay.Contains(artist, StringComparison.OrdinalIgnoreCase));
            if (mine.Count == 0)
                return AskAnswer.Plain(owned == 0 ? $"There's nothing by {artist} in your library." : $"No plays of {artist} logged {span}. You own {Count(owned, "record")} by them.",
                    "/media", "Library");
            var name = mine[0].Tile.Primary.ArtistDisplay;
            var top = mine.GroupBy(x => x.Tile.Primary.Title).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
            return new($"You've played {name} {Times(mine.Count)} {span}, most often {top[0].Key}.",
                [.. top.Take(MaxDetails).Select(g => $"{g.Key}: {Times(g.Count())}")], "/media/played", "Played");
        }
        if (plays.Count == 0) return AskAnswer.Plain($"No plays logged {span}.", "/media/played", "Played");
        var artists = plays.GroupBy(x => x.Tile.Primary.ArtistDisplay, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
        var records = plays.Select(x => x.Tile.GroupKey).Distinct().Count();
        return new($"{Count(plays.Count, "play")} logged {span}, across {Count(records, "record")}. Most played: {artists[0].Key} ({Times(artists[0].Count())}).",
            [.. artists.Take(MaxDetails).Select(g => $"{g.Key}: {Times(g.Count())}")], "/media/played", "Played");
    }

    private static IEnumerable<(DateOnly Day, string Artist)> PlayDays(AskData data) =>
        (data.Library ?? []).SelectMany(t => t.Releases.SelectMany(r => r.Plays).Select(p =>
            (DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(p.PlayedAt, DateTimeKind.Utc), data.Zone)), t.Primary.ArtistDisplay)));

    // ---------- habits and goals ----------

    public static AskAnswer Habits(AskData data, AskRange range, string? name)
    {
        var habits = (data.Habits ?? []).Where(h => !h.Archived).ToList();
        if (habits.Count == 0) return AskAnswer.Plain("You aren't tracking any habits yet. Add one on the Habits page.", "/lifeos/habits", "Habits");
        var to = range.To > data.Today ? data.Today : range.To;
        var days = Math.Max(1, to.DayNumber - range.From.DayNumber + 1);
        (Habit Habit, int Done, int Target) Score(Habit h)
        {
            var done = h.Logs.Select(l => l.Date).Distinct().Count(d => d >= range.From && d <= to);
            return (h, done, (int)Math.Ceiling(h.TargetPerWeek * days / 7.0));
        }
        string Line((Habit Habit, int Done, int Target) x) => $"{x.Habit.Name}: {Count(x.Done, "day")} of {x.Target} aimed for";

        if (name is not null && habits.FirstOrDefault(h => string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase)) is { } one)
        {
            var x = Score(one);
            var verdict = x.Done >= x.Target ? "on target" : $"{x.Target - x.Done} short of the target";
            return new($"You did {one.Name} on {Count(x.Done, "day")} {Span(range)}, {verdict} ({one.TargetPerWeek} a week).",
                [Line(x)], "/lifeos/habits", "Habits");
        }
        var all = habits.Select(Score).ToList();
        var met = all.Count(x => x.Done >= x.Target);
        var text = $"{met} of {Count(all.Count, "habit")} on target {Span(range)}.";
        var best = all.Where(x => x.Target > 0).MaxBy(x => (double)x.Done / x.Target);
        var worst = all.Where(x => x.Done < x.Target).MinBy(x => (double)x.Done / Math.Max(1, x.Target));
        if (worst is { } w && best is { } b && w.Habit != b.Habit) text += $" Strongest: {b.Habit.Name}. Furthest behind: {w.Habit.Name}.";
        return new(text, [.. all.OrderBy(x => (double)x.Done / Math.Max(1, x.Target)).Take(MaxDetails).Select(Line)], "/lifeos/habits", "Habits");
    }

    public static AskAnswer Goals(AskData data, string? name)
    {
        var goals = (data.Goals ?? []).Where(g => !g.Archived).ToList();
        if (goals.Count == 0) return AskAnswer.Plain("You haven't set any goals yet. Add one on the Goals page.", "/lifeos/goals", "Goals");
        (Goal Goal, GoalProgress P, string Line) Read(Goal g)
        {
            var f = g.FinanceGoal is { } fg ? data.Finance?.Goals.FirstOrDefault(x => string.Equals(x.Name, fg, StringComparison.OrdinalIgnoreCase)) : null;
            var p = LifeOsViews.Progress(g, data.Today, f is null ? null : (f.Allocated, f.Target));
            var summary = f is null ? p.Summary : $"{Money(f.Allocated)} of {Money(f.Target)}";
            var due = g.DueDate is { } d ? (d < data.Today ? $", was due {d.ToString("MMM d", Us)}" : $", due {d.ToString("MMM d", Us)}") : "";
            return (g, p, $"{g.Name}: {summary} ({Math.Round(p.Ratio * 100)}%){due}");
        }
        if (name is not null && goals.FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)) is { } one)
        {
            var r = Read(one);
            var text = r.Line + ".";
            if (one.DueDate is { } d && d >= data.Today && r.P.Ratio < 1 && one.Cadence == GoalCadence.ByDate)
            {
                var left = r.P.Target - r.P.Current;
                var weeks = Math.Max(1, (d.DayNumber - data.Today.DayNumber + 6) / 7);
                text += $" {Num(left)} to go in {Count(weeks, "week")}, about {Num(Math.Ceiling(left / weeks * 10) / 10)} a week.";
            }
            else if (r.P.Ratio >= 1) text += " Done.";
            return new(text, [], "/lifeos/goals", "Goals");
        }
        var all = goals.Select(Read).ToList();
        var done = all.Count(x => x.P.Ratio >= 1);
        var late = all.Count(x => x.P.Ratio < 1 && x.Goal.DueDate is { } d && d < data.Today);
        var summaryText = $"{Count(all.Count, "goal")}: {done} reached, {all.Count - done} in progress.";
        if (late > 0) summaryText += $" {late} {(late == 1 ? "is" : "are")} past {(late == 1 ? "its" : "their")} date.";
        return new(summaryText, [.. all.OrderBy(x => x.P.Ratio).Take(MaxDetails).Select(x => x.Line)], "/lifeos/goals", "Goals");
    }

    // ---------- wishlist ----------

    public static AskAnswer Wishlist(AskData data, decimal? under)
    {
        var wanted = (data.Wishlist ?? [])
            .Select(r => (Release: r, Entry: r.WishlistEntries.Where(w => w.IsOpen).OrderByDescending(w => w.Priority).FirstOrDefault(),
                Low: r.PriceSnapshots.Where(p => p.Condition is null && p.Low is not null).MaxBy(p => p.CheckedAt)?.Low))
            .Where(x => x.Entry is not null).ToList();
        if (wanted.Count == 0) return AskAnswer.Plain("Your wishlist is empty.", "/media/wishlist", "Wishlist");
        string Line((Release Release, WishlistEntry? Entry, decimal? Low) x) =>
            $"{x.Release.Title}{(string.IsNullOrWhiteSpace(x.Release.ArtistDisplay) ? "" : " by " + x.Release.ArtistDisplay)}: "
            + (x.Low is { } l ? $"listed from {Money(l)}" : "no price yet") + (x.Entry!.Priority == WishlistPriority.High ? ", high priority" : "");
        if (under is { } cap)
        {
            var cheap = wanted.Where(x => x.Low <= cap).OrderBy(x => x.Low).ToList();
            var text = cheap.Count == 0
                ? $"Nothing on your wishlist is listed under {Money(cap)} right now ({Count(wanted.Count(x => x.Low is not null), "record")} with prices)."
                : $"{Count(cheap.Count, "record")} on your wishlist {(cheap.Count == 1 ? "is" : "are")} listed under {Money(cap)}.";
            return new(text, [.. cheap.Take(MaxDetails).Select(Line)], "/media/wishlist", "Wishlist");
        }
        var high = wanted.Count(x => x.Entry!.Priority == WishlistPriority.High);
        var all = $"{Count(wanted.Count, "record")} on your wishlist" + (high > 0 ? $", {high} marked high priority." : ".");
        if (wanted.Where(x => x.Low is not null).MinBy(x => x.Low) is { Low: { } low } c) all += $" Cheapest listing: {c.Release.Title} from {Money(low)}.";
        return new(all, [.. wanted.OrderByDescending(x => x.Entry!.Priority).ThenBy(x => x.Low ?? decimal.MaxValue).Take(MaxDetails).Select(Line)], "/media/wishlist", "Wishlist");
    }

    // ---------- drafts ----------

    private static AskAnswer Draft(AskDraftKind kind, AskRequest request)
    {
        var title = (request.Title ?? "").Trim();
        if (title.Length == 0) return Help();
        var draft = new AskDraft(kind, title, request.Date, kind == AskDraftKind.Reminder ? request.Time : null);
        var text = kind == AskDraftKind.Task
            ? "Here's the task. Check it, then save it, or change anything first."
            : "Here's the reminder. Check the date and time, then save it.";
        return new(text, [], Draft: draft);
    }

    // ---------- people, journal, study ----------

    public static AskAnswer Waiting(AskData data)
    {
        var logs = data.Logs ?? LifeOsLogData.Empty;
        var groups = LifeOsLogs.Waiting(logs.WaitingTasks, logs.People);
        if (groups.Count == 0) return AskAnswer.Plain("You're not waiting on anyone right now.", "/lifeos/people", "People");
        var tasks = groups.Sum(g => g.Tasks.Count);
        var text = groups.Count == 1
            ? $"You're waiting on {groups[0].Person} for {Count(tasks, "thing")}."
            : $"You're waiting on {Count(groups.Count, "person").Replace("persons", "people", StringComparison.Ordinal)} for {Count(tasks, "thing")}.";
        var oldest = groups.SelectMany(g => g.Tasks).Min(t => t.CreatedAt);
        var days = data.Today.DayNumber - DateOnly.FromDateTime(oldest).DayNumber;
        if (days >= 7) text += $" The oldest has waited {Count(days, "day")}.";
        var details = groups.SelectMany(g => g.Tasks.Select(t => (g.Person, Task: t)))
            .OrderBy(x => x.Task.CreatedAt)
            .Select(x => $"{x.Person}: {x.Task.Title}" + (x.Task.DueDate is { } d ? $" (expected {Day(d, data.Today)})" : ""))
            .Take(MaxDetails).ToList();
        return new(text, details, "/lifeos/people", "People");
    }

    public static AskAnswer People(AskData data)
    {
        var logs = data.Logs ?? LifeOsLogData.Empty;
        var views = LifeOsLogs.Connections(logs.People, LifeOsLogs.Waiting(logs.WaitingTasks, logs.People), data.Today);
        if (views.Count == 0) return AskAnswer.Plain("There's nobody on your Keep in touch list yet.", "/lifeos/people", "People");
        var due = views.Where(v => v.IsDue).ToList();
        var text = due.Count == 0
            ? "Nobody is due a catch-up right now."
            : due.Count == 1 ? $"Time to reach out to {due[0].Connection.Name}." : $"Time to reach out to {Join([.. due.Take(4).Select(v => v.Connection.Name)])}{(due.Count > 4 ? " and others" : "")}.";
        var next = views.Where(v => !v.IsDue && v.DueInDays is not null).OrderBy(v => v.DueInDays).FirstOrDefault();
        if (next is not null) text += $" Next up: {next.Connection.Name}, in {Count(next.DueInDays!.Value, "day")}.";
        var details = due.Select(v => v.DaysSince is { } s ? $"{v.Connection.Name}: last talked {Count(s, "day")} ago" : $"{v.Connection.Name}: not talked yet")
            .Take(MaxDetails).ToList();
        return new(text, details, "/lifeos/people", "People");
    }

    public static AskAnswer Wins(AskData data, AskRange range)
    {
        var wins = (data.Logs ?? LifeOsLogData.Empty).Wins.Where(w => range.Contains(w.Date)).OrderByDescending(w => w.Date).ThenByDescending(w => w.Id).ToList();
        if (wins.Count == 0) return AskAnswer.Plain($"No work wins logged {Span(range)}.", "/lifeos/journal?tab=wins", "Work wins");
        var text = $"You logged {Count(wins.Count, "win")} {Span(range)}.";
        var tags = wins.Where(w => !string.IsNullOrWhiteSpace(w.Tag)).GroupBy(w => w.Tag!.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).Take(3).Select(g => g.Key).ToList();
        if (tags.Count > 0) text += $" Mostly {Join(tags)}.";
        var details = wins.Select(w => $"{w.Date.ToString("MMM d", Us)}: {w.Title}" + (string.IsNullOrWhiteSpace(w.Impact) ? "" : $" ({w.Impact})")).Take(MaxDetails).ToList();
        return new(text, details, "/lifeos/journal?tab=wins", "Work wins");
    }

    public static AskAnswer Decisions(AskData data)
    {
        var all = (data.Logs ?? LifeOsLogData.Empty).Decisions;
        if (all.Count == 0) return AskAnswer.Plain("No decisions logged yet.", "/lifeos/journal", "Decisions");
        var due = LifeOsLogs.DueForReview(all, data.Today);
        var reviewed = all.Where(d => d.Verdict is not null).ToList();
        var text = due.Count switch
        {
            0 => $"{Count(all.Count, "decision")} logged, none waiting to be looked back on.",
            1 => $"1 decision is ready to look back on: {due[0].Title}.",
            _ => $"{due.Count} decisions are ready to look back on.",
        };
        if (reviewed.Count > 0)
        {
            var good = reviewed.Count(d => d.Verdict == DecisionVerdict.Good);
            var mixed = reviewed.Count(d => d.Verdict == DecisionVerdict.Mixed);
            var poor = reviewed.Count(d => d.Verdict == DecisionVerdict.Poor);
            var parts = new List<string>();
            if (good > 0) parts.Add(Count(good, "good call"));
            if (mixed > 0) parts.Add($"{mixed} mixed");
            if (poor > 0) parts.Add($"{poor} not");
            text += $" Of {Count(reviewed.Count, "decision")} looked back on: {Join(parts)}.";
        }
        var upcoming = all.Where(d => d.ReviewedAt is null && d.ReviewOn is { } r && r > data.Today).OrderBy(d => d.ReviewOn);
        var details = due.Select(d => $"{d.Title}: decided {d.Date.ToString("MMM d", Us)}, ready now")
            .Concat(upcoming.Select(d => $"{d.Title}: look back {Day(d.ReviewOn!.Value, data.Today)}"))
            .Take(MaxDetails).ToList();
        return new(text, details, "/lifeos/journal", "Decisions");
    }

    public static AskAnswer Study(AskData data)
    {
        var cards = (data.Logs ?? LifeOsLogData.Empty).Cards;
        if (cards.Count == 0) return AskAnswer.Plain("No study cards yet.", "/lifeos/study", "Study");
        var due = cards.Where(c => LifeOsLogs.IsDue(c, data.Today)).ToList();
        if (due.Count == 0)
        {
            var next = cards.Min(c => c.DueOn);
            return AskAnswer.Plain($"No cards due today. The next is due {Day(next, data.Today)}.", "/lifeos/study", "Study");
        }
        var decks = LifeOsLogs.DueByDeck(due);
        var text = $"{Count(due.Count, "card")} due today" + (decks.Count == 1 ? $" in {decks[0].Deck}." : $": {Join([.. decks.Select(d => $"{d.Deck} ({d.Count})")])}.");
        var learned = cards.Count(c => c.Box >= LifeOsLogs.MaxBox);
        if (learned > 0) text += $" {learned} of {cards.Count} are in the last box.";
        return new(text, [], "/lifeos/study", "Study now");
    }

    // ---------- loans ----------

    public static AskAnswer Loans(AskData data)
    {
        var loans = data.Loans ?? [];
        if (loans.Count == 0) return AskAnswer.Plain("Nothing is lent out. Every record is home.", "/media/loans", "Lent out");
        var who = loans.Select(v => v.Borrower).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        var text = loans.Count == 1
            ? $"{loans[0].Borrower} has {loans[0].Title}, since {loans[0].LentOn.ToString("MMM d", Us)}."
            : $"{loans.Count} records are lent out, to {Join([.. who.Take(4)])}{(who.Count > 4 ? " and others" : "")}.";
        var late = loans.Count(v => v.Overdue);
        if (late > 0 && loans.Count > 1) text += late == 1 ? " 1 is past its back-by day." : $" {late} are past their back-by day.";
        else if (late == 1) text += " It's past its back-by day.";
        var details = loans.Select(v => $"{v.Title}: {v.Borrower}. {Core.MediaVault.Services.Loans.Status(v, data.Today)}").Take(MaxDetails).ToList();
        return new(text, loans.Count == 1 ? [] : details, "/media/loans", "Lent out");
    }

    // ---------- words ----------

    private static string Span(AskRange r) => r.Label switch
    {
        "today" or "yesterday" or "tomorrow" => r.Label,
        var l when l.StartsWith("this ", StringComparison.Ordinal) || l.StartsWith("last ", StringComparison.Ordinal) || l.StartsWith("next ", StringComparison.Ordinal) => l,
        var l when l.StartsWith("on ", StringComparison.Ordinal) => l,
        var l when l.StartsWith("the ", StringComparison.Ordinal) => "in " + l,
        var l => "in " + l,
    };

    private static string Day(DateOnly d, DateOnly today) =>
        d == today ? "today" : d == today.AddDays(1) ? "tomorrow" : d == today.AddDays(-1) ? "yesterday"
        : d > today && d <= today.AddDays(6) ? d.ToString("dddd", Us) : d.ToString("ddd MMM d", Us);

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    private static string Diff(decimal d, Func<decimal, string> format) => format(Math.Abs(d));
    private static string Num(decimal n) => n.ToString("#,0.##", Us);
    private static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";
    private static string Times(int n) => n == 1 ? "once" : n == 2 ? "twice" : $"{n} times";
    private static string Hours(decimal h) => $"{h.ToString("0.#", Us)} hours";
    private static string Join(List<string> parts) => parts.Count == 1 ? parts[0] : string.Join(", ", parts[..^1]) + " and " + parts[^1];
    public static string Money(decimal value) => (value < 0 ? "−$" : "$") + Math.Abs(value).ToString("N2", Us);

    private static string Query(params (string Key, string? Value)[] pairs)
    {
        var set = pairs.Where(p => !string.IsNullOrEmpty(p.Value)).Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value!)}").ToList();
        return set.Count == 0 ? "" : "?" + string.Join("&", set);
    }
}
