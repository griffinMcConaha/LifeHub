using System.Globalization;
using LifeHub.Core.Finance;
using LifeHub.Core.LifeOs;
using LifeHub.Core.Insights.Ask;

namespace LifeHub.Core.Insights;

/// <summary>When the weekly digest goes out. Off until the owner turns it on.</summary>
public sealed record DigestSchedule(bool On, DayOfWeek Day, int Hour)
{
    public static readonly DigestSchedule Default = new(false, DayOfWeek.Sunday, 18);
}

/// <summary>The digest as plain lines, the same for the Settings preview, push and email.</summary>
public sealed record DigestText(string Title, IReadOnlyList<string> Lines)
{
    public string Body => string.Join('\n', Lines);
}

/// <summary>
/// A short look at the week ahead and the week behind, written from the same answers Ask gives,
/// so the numbers agree everywhere. Money amounts are left out: a digest may pass through a public
/// ntfy server or a mail provider.
/// </summary>
public static class WeeklyDigest
{
    public const string Title = "Your week ahead";

    /// <summary>A digest more than this late is skipped, so turning it on midweek doesn't send a stale one.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(12);

    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    /// <summary>The most recent scheduled moment at or before now.</summary>
    public static DateTime LastSlot(DigestSchedule schedule, DateTime nowLocal)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var back = ((int)nowLocal.DayOfWeek - (int)schedule.Day + 7) % 7;
        var slot = nowLocal.Date.AddDays(-back).AddHours(Math.Clamp(schedule.Hour, 0, 23));
        return slot > nowLocal ? slot.AddDays(-7) : slot;
    }

    /// <summary>
    /// The slot to send for now, or null. Each slot goes out once (<paramref name="lastSent"/> is the
    /// last slot sent) and only within <see cref="Window"/> of its time.
    /// </summary>
    public static DateTime? Due(DigestSchedule schedule, DateTime nowLocal, DateTime? lastSent)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        if (!schedule.On) return null;
        var slot = LastSlot(schedule, nowLocal);
        if (nowLocal - slot > Window) return null;
        if (lastSent is { } sent && sent >= slot) return null;
        return slot;
    }

    /// <summary>
    /// Writes the digest. <paramref name="data"/> needs tasks (open, plus those done in the last week),
    /// reminders, check-ins and, when available, finance and the library.
    /// </summary>
    public static DigestText Write(AskData data, InsightCard? worthALook = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        var today = data.Today;
        var ahead = new AskRange(today, today.AddDays(6), "the next 7 days");
        var back = new AskRange(today.AddDays(-6), today, "the last 7 days");
        var lines = new List<string>();

        lines.Add(AskAnswers.Tasks(data, ahead).Text);
        var done = (data.Tasks ?? []).Count(t => t.CompletedAt is { } c
            && back.Contains(DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(c, DateTimeKind.Utc), data.Zone))));
        if (done > 0) lines.Add($"You finished {done} task{(done == 1 ? "" : "s")} in the last 7 days.");

        if (data.Finance is { } money)
        {
            var bills = FinanceViews.BillsDue(money, today, 6).Where(b => b.DueDate is { } d && d >= today).OrderBy(b => b.DueDate).ToList();
            var late = FinanceViews.BillsDue(money, today, 0).Count(b => b.DueDate < today);
            if (bills.Count > 0) lines.Add($"{Count(bills.Count, "bill")} due: {Join([.. bills.Take(4).Select(b => $"{b.Name} ({b.DueDate!.Value.ToString("ddd", Us)})")])}{(bills.Count > 4 ? " and more" : "")}.");
            if (late > 0) lines.Add($"{Count(late, "bill")} {(late == 1 ? "is" : "are")} past due.");
        }

        if (data.Logs is { } logs)
        {
            var nudges = LifeOsLogs.Nudges(logs, today);
            if (nudges.CardsDue.Count > 0) lines.Add($"Study: {Count(nudges.CardsDue.Count, "card")} due today.");
            if (nudges.PeopleDue.Count > 0) lines.Add($"Time to reach out to {Join([.. nudges.PeopleDue.Take(3).Select(v => v.Connection.Name)])}{(nudges.PeopleDue.Count > 3 ? " and others" : "")}.");
            // Counts only: the digest leaves LifeHub by email, and decisions and wins are often work things.
            if (nudges.DecisionsDue.Count > 0)
                lines.Add(nudges.DecisionsDue.Count == 1 ? "A decision is ready to look back on." : $"{nudges.DecisionsDue.Count} decisions are ready to look back on.");
            if (nudges.Waiting.Count > 0)
                lines.Add($"Waiting on {(nudges.Waiting.Count == 1 ? nudges.Waiting[0].Person : $"{nudges.Waiting.Count} people")} for {Count(nudges.WaitingTasks, "thing")}.");
            var wins = logs.Wins.Count(w => back.Contains(w.Date));
            if (wins > 0) lines.Add($"You logged {Count(wins, "work win")} this week.");
        }

        if (data.Loans?.Where(v => v.Overdue).ToList() is { Count: > 0 } lateLoans)
        {
            lines.Add(lateLoans.Count == 1 ? $"Ask {lateLoans[0].Borrower} for {lateLoans[0].Title} back." : $"{lateLoans.Count} lent records are past their back-by day.");
        }

        var reminders = AskAnswers.Reminders(data, ahead);
        if (!reminders.Text.StartsWith("No reminders", StringComparison.Ordinal)) lines.Add(reminders.Text);

        var nights = (data.CheckIns ?? []).Where(c => c.SleepHours is not null && back.Contains(c.Date)).ToList();
        if (nights.Count >= 3)
            lines.Add($"You averaged {nights.Average(c => c.SleepHours!.Value).ToString("0.#", Us)} hours of sleep over {nights.Count} nights logged.");

        if (data.Library is not null)
        {
            var plays = AskAnswers.Plays(data, back, null);
            if (!plays.Text.StartsWith("No plays", StringComparison.Ordinal)) lines.Add(plays.Text);
        }

        if (worthALook is not null) lines.Add($"Worth a look: {worthALook.Title}");
        return new(Title, lines);
    }

    private static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";
    private static string Join(List<string> parts) => parts.Count == 1 ? parts[0] : string.Join(", ", parts[..^1]) + " and " + parts[^1];
}
