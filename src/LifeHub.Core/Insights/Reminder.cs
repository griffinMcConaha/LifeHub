using LifeHub.Core.Common;

namespace LifeHub.Core.Insights;

public enum ReminderRepeat { None, Daily, Weekdays, Weekly, Monthly, Yearly }

/// <summary>
/// A nudge at a local date and (optionally) time. Times are wall-clock in the owner's time zone, so
/// "every Monday at 9" stays at 9 across daylight-saving changes. A repeating reminder moves to its
/// next date when marked done; a one-off one is stamped done.
/// </summary>
public class Reminder
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string? Notes { get; set; }
    /// <summary>A page in LifeHub (starts with "/") or an https link.</summary>
    public string? Link { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>Null means any time that day.</summary>
    public TimeOnly? Time { get; set; }
    public ReminderRepeat Repeat { get; set; }
    public DateOnly? RepeatAnchor { get; set; }
    public DateTime? StoppedAt { get; set; }
    /// <summary>Local wall-clock time it was pushed back to; cleared when the reminder moves on.</summary>
    public DateTime? SnoozedUntil { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? DoneAt { get; set; }
    /// <summary>The local date and time last sent to an outside channel, so each occurrence goes out once.</summary>
    public DateTime? SentFor { get; set; }

    public bool IsOpen => DoneAt is null && StoppedAt is null;
}

public enum ReminderStatus { Upcoming, Due, Snoozed, Done, Stopped }

/// <summary>An insight card the owner put away. Its key carries the period, so a new period can show it again.</summary>
public class DismissedInsight
{
    public string Key { get; set; } = "";
    public DateTime DismissedAt { get; set; }
}

/// <summary>Rules over stored reminders. Nothing here is stored.</summary>
public static class ReminderRules
{
    /// <summary>When it goes off, local wall clock. All-day reminders go off at the start of the day.</summary>
    public static DateTime When(Reminder r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return r.SnoozedUntil ?? r.Date.ToDateTime(r.Time ?? TimeOnly.MinValue);
    }

    public static ReminderStatus Status(Reminder r, DateTime nowLocal)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.StoppedAt is not null) return ReminderStatus.Stopped;
        if (!r.IsOpen) return ReminderStatus.Done;
        if (r.SnoozedUntil is { } s && s > nowLocal) return ReminderStatus.Snoozed;
        return When(r) <= nowLocal ? ReminderStatus.Due : ReminderStatus.Upcoming;
    }

    public static bool IsDue(Reminder r, DateTime nowLocal) => Status(r, nowLocal) == ReminderStatus.Due;

    /// <summary>
    /// Due occurrences not yet sent to an outside channel. Ones that went off longer ago than
    /// <paramref name="window"/> are left alone, so turning a channel on doesn't send a backlog.
    /// </summary>
    public static IReadOnlyList<Reminder> ToSend(IEnumerable<Reminder> open, DateTime nowLocal, TimeSpan window)
    {
        ArgumentNullException.ThrowIfNull(open);
        return [.. open.Where(r => IsDue(r, nowLocal) && SendAt(r) <= nowLocal && SendAt(r) >= nowLocal - window && r.SentFor != SendAt(r)).OrderBy(SendAt)];
    }

    /// <summary>All-day reminders are sent outside the app at this time, not at midnight.</summary>
    public static readonly TimeOnly AllDaySendTime = new(8, 0);

    /// <summary>When an occurrence goes out to a channel: its time, the snooze, or 08:00 for all-day ones.</summary>
    public static DateTime SendAt(Reminder r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return r.SnoozedUntil ?? r.Date.ToDateTime(r.Time ?? AllDaySendTime);
    }

    /// <summary>
    /// The next date after <paramref name="after"/> for a repeating reminder that started on
    /// <paramref name="anchor"/>. Monthly and yearly keep the anchor's day, using the month's last
    /// day when it is shorter (31st → 30th → 28th) and returning to the 31st after.
    /// </summary>
    public static DateOnly Next(DateOnly anchor, ReminderRepeat repeat, DateOnly after)
    {
        if (repeat == ReminderRepeat.None) throw new ArgumentException("A one-off reminder has no next date.", nameof(repeat));
        var d = anchor;
        var n = 0;
        while (d <= after)
        {
            n++;
            d = repeat switch
            {
                ReminderRepeat.Daily => anchor.AddDays(n),
                ReminderRepeat.Weekly => anchor.AddDays(7 * n),
                ReminderRepeat.Monthly => ClampDay(anchor.AddMonths(n), anchor.Day),
                ReminderRepeat.Yearly => ClampDay(anchor.AddYears(n), anchor.Day),
                ReminderRepeat.Weekdays => NextWeekday(d),
                _ => throw new ArgumentOutOfRangeException(nameof(repeat)),
            };
        }
        return d;
    }

    /// <summary>The dates a reminder falls on between two days (for the calendar).</summary>
    public static IEnumerable<DateOnly> Occurrences(Reminder r, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (!r.IsOpen) yield break;
        var d = r.Date;
        if (r.Repeat == ReminderRepeat.None)
        {
            if (d >= from && d <= to) yield return d;
            yield break;
        }
        if (d < from) d = Next(r.RepeatAnchor ?? r.Date, r.Repeat, from.AddDays(-1));
        for (var i = 0; d <= to && i < 400; i++)
        {
            yield return d;
            d = Next(r.RepeatAnchor ?? r.Date, r.Repeat, d);
        }
    }

    public static string RepeatLabel(ReminderRepeat repeat, DateOnly anchor) => repeat switch
    {
        ReminderRepeat.None => "Once",
        ReminderRepeat.Daily => "Every day",
        ReminderRepeat.Weekdays => "Weekdays",
        ReminderRepeat.Weekly => "Every " + anchor.DayOfWeek,
        ReminderRepeat.Monthly => "Monthly on the " + Phrases.Ordinal(anchor.Day),
        ReminderRepeat.Yearly => "Every year on " + anchor.ToString("MMMM d", System.Globalization.CultureInfo.InvariantCulture),
        _ => repeat.ToString(),
    };

    /// <summary>A link is either a LifeHub path or an https address; anything else is refused.</summary>
    public static bool IsSafeLink(string? link) =>
        string.IsNullOrWhiteSpace(link)
        || (link.StartsWith('/') && !link.StartsWith("//", StringComparison.Ordinal) && !link.Contains('\\', StringComparison.Ordinal))
        || (Uri.TryCreate(link, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps);

    private static DateOnly ClampDay(DateOnly d, int day) => new(d.Year, d.Month, Math.Min(day, DateTime.DaysInMonth(d.Year, d.Month)));

    private static DateOnly NextWeekday(DateOnly d)
    {
        d = d.AddDays(1);
        while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) d = d.AddDays(1);
        return d;
    }
}
