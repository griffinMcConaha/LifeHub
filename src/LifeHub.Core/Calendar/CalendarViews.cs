using LifeHub.Core.Finance;
using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;

namespace LifeHub.Core.Calendar;

/// <summary>What kind of thing sits on a day. Shown as words, never by color alone.</summary>
public enum EntryKind { Block, Planned, TaskDue, Bill, Goal, Reminder, Linked }

/// <summary>
/// One dated thing from any module. <see cref="Start"/> and <see cref="End"/> are local times for
/// schedule blocks; everything else is all-day.
/// </summary>
public sealed record CalendarEntry(
    DateOnly Date,
    TimeOnly? Start,
    TimeOnly? End,
    string Title,
    EntryKind Kind,
    string Module,
    string? Detail,
    string Href,
    bool Done,
    decimal? Amount = null);

/// <summary>
/// Merges dated rows from LifeOS and Finance into one list. Worked out on every read; the calendar
/// stores nothing of its own.
/// </summary>
public static class CalendarViews
{
    public const string LifeOs = "lifeos";
    public const string Finance = "finance";
    public const string Insights = "insights";
    /// <summary>Events read from a linked Google or Apple calendar (decision 083). Never written back out.</summary>
    public const string Linked = "linked";

    /// <summary>The days a month view shows: whole Monday-to-Sunday weeks covering the month.</summary>
    public static IReadOnlyList<DateOnly> MonthGrid(DateOnly anyDayInMonth)
    {
        var first = new DateOnly(anyDayInMonth.Year, anyDayInMonth.Month, 1);
        var start = LifeOsViews.WeekStart(first);
        var last = first.AddMonths(1).AddDays(-1);
        var end = LifeOsViews.WeekStart(last).AddDays(6);
        var days = new List<DateOnly>();
        for (var d = start; d <= end; d = d.AddDays(1)) days.Add(d);
        return days;
    }

    public static IReadOnlyList<DateOnly> WeekGrid(DateOnly anyDay)
    {
        var start = LifeOsViews.WeekStart(anyDay);
        return [.. Enumerable.Range(0, 7).Select(start.AddDays)];
    }

    public static IReadOnlyList<CalendarEntry> Build(
        IEnumerable<ScheduleBlock> blocks,
        IEnumerable<LifeTask> tasks,
        IEnumerable<Goal> goals,
        IEnumerable<UpcomingBill> bills,
        TimeZoneInfo zone,
        DateOnly from,
        DateOnly to,
        IEnumerable<Reminder>? reminders = null,
        IEnumerable<LinkedEvent>? linked = null)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(bills);
        ArgumentNullException.ThrowIfNull(zone);

        var list = new List<CalendarEntry>();
        bool InRange(DateOnly d) => d >= from && d <= to;

        foreach (var b in blocks)
        {
            if (b.Skipped) continue;
            var start = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(b.StartUtc, DateTimeKind.Utc), zone);
            var end = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(b.EndUtc, DateTimeKind.Utc), zone);
            var day = DateOnly.FromDateTime(start);
            if (!InRange(day)) continue;
            list.Add(new(day, TimeOnly.FromDateTime(start), TimeOnly.FromDateTime(end), b.Title, EntryKind.Block, LifeOs,
                LifeOsViews.KindLabel(b.Kind), "/lifeos/timeline", false));
        }

        foreach (var t in tasks)
        {
            if (t.State == TaskState.Dropped) continue;
            var done = t.State == TaskState.Done;
            // A task planned for its due day shows once, as due.
            if (t.PlannedFor is { } p && p != t.DueDate && InRange(p))
            {
                list.Add(new(p, null, null, t.Title, EntryKind.Planned, LifeOs,
                    t.EstimateMinutes is { } m ? LifeOsViews.Duration(m) : null, "/lifeos/board", done));
            }
            if (t.DueDate is { } d && InRange(d))
            {
                list.Add(new(d, null, null, t.Title, EntryKind.TaskDue, LifeOs, t.Area, "/lifeos/board", done));
            }
        }

        foreach (var g in goals)
        {
            if (g.Archived || g.DueDate is not { } d || !InRange(d)) continue;
            list.Add(new(d, null, null, g.Name, EntryKind.Goal, LifeOs, "Goal deadline", "/lifeos/goals", false));
        }

        foreach (var b in bills)
        {
            if (b.DueDate is not { } d || !InRange(d)) continue;
            if (string.Equals(b.Status, "Inactive", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(new(d, null, null, b.Name, EntryKind.Bill, Finance, b.Type, "/finance/recurring", b.Paid, b.Amount));
        }

        foreach (var r in reminders ?? [])
        {
            foreach (var d in ReminderRules.Occurrences(r, from, to))
            {
                var repeat = r.Repeat == ReminderRepeat.None ? null : ReminderRules.RepeatLabel(r.Repeat, r.Date);
                list.Add(new(d, r.Time, r.Time, r.Title, EntryKind.Reminder, Insights, repeat,
                    r.Link is { } l && l.StartsWith('/') ? l : "/insights/reminders", false));
            }
        }

        // Only the Calendar page passes these: the feed and the Google sync never send another calendar's events back out.
        foreach (var e in linked ?? [])
        {
            for (var d = e.StartDate; d < e.EndDate; d = d.AddDays(1))
            {
                if (!InRange(d)) continue;
                var week = "/lifeos/week?week=" + d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                if (e.AllDay)
                {
                    list.Add(new(d, null, null, e.Title, EntryKind.Linked, Linked, e.Calendar?.Name, week, false));
                }
                else if (d == e.StartDate)
                {
                    var start = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(e.StartUtc, DateTimeKind.Utc), zone);
                    var end = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(e.EndUtc, DateTimeKind.Utc), zone);
                    list.Add(new(d, TimeOnly.FromDateTime(start), DateOnly.FromDateTime(end) == d ? TimeOnly.FromDateTime(end) : new TimeOnly(23, 59), e.Title, EntryKind.Linked, Linked, e.Calendar?.Name, week, false));
                }
            }
        }

        return [.. list.OrderBy(e => e.Date).ThenBy(e => e.Start is null ? 0 : 1).ThenBy(e => e.Start).ThenBy(e => e.Kind).ThenBy(e => e.Title, StringComparer.Ordinal)];
    }

    public static string KindLabel(EntryKind kind) => kind switch
    {
        EntryKind.Block => "Schedule",
        EntryKind.Planned => "Planned",
        EntryKind.TaskDue => "Due",
        EntryKind.Bill => "Bill",
        EntryKind.Goal => "Goal",
        EntryKind.Reminder => "Reminder",
        EntryKind.Linked => "Calendar",
        _ => kind.ToString(),
    };
}
