using LifeHub.Core.Finance;
using LifeHub.Core.Insights;

namespace LifeHub.Core.LifeOs;

/// <summary>One row of Home's "Coming up": something from any module that lands on a day this week.</summary>
/// <param name="Module">finance, lifeos or insights, for the dot's colour.</param>
public sealed record ComingUpItem(DateOnly Day, string Module, string Title, string? Detail, string Href, bool Late = false);

/// <summary>What Home shows besides the day's list (decision 072).</summary>
public static class HomeViews
{
    /// <summary>
    /// Open tasks worth pulling into an empty or light day: not already on today's list, not parked
    /// (Someday, Waiting), soonest due first, then priority, then what's already under way.
    /// </summary>
    public static IReadOnlyList<LifeTask> PullInIdeas(IEnumerable<LifeTask> tasks, DateOnly today, int max = 3)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        return tasks
            .Where(t => t.IsOpen && t.State is not (TaskState.Someday or TaskState.Waiting)
                && !(t.PlannedFor <= today) && !(t.DueDate <= today))
            .OrderBy(t => t.DueDate is { } d && d <= today.AddDays(7) ? 0 : 1)
            .ThenBy(t => t.DueDate ?? DateOnly.MaxValue)
            .ThenBy(t => t.Priority)
            .ThenBy(t => t.State switch { TaskState.Doing => 0, TaskState.Next => 1, TaskState.Scheduled => 2, _ => 3 })
            .ThenBy(t => t.CreatedAt)
            .ThenBy(t => t.Id)
            .Take(max)
            .ToList();
    }

    /// <summary>
    /// The next <paramref name="days"/> days across modules: unpaid bills (past due ones under today),
    /// reminders set for a later day, and tasks due or planned after today. Day order, then bills first.
    /// Today's own tasks and due reminders are on Home already, so they aren't repeated.
    /// </summary>
    public static IReadOnlyList<ComingUpItem> ComingUp(
        IEnumerable<UpcomingBill> bills, IEnumerable<Reminder> reminders, IEnumerable<LifeTask> tasks,
        DateOnly today, int days = 7)
    {
        ArgumentNullException.ThrowIfNull(bills);
        ArgumentNullException.ThrowIfNull(reminders);
        ArgumentNullException.ThrowIfNull(tasks);
        var last = today.AddDays(days - 1);
        var items = new List<ComingUpItem>();

        foreach (var b in bills)
        {
            if (b.Paid || b.DueDate is not { } due || due > last) continue;
            var late = due < today;
            items.Add(new(late ? today : due, "finance", b.Name,
                (b.Amount is { } a ? Money(a) : null) is { } amount ? (late ? $"{amount}, past due" : amount) : late ? "Past due" : null,
                "/finance/recurring", late));
        }

        foreach (var r in reminders)
        {
            if (r.DoneAt is not null || r.Date <= today || r.Date > last) continue;
            items.Add(new(r.Date, "insights", r.Title, r.Time is { } t ? t.ToString("h:mm tt", System.Globalization.CultureInfo.GetCultureInfo("en-US")) : null, "/insights/reminders"));
        }

        foreach (var t in tasks)
        {
            if (!t.IsOpen || t.State is TaskState.Someday) continue;
            if (t.DueDate is { } d && d > today && d <= last)
                items.Add(new(d, "lifeos", t.Title, "Due", "/lifeos/week"));
            else if (t.PlannedFor is { } p && p > today && p <= last)
                items.Add(new(p, "lifeos", t.Title, t.EstimateMinutes is { } m ? LifeOsViews.Duration(m) : null, "/lifeos/week"));
        }

        return items
            .OrderBy(i => i.Day)
            .ThenBy(i => i.Module switch { "finance" => 0, "insights" => 1, _ => 2 })
            .ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string Money(decimal v) =>
        (v < 0 ? "−$" : "$") + Math.Abs(v).ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
}
