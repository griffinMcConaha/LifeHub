using System.Globalization;
using LifeHub.Core.Common;

namespace LifeHub.Core.LifeOs;

/// <summary>
/// Rules for tasks that come back (decision 061). A repeating task is one row at a time: finishing or
/// skipping it makes the next copy, due on the next date. A missed one stays a single overdue task, so
/// copies never pile up; when it's finally done the next lands on the first date after today.
/// </summary>
public static class TaskRepeats
{
    public const int MaxEvery = 99;

    /// <summary>The <paramref name="n"/>th date of a series from <paramref name="anchor"/>. Months and years keep the
    /// anchor's day, falling back to the month's last day (Jan 31, Feb 28, Mar 31), as reminders do.</summary>
    public static DateOnly Step(DateOnly anchor, RepeatUnit unit, int every, int n)
    {
        var k = checked(Math.Clamp(every, 1, MaxEvery) * n);
        return unit switch
        {
            RepeatUnit.Day => anchor.AddDays(k),
            RepeatUnit.Week => anchor.AddDays(7 * k),
            RepeatUnit.Month => ClampDay(anchor.AddMonths(k), anchor.Day),
            RepeatUnit.Year => ClampDay(anchor.AddYears(k), anchor.Day),
            _ => throw new ArgumentException("A one-off task has no next date.", nameof(unit)),
        };
    }

    /// <summary>The first date of the series after <paramref name="after"/>.</summary>
    public static DateOnly NextAfter(DateOnly anchor, RepeatUnit unit, int every, DateOnly after)
    {
        if (anchor > after) return anchor;
        every = Math.Clamp(every, 1, MaxEvery);
        // Jump close to the answer, then walk; the walk is at most a step or two.
        var guess = unit switch
        {
            RepeatUnit.Day => (after.DayNumber - anchor.DayNumber) / every,
            RepeatUnit.Week => (after.DayNumber - anchor.DayNumber) / (7 * every),
            RepeatUnit.Month => ((after.Year - anchor.Year) * 12 + after.Month - anchor.Month) / every,
            RepeatUnit.Year => (after.Year - anchor.Year) / every,
            _ => throw new ArgumentException("A one-off task has no next date.", nameof(unit)),
        };
        var n = Math.Max(0, guess - 1);
        while (Step(anchor, unit, every, n) <= after) n++;
        return Step(anchor, unit, every, n);
    }

    /// <summary>
    /// The due date of the copy made when <paramref name="task"/> is finished or skipped on <paramref name="today"/>.
    /// On a schedule: the next series date after both the task's own date and today, so finishing early
    /// keeps the rhythm and finishing late skips the dates that passed. From completion: one step from today.
    /// </summary>
    public static DateOnly NextDue(LifeTask task, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (!task.Repeats) throw new ArgumentException("This task doesn't repeat.", nameof(task));
        if (task.RepeatFrom == RepeatFrom.Completion) return Step(today, task.RepeatUnit, task.RepeatEvery, 1);
        var current = task.DueDate ?? task.PlannedFor ?? today;
        var anchor = task.RepeatAnchor ?? current;
        return NextAfter(anchor, task.RepeatUnit, task.RepeatEvery, current > today ? current : today);
    }

    /// <summary>The next copy: same title, notes, estimate, priority, area, project, goal and repeat, due on the next date.</summary>
    public static LifeTask NextCopy(LifeTask task, DateOnly today, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(task);
        var due = NextDue(task, today);
        return new LifeTask
        {
            Title = task.Title,
            Area = task.Area,
            HomeRoom = task.HomeRoom,
            Responsibility = task.Responsibility,
            HomeEffort = task.HomeEffort,
            Priority = task.Priority,
            EstimateMinutes = task.EstimateMinutes,
            Notes = task.Notes,
            Link = task.Link,
            ProjectId = task.ProjectId,
            GoalId = task.GoalId,
            State = TaskState.Next,
            DueDate = due,
            RepeatUnit = task.RepeatUnit,
            RepeatEvery = task.RepeatEvery,
            RepeatFrom = task.RepeatFrom,
            // From completion, the new due date is the new anchor; on a schedule the anchor carries over.
            RepeatAnchor = task.RepeatFrom == RepeatFrom.Completion ? due : task.RepeatAnchor ?? task.DueDate ?? due,
            RepeatedFromId = task.Id,
            ImportKey = HomeTaskPacks.IsPackKey(task.ImportKey) || TaskRoutines.IsRoutineKey(task.ImportKey) ? task.ImportKey : null,
            CreatedAt = nowUtc,
        };
    }

    /// <summary>
    /// Dates the series will fall on between two days (inclusive), after the open task's own due date:
    /// the copies that don't exist yet, for the Week page. Only on a schedule; from completion nobody knows yet.
    /// </summary>
    public static IReadOnlyList<DateOnly> Upcoming(LifeTask task, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (!task.Repeats || !task.IsOpen || task.RepeatFrom != RepeatFrom.Schedule || task.DueDate is not { } due) return [];
        var anchor = task.RepeatAnchor ?? due;
        var list = new List<DateOnly>();
        var d = NextAfter(anchor, task.RepeatUnit, task.RepeatEvery, due > from.AddDays(-1) ? due : from.AddDays(-1));
        while (d <= to && list.Count < 31)
        {
            list.Add(d);
            d = NextAfter(anchor, task.RepeatUnit, task.RepeatEvery, d);
        }
        return list;
    }

    /// <summary>"Every month on the 1st", "Every 3 months", "Every 2 weeks, counted from when it's done".</summary>
    public static string Describe(RepeatUnit unit, int every, RepeatFrom from, DateOnly? anchor)
    {
        if (unit == RepeatUnit.None) return "Doesn't repeat";
        every = Math.Clamp(every, 1, MaxEvery);
        var noun = unit.ToString().ToLowerInvariant();
        var head = every == 1 ? $"Every {noun}" : $"Every {every} {noun}s";
        if (unit == RepeatUnit.Day && every == 1) head = "Every day";
        if (from == RepeatFrom.Completion) return head + ", counted from when it's done";
        if (anchor is not { } a) return head;
        return unit switch
        {
            RepeatUnit.Week => head + " on " + a.DayOfWeek,
            RepeatUnit.Month => head + " on the " + Phrases.Ordinal(a.Day),
            RepeatUnit.Year => head + " on " + a.ToString("MMMM d", CultureInfo.InvariantCulture),
            _ => head,
        };
    }

    public static string Describe(LifeTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return Describe(task.RepeatUnit, task.RepeatEvery, task.RepeatFrom, task.RepeatAnchor ?? task.DueDate);
    }

    private static DateOnly ClampDay(DateOnly d, int day) => new(d.Year, d.Month, Math.Min(day, DateTime.DaysInMonth(d.Year, d.Month)));

}
