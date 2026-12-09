using System.Globalization;
using LifeHub.Core.Finance;
using LifeHub.Core.LifeOs;
using LifeHub.Core.MediaVault;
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
    IReadOnlyList<LibraryTile>? Library = null);

/// <summary>
/// Turns a request into an answer from the owner's own rows. Every number in an answer is counted
/// here, never written by a model.
/// </summary>
public static class AskAnswers
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");
    public const int MaxDetails = 6;

    public static AskAnswer Answer(AskRequest request, AskData data)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(data);
        return request.Tool switch
        {
            AskTool.Spending => Spending(data, request.Range ?? AskDates.MonthOf(data.Today, data.Today), request.Category),
            AskTool.NetWorth => NetWorth(data),
            AskTool.Bills => Bills(data, request.Range ?? new AskRange(data.Today, data.Today.AddDays(13), "the next two weeks")),
            AskTool.TasksDue => Tasks(data, request.Range ?? new AskRange(data.Today, data.Today, "today")),
            AskTool.Sleep => Sleep(data, request.Range ?? new AskRange(data.Today.AddDays(-7), data.Today.AddDays(-1), "the last 7 nights")),
            AskTool.Reminders => Reminders(data, request.Range ?? new AskRange(data.Today, data.Today.AddDays(6), "the next 7 days")),
            AskTool.Plays => Plays(data, request.Range, request.Artist),
            AskTool.DraftTask => Draft(AskDraftKind.Task, request),
            AskTool.DraftReminder => Draft(AskDraftKind.Reminder, request),
            _ => Help(),
        };
    }

    public static readonly IReadOnlyList<string> Examples =
    [
        "How much did I spend on dining out this month?",
        "What's due today?",
        "How did I sleep this week?",
        "What bills are coming up?",
        "How many records did I play last month?",
        "Remind me to call the dentist tomorrow at 9am",
        "Add a task to renew the car registration on Friday",
    ];

    public static AskAnswer Help() => new(
        "I can answer questions about your own LifeHub data, and draft a task or reminder for you to check before it's saved.",
        ["Money: spending by category or month, bills coming up, net worth",
         "LifeOS: what's due or planned, how you've slept",
         "Reminders: what's coming up",
         "MediaVault: what you've played, and how often you've played an artist",
         "Drafts: \"Remind me to…\" or \"Add a task to…\""]);

    // ---------- money ----------

    private static AskAnswer NoFinance() => AskAnswer.Plain(
        "Finance isn't connected to a budget sheet yet, so there are no real figures to answer from.", "/settings", "Settings");

    public static AskAnswer Spending(AskData data, AskRange range, string? category)
    {
        if (data.Finance is not { } s) return NoFinance();
        // Whole months are read the way the sheet reads them (by spending month), so totals match the dashboard.
        IEnumerable<FinanceTransaction> rows = range.IsWholeMonth
            ? s.Transactions.Where(t => (t.SpendingMonth ?? new DateOnly(t.Date.Year, t.Date.Month, 1)) == range.From)
            : s.Transactions.Where(t => range.Contains(t.Date));
        var spending = rows.Where(t => t.NetSpending is > 0 or < 0).ToList();
        if (category is not null) spending = [.. spending.Where(t => string.Equals(t.Category, category, StringComparison.OrdinalIgnoreCase))];
        var total = spending.Sum(t => t.NetSpending!.Value);
        var month = range.IsWholeMonth ? range.From.ToString("yyyy-MM", Us) : null;
        var href = "/finance/transactions" + Query(("category", category), ("month", month));

        var what = category is null ? "in total" : $"on {category}";
        if (spending.Count == 0)
            return AskAnswer.Plain($"Nothing spent {what} {Span(range)}.", href, "Transactions");

        var text = $"You spent {Money(total)} {what} {Span(range)}, across {Count(spending.Count, "transaction")}.";
        if (range.IsWholeMonth)
        {
            var before = range.From.AddMonths(-1);
            var prev = s.Transactions.Where(t => (t.SpendingMonth ?? new DateOnly(t.Date.Year, t.Date.Month, 1)) == before && t.NetSpending is > 0 or < 0
                && (category is null || string.Equals(t.Category, category, StringComparison.OrdinalIgnoreCase))).Sum(t => t.NetSpending!.Value);
            if (prev > 0)
                text += $" {before.ToString("MMMM", Us)} was {Money(prev)}" + (range.To >= data.Today && range.From <= data.Today ? $" (this month isn't over yet)." : ".");
        }
        var details = category is null
            ? spending.GroupBy(t => t.Category ?? "Uncategorized").Select(g => (g.Key, Sum: g.Sum(t => t.NetSpending!.Value)))
                .OrderByDescending(x => x.Sum).Take(MaxDetails).Select(x => $"{x.Key}: {Money(x.Sum)}").ToList()
            : spending.OrderByDescending(t => t.NetSpending).Take(MaxDetails)
                .Select(t => $"{t.Description}: {Money(t.NetSpending!.Value)} on {t.Date.ToString("MMM d", Us)}").ToList();
        return new(text, details, href, "Transactions");
    }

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

    public static AskAnswer Sleep(AskData data, AskRange range)
    {
        var nights = (data.CheckIns ?? []).Where(c => c.SleepHours is not null && range.Contains(c.Date)).OrderBy(c => c.Date).ToList();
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

    public static AskAnswer Plays(AskData data, AskRange? range, string? artist)
    {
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

    // ---------- words ----------

    private static string Span(AskRange r) => r.Label switch
    {
        "today" or "yesterday" or "tomorrow" => r.Label,
        var l when l.StartsWith("this ", StringComparison.Ordinal) || l.StartsWith("last ", StringComparison.Ordinal) || l.StartsWith("next ", StringComparison.Ordinal) => l,
        var l when l.StartsWith("the ", StringComparison.Ordinal) => "in " + l,
        var l => "in " + l,
    };

    private static string Day(DateOnly d, DateOnly today) =>
        d == today ? "today" : d == today.AddDays(1) ? "tomorrow" : d == today.AddDays(-1) ? "yesterday"
        : d > today && d <= today.AddDays(6) ? d.ToString("dddd", Us) : d.ToString("ddd MMM d", Us);

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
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
